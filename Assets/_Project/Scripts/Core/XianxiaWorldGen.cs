using System;

namespace Xianxia.Core
{
    public enum XianxiaBiomeId : byte
    {
        JadeMeadow = 0,     // 灵草青原
        BambooValley = 1,   // 翠竹雾谷
        CloudPeakCrags = 2, // 云巅剑峰
        SpiritMarsh = 3,    // 碧水芦泽
        FrostSnowfield = 4  // 寒玉雪原
    }

    [Serializable]
    public struct WorldGenConfig
    {
        public int seed;
        public float biomeScale;
        public float continentScale;
        public float erosionScale;
        public float ridgeScale;
        public float spawnBlendRadius;

        public static WorldGenConfig Default => new WorldGenConfig
        {
            seed = 202606,
            biomeScale = 0.0028f,
            continentScale = 0.0017f,
            erosionScale = 0.0031f,
            ridgeScale = 0.0046f,
            spawnBlendRadius = 82f
        };
    }

    public struct WorldSample
    {
        public float height;
        public float pathMask;
        public float detailMask;
        public float wMeadow;
        public float wBamboo;
        public float wPeak;
        public float wMarsh;
        public float wSnow;
        public XianxiaBiomeId dominantBiome;
    }

    /// <summary>
    /// Pure deterministic Minecraft-1.18-style multi-noise climate &amp; 5-biome terrain generator.
    /// Zero UnityEngine.Mathf.PerlinNoise / managed allocations — 100% safe in Unity.Jobs IJob threads
    /// and bit-consistent across ±100,000m logical coordinates.
    /// </summary>
    public static class XianxiaWorldGen
    {
        public static string GetBiomeChineseName(XianxiaBiomeId id) => id switch
        {
            XianxiaBiomeId.BambooValley => "翠竹雾谷",
            XianxiaBiomeId.CloudPeakCrags => "云巅剑峰",
            XianxiaBiomeId.SpiritMarsh => "碧水芦泽",
            XianxiaBiomeId.FrostSnowfield => "寒玉雪原",
            _ => "灵草青原"
        };

        private static float HashGradDot(long ix, long iz, float dx, float dz, int salt)
        {
            unchecked
            {
                ulong h = (ulong)(ix * 374761393L + iz * 668265263L + salt * 1442695041L);
                h = (h ^ (h >> 13)) * 1274126177UL;
                h ^= h >> 16;
                uint g = (uint)(h & 7UL);
                // 8 evenly distributed unit/diagonal gradients
                float gx = g switch { 0 => 1f, 1 => -1f, 2 => 0f, 3 => 0f, 4 => 0.7071f, 5 => -0.7071f, 6 => 0.7071f, _ => -0.7071f };
                float gz = g switch { 0 => 0f, 1 => 0f, 2 => 1f, 3 => -1f, 4 => 0.7071f, 5 => 0.7071f, 6 => -0.7071f, _ => -0.7071f };
                return gx * dx + gz * dz;
            }
        }

        private static float FadeQuintic(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        public static float Noise2D(double x, double z, int salt)
        {
            double fx = Math.Floor(x);
            double fz = Math.Floor(z);
            long ix = (long)fx;
            long iz = (long)fz;
            float dx = (float)(x - fx);
            float dz = (float)(z - fz);
            float u = FadeQuintic(dx);
            float v = FadeQuintic(dz);

            float n00 = HashGradDot(ix, iz, dx, dz, salt);
            float n10 = HashGradDot(ix + 1, iz, dx - 1f, dz, salt);
            float n01 = HashGradDot(ix, iz + 1, dx, dz - 1f, salt);
            float n11 = HashGradDot(ix + 1, iz + 1, dx - 1f, dz - 1f, salt);
            float nx0 = n00 + (n10 - n00) * u;
            float nx1 = n01 + (n11 - n01) * u;
            return nx0 + (nx1 - nx0) * v;
        }

        public static float Fbm(double x, double z, int octaves, float lacunarity, float gain, int salt)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            double freq = 1.0;
            for (int i = 0; i < octaves; i++)
            {
                sum += Noise2D(x * freq, z * freq, salt + i * 1013) * amp;
                norm += amp;
                freq *= lacunarity;
                amp *= gain;
            }
            return norm > 0f ? sum / norm : 0f;
        }

