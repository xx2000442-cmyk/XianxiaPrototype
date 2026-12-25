#ifndef XIANXIA_WORLD_GEN_HLSL_INCLUDED
#define XIANXIA_WORLD_GEN_HLSL_INCLUDED

int _WorldSeed;
float4 _WorldScales; // x=biomeScale, y=continentScale, z=erosionScale, w=ridgeScale
float _WorldSpawnBlendRadius;

struct WorldSampleHLSL
{
    float height;
    float pathMask;
    float detailMask;
    float4 weights; // x=Meadow, y=Bamboo, z=Peak, w=Marsh
    float wSnow;
};

float WorldHashGradDot(int ix, int iz, float dx, float dz, int salt)
{
    uint h = asuint(ix) * 374761393u + asuint(iz) * 668265263u + asuint(salt) * 1442695041u;
    h = (h ^ (h >> 13)) * 1274126177u;
    h ^= h >> 16;
    uint g = h & 7u;
    float gx = 0.0;
    float gz = 0.0;
    if (g == 0u)      { gx =  1.0;    gz =  0.0; }
    else if (g == 1u) { gx = -1.0;    gz =  0.0; }
    else if (g == 2u) { gx =  0.0;    gz =  1.0; }
    else if (g == 3u) { gx =  0.0;    gz = -1.0; }
    else if (g == 4u) { gx =  0.7071; gz =  0.7071; }
    else if (g == 5u) { gx = -0.7071; gz =  0.7071; }
    else if (g == 6u) { gx =  0.7071; gz = -0.7071; }
    else              { gx = -0.7071; gz = -0.7071; }
    return gx * dx + gz * dz;
}

float WorldFadeQuintic(float t)
{
    return t * t * t * (t * (t * 6.0 - 15.0) + 10.0);
}

float WorldNoise2D(float2 p, int salt)
{
    float2 fp = floor(p);
    int ix = (int)fp.x;
    int iz = (int)fp.y;
    float dx = p.x - fp.x;
    float dz = p.y - fp.y;
    float u = WorldFadeQuintic(dx);
    float v = WorldFadeQuintic(dz);

    float n00 = WorldHashGradDot(ix, iz, dx, dz, salt);
    float n10 = WorldHashGradDot(ix + 1, iz, dx - 1.0, dz, salt);
    float n01 = WorldHashGradDot(ix, iz + 1, dx, dz - 1.0, salt);
    float n11 = WorldHashGradDot(ix + 1, iz + 1, dx - 1.0, dz - 1.0, salt);
    float nx0 = n00 + (n10 - n00) * u;
    float nx1 = n01 + (n11 - n01) * u;
    return nx0 + (nx1 - nx0) * v;
}

float WorldFbm(float2 p, int octaves, float lacunarity, float gain, int salt)
{
    float sum = 0.0, amp = 0.5, norm = 0.0, freq = 1.0;
    for (int i = 0; i < octaves; i++)
    {
        sum += WorldNoise2D(p * freq, salt + i * 1013) * amp;
        norm += amp;
        freq *= lacunarity;
        amp *= gain;
    }
    return norm > 0.0 ? sum / norm : 0.0;
}

float WorldRidgedFbm(float2 p, int octaves, float lacunarity, float gain, int salt)
{
    float sum = 0.0, amp = 0.5, norm = 0.0, freq = 1.0;
    for (int i = 0; i < octaves; i++)
    {
        float r = 1.0 - abs(WorldNoise2D(p * freq, salt + i * 1619));
        sum += r * r * amp;
        norm += amp;
        freq *= lacunarity;
        amp *= gain;
    }
    return norm > 0.0 ? sum / norm : 0.0;
}

float WorldSmoothStep(float e0, float e1, float x)
{
    float t = saturate((x - e0) / max(e1 - e0, 1e-5));
    return t * t * (3.0 - 2.0 * t);
}

float WorldClimateWeight(float t, float h, float c, float e, float ct, float ch, float cc, float ce)
{
    float dt = t - ct, dh = h - ch, dc = c - cc, de = e - ce;
    float d2 = dt * dt + dh * dh + dc * dc * 0.85 + de * de * 0.75;
    return exp(-d2 * 5.8);
}

void WorldEvalTrailSeg(float2 xz, float2 a, float ay, float2 b, float by,
    float innerHalfW, float outerHalfW, inout float bestWeight, inout float bestY)
{
    float2 ab = b - a;
    float lenSq = max(dot(ab, ab), 1e-6);
    float t = saturate(dot(xz - a, ab) / lenSq);
    float dist = length(xz - (a + ab * t));
    float w = 1.0 - WorldSmoothStep(innerHalfW, outerHalfW, dist);
    if (w > bestWeight) { bestWeight = w; bestY = ay + (by - ay) * t; }
}

float WorldTrailMask(float2 xz, out float targetY)
{
    float best = 0.0;
    targetY = 0.0;
    WorldEvalTrailSeg(xz, float2(0.0, -12.5), 0.0, float2(-6.0, -28.0), -0.3, 3.4, 7.2, best, targetY);
    WorldEvalTrailSeg(xz, float2(-6.0, -28.0), -0.3, float2(-16.0, -44.0), -0.6, 3.4, 7.2, best, targetY);
    WorldEvalTrailSeg(xz, float2(15.5, -1.5), 0.0, float2(26.0, 2.0), 0.6, 3.2, 6.8, best, targetY);
    WorldEvalTrailSeg(xz, float2(26.0, 2.0), 0.6, float2(36.0, 8.0), 1.2, 3.2, 6.8, best, targetY);
    return best;
}

WorldSampleHLSL EvaluateWorldGen(float2 wxz)
{
    int s = _WorldSeed;
    float bs = _WorldScales.x, cs = _WorldScales.y, es = _WorldScales.z, rs = _WorldScales.w;

    float cont  = clamp(WorldFbm(wxz * cs, 4, 2.02, 0.50, s + 11) * 1.55, -1.0, 1.0);
    float eros  = clamp(WorldFbm(wxz * es, 4, 2.04, 0.50, s + 37) * 1.55, -1.0, 1.0);
    float weird = clamp(WorldFbm(wxz * (rs * 0.72), 3, 2.05, 0.52, s + 73) * 1.5, -1.0, 1.0);
    float pv    = 1.0 - abs(3.0 * abs(weird) - 2.0);
    float temp  = clamp(WorldFbm(wxz * bs, 3, 2.03, 0.50, s + 109) * 1.65, -1.0, 1.0);
    float humid = clamp(WorldFbm(wxz * (bs * 1.07), 3, 2.01, 0.50, s + 151) * 1.65, -1.0, 1.0);

    float wM = WorldClimateWeight(temp, humid, cont, eros,  0.14,  0.04,  0.02,  0.34);
    float wB = WorldClimateWeight(temp, humid, cont, eros,  0.38,  0.42,  0.04,  0.06);
    float wP = WorldClimateWeight(temp, humid, cont, eros, -0.04, -0.18,  0.46, -0.40);
    float wW = WorldClimateWeight(temp, humid, cont, eros,  0.14,  0.38, -0.38,  0.34);
    float wS = WorldClimateWeight(temp, humid, cont, eros, -0.50, -0.12,  0.20,  0.14);

    float radial = length(wxz);
    float spawnR = max(_WorldSpawnBlendRadius, 24.0);
    float anchorBias = 1.0 - WorldSmoothStep(spawnR, spawnR + 60.0, radial);
    float wSum = max(wM + wB + wP + wW + wS, 1e-5);
    wM /= wSum; wB /= wSum; wP /= wSum; wW /= wSum; wS /= wSum;
    if (anchorBias > 0.0)
    {
        float keep = 1.0 - anchorBias;
        wM = wM * keep + anchorBias;
        wB *= keep; wP *= keep; wW *= keep; wS *= keep;
    }

    float roll  = WorldFbm(wxz * 0.0085, 3, 2.05, 0.48, s + 211);
    float fine  = WorldFbm(wxz * 0.024, 2, 2.1, 0.45, s + 263);
    float ridge = WorldRidgedFbm(wxz * rs, 4, 2.08, 0.52, s + 317);

    float hMeadow = 1.6 + roll * 7.2 + fine * 1.8 + max(0.0, pv) * 3.8;
    float bBase   = 2.8 + roll * 13.0 + max(0.0, cont) * 6.0 + fine * 2.0;
    float hBamboo = bBase - 1.15 * sin(bBase * 0.62) - 1.5;
    float spire   = ridge > 0.35 ? pow(max((ridge - 0.35) / 0.65, 1e-5), 1.38) * 64.0 : 0.0;
    float hPeak   = 13.5 + ridge * 19.0 + spire + max(0.0, pv) * 8.0 + fine * 2.5;
    float hMarsh  = -5.2 + roll * 4.2 + fine * 1.0 - (1.0 - abs(pv)) * 2.6;
    float hSnow   = 16.5 + roll * 14.0 + ridge * 13.5 + fine * 2.2;

    float h = hMeadow * wM + hBamboo * wB + hPeak * wP + hMarsh * wW + hSnow * wS;
    float gentleRoll = roll * 3.8 + fine * 1.1;
    h = h + (gentleRoll - h) * anchorBias;

    float trailY;
    float trailW = WorldTrailMask(wxz, trailY);
    if (trailW > 0.0) h = h + (trailY - h) * trailW;

    float padDist = max(abs(wxz.x) - 15.2, abs(wxz.y) - 12.2);
    float collarPath = 1.0 - WorldSmoothStep(0.0, 3.0, max(padDist, 0.0));
    if (padDist <= 0.0) h = -0.06;
    else if (padDist <= 0.6) h = -0.06 + 0.06 * WorldSmoothStep(0.0, 0.6, padDist);
    else if (padDist < 14.0) h = h * WorldSmoothStep(0.6, 14.0, padDist);

    WorldSampleHLSL res;
    res.height = h;
    res.pathMask = saturate(max(collarPath, trailW));
    res.detailMask = saturate(fine * 0.5 + 0.5);
    res.weights = float4(wM, wB, wP, wW);
    res.wSnow = wS;
    return res;
}
#endif