        public static float RidgedFbm(double x, double z, int octaves, float lacunarity, float gain, int salt)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            double freq = 1.0;
            for (int i = 0; i < octaves; i++)
            {
                float r = 1f - Math.Abs(Noise2D(x * freq, z * freq, salt + i * 1619));
                sum += r * r * amp;
                norm += amp;
                freq *= lacunarity;
                amp *= gain;
            }
            return norm > 0f ? sum / norm : 0f;
        }

        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Math.Clamp((x - e0) / Math.Max(e1 - e0, 1e-5f), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        private static float ClimateWeight(float t, float h, float c, float e, float ct, float ch, float cc, float ce)
        {
            float dt = t - ct, dh = h - ch, dc = c - cc, de = e - ce;
            float d2 = dt * dt + dh * dh + dc * dc * 0.85f + de * de * 0.75f;
            return (float)Math.Exp(-d2 * 5.8f);
        }

        private static float EvalTrailSeg(double x, double z, float ax, float az, float ay, float bx, float bz, float by,
            float innerHalfW, float outerHalfW, ref float bestWeight, ref float bestY)
        {
            double abx = bx - ax, abz = bz - az;
            double lenSq = Math.Max(abx * abx + abz * abz, 1e-6);
            double t = Math.Clamp(((x - ax) * abx + (z - az) * abz) / lenSq, 0.0, 1.0);
            double dx = x - (ax + abx * t), dz = z - (az + abz * t);
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            float w = 1f - SmoothStep(innerHalfW, outerHalfW, dist);
            if (w > bestWeight) { bestWeight = w; bestY = (float)(ay + (by - ay) * t); }
            return bestWeight;
        }

        private static float TrailMask(double x, double z, out float targetY)
        {
            float best = 0f;
            targetY = 0f;
            EvalTrailSeg(x, z, 0f, -12.5f, 0f, -6f, -28f, -0.3f, 3.4f, 7.2f, ref best, ref targetY);
            EvalTrailSeg(x, z, -6f, -28f, -0.3f, -16f, -44f, -0.6f, 3.4f, 7.2f, ref best, ref targetY);
            EvalTrailSeg(x, z, 15.5f, -1.5f, 0f, 26f, 2f, 0.6f, 3.2f, 6.8f, ref best, ref targetY);
            EvalTrailSeg(x, z, 26f, 2f, 0.6f, 36f, 8f, 1.2f, 3.2f, 6.8f, ref best, ref targetY);
            return best;
        }

        public static WorldSample Evaluate(double wx, double wz, in WorldGenConfig cfg)
        {
            int s = cfg.seed;
            float bs = cfg.biomeScale, cs = cfg.continentScale, es = cfg.erosionScale, rs = cfg.ridgeScale;

            float cont = Math.Clamp(Fbm(wx * cs, wz * cs, 4, 2.02f, 0.50f, s + 11) * 1.55f, -1f, 1f);
            float eros = Math.Clamp(Fbm(wx * es, wz * es, 4, 2.04f, 0.50f, s + 37) * 1.55f, -1f, 1f);
            float weird = Math.Clamp(Fbm(wx * rs * 0.72, wz * rs * 0.72, 3, 2.05f, 0.52f, s + 73) * 1.5f, -1f, 1f);
            float pv = 1f - Math.Abs(3f * Math.Abs(weird) - 2f); // Minecraft Peaks & Valleys folding
            float temp = Math.Clamp(Fbm(wx * bs, wz * bs, 3, 2.03f, 0.50f, s + 109) * 1.65f, -1f, 1f);
            float humid = Math.Clamp(Fbm(wx * bs * 1.07, wz * bs * 1.07, 3, 2.01f, 0.50f, s + 151) * 1.65f, -1f, 1f);

            float wM = ClimateWeight(temp, humid, cont, eros, +0.14f, +0.04f, +0.02f, +0.34f);
            float wB = ClimateWeight(temp, humid, cont, eros, +0.38f, +0.42f, +0.04f, +0.06f);
            float wP = ClimateWeight(temp, humid, cont, eros, -0.04f, -0.18f, +0.46f, -0.40f);
            float wW = ClimateWeight(temp, humid, cont, eros, +0.14f, +0.38f, -0.38f, +0.34f);
            float wS = ClimateWeight(temp, humid, cont, eros, -0.50f, -0.12f, +0.20f, +0.14f);

            float radial = (float)Math.Sqrt(wx * wx + wz * wz);
            float spawnR = Math.Max(cfg.spawnBlendRadius, 24f);
            float anchorBias = 1f - SmoothStep(spawnR, spawnR + 60f, radial);
            float wSum = Math.Max(wM + wB + wP + wW + wS, 1e-5f);
            wM /= wSum; wB /= wSum; wP /= wSum; wW /= wSum; wS /= wSum;
            if (anchorBias > 0f)
            {
                float keep = 1f - anchorBias;
                wM = wM * keep + anchorBias;
                wB *= keep; wP *= keep; wW *= keep; wS *= keep;
            }

            float roll = Fbm(wx * 0.0085, wz * 0.0085, 3, 2.05f, 0.48f, s + 211);
            float fine = Fbm(wx * 0.024, wz * 0.024, 2, 2.1f, 0.45f, s + 263);
            float ridge = RidgedFbm(wx * rs, wz * rs, 4, 2.08f, 0.52f, s + 317);

            // Per-biome characteristic elevations
            float hMeadow = 1.6f + roll * 7.2f + fine * 1.8f + Math.Max(0f, pv) * 3.8f;
            float bBase = 2.8f + roll * 13.0f + Math.Max(0f, cont) * 6.0f + fine * 2.0f;
            float hBamboo = bBase - 1.15f * (float)Math.Sin(bBase * 0.62f) - 1.5f; // subtle stepped terraces
            float spire = ridge > 0.35f ? (float)Math.Pow((ridge - 0.35f) / 0.65f, 1.38) * 64f : 0f;
            float hPeak = 13.5f + ridge * 19.0f + spire + Math.Max(0f, pv) * 8.0f + fine * 2.5f;
            float hMarsh = -5.2f + roll * 4.2f + fine * 1.0f - (1f - Math.Abs(pv)) * 2.6f;
            float hSnow = 16.5f + roll * 14.0f + ridge * 13.5f + fine * 2.2f;

            float h = hMeadow * wM + hBamboo * wB + hPeak * wP + hMarsh * wW + hSnow * wS;

            // Gentle highland anchor around (0,0) matching legacy M0TerrainBuilder courtyard plateau
            float gentleRoll = roll * 3.8f + fine * 1.1f;
            h = h + (gentleRoll - h) * anchorBias;

            float trailW = TrailMask(wx, wz, out float trailY);
            if (trailW > 0f) h = h + (trailY - h) * trailW;

            float padDist = (float)Math.Max(Math.Abs(wx) - 15.2, Math.Abs(wz) - 12.2);
            float collarPath = 1f - SmoothStep(0f, 3.0f, Math.Max(padDist, 0f));
            if (padDist <= 0f) h = -0.06f;
            else if (padDist <= 0.6f) h = -0.06f + 0.06f * SmoothStep(0f, 0.6f, padDist);
            else if (padDist < 14.0f) h = h * SmoothStep(0.6f, 14.0f, padDist);

            XianxiaBiomeId dom = XianxiaBiomeId.JadeMeadow;
            float best = wM;
            if (wB > best) { best = wB; dom = XianxiaBiomeId.BambooValley; }
            if (wP > best) { best = wP; dom = XianxiaBiomeId.CloudPeakCrags; }
            if (wW > best) { best = wW; dom = XianxiaBiomeId.SpiritMarsh; }
            if (wS > best) { dom = XianxiaBiomeId.FrostSnowfield; }

            return new WorldSample
            {
                height = h,
                pathMask = Math.Clamp(Math.Max(collarPath, trailW), 0f, 1f),
                detailMask = Math.Clamp(fine * 0.5f + 0.5f, 0f, 1f),
                wMeadow = wM, wBamboo = wB, wPeak = wP, wMarsh = wW, wSnow = wS,
                dominantBiome = dom
            };
        }

        public static float EvaluateHeight(double wx, double wz, in WorldGenConfig cfg) =>
            Evaluate(wx, wz, in cfg).height;

        public static void EvaluateNormal(double wx, double wz, in WorldGenConfig cfg, float eps, out float nx, out float ny, out float nz)
        {
            float e = Math.Max(eps, 0.15f);
            float hL = EvaluateHeight(wx - e, wz, in cfg);
            float hR = EvaluateHeight(wx + e, wz, in cfg);
            float hD = EvaluateHeight(wx, wz - e, in cfg);
            float hU = EvaluateHeight(wx, wz + e, in cfg);
            float dx = hL - hR, dy = 2f * e, dz = hD - hU;
            float invLen = 1f / Math.Max((float)Math.Sqrt(dx * dx + dy * dy + dz * dz), 1e-6f);
            nx = dx * invLen; ny = dy * invLen; nz = dz * invLen;
        }
    }
}
