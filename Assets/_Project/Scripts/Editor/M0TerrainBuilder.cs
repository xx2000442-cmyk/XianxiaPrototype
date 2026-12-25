using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Xianxia.Editor
{
    public static class M0TerrainBuilder
    {
        private const string TerrainDir = "Assets/_Project/Art/Terrain";
        private const float TerrainSize = 256f;
        private const float TerrainHeight = 80f;
        private const float OriginY = -32f;
        private const int HeightmapRes = 513;
        private const int AlphamapRes = 512;
        private static readonly Vector3 Origin = new Vector3(-128f, OriginY, -128f);

        public static Terrain BuildTerrain(Transform parent)
        {
            Directory.CreateDirectory(TerrainDir);

            string dataPath = TerrainDir + "/XianxiaCliffTerrainData.asset";
            TerrainData data = AssetDatabase.LoadAssetAtPath<TerrainData>(dataPath);
            if (data == null)
            {
                data = new TerrainData();
                AssetDatabase.CreateAsset(data, dataPath);
            }

            data.heightmapResolution = HeightmapRes;
            data.alphamapResolution = AlphamapRes;
            data.baseMapResolution = 512;
            data.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);

            var layers = new[]
            {
                EnsureTerrainLayer("TL_MountainGrass", EnsureWhiteboxSwatch("Tex_WhiteboxGrass.png", new Color(0.48f, 0.62f, 0.44f, 1f)), 0.14f, 0.00f, 12f),
                EnsureTerrainLayer("TL_StonePath", EnsureWhiteboxSwatch("Tex_WhiteboxPath.png", new Color(0.76f, 0.74f, 0.69f, 1f)), 0.24f, 0.00f, 8f),
                EnsureTerrainLayer("TL_CliffRock", EnsureWhiteboxSwatch("Tex_WhiteboxCliff.png", new Color(0.46f, 0.51f, 0.57f, 1f)), 0.22f, 0.04f, 14f),
                EnsureTerrainLayer("TL_HighPeakMistStone", EnsureWhiteboxSwatch("Tex_WhiteboxSummit.png", new Color(0.68f, 0.74f, 0.79f, 1f)), 0.18f, 0.00f, 16f)
            };
            data.terrainLayers = layers;

            BuildHeights(data);
            BuildAlphamaps(data);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();

            string matPath = TerrainDir + "/Mat_XianxiaTerrain.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader terrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (mat == null)
            {
                mat = new Material(terrainShader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = terrainShader;
            }
            mat.SetFloat("_EnableInstancedPerPixelNormal", 1f);
            mat.EnableKeyword("_TERRAIN_INSTANCED_PERPIXEL_NORMAL");
            EditorUtility.SetDirty(mat);

            GameObject go = Terrain.CreateTerrainGameObject(data);
            go.name = "Xianxia_CliffTerrain";
            go.transform.SetParent(parent, false);
            go.transform.position = Origin;

            Terrain terrain = go.GetComponent<Terrain>();
            terrain.drawInstanced = true;
            terrain.heightmapPixelError = 3f;
            terrain.basemapDistance = 250f;
            terrain.shadowCastingMode = ShadowCastingMode.On;
            terrain.materialTemplate = mat;
            return terrain;
        }

        public static float SampleWorldHeight(Terrain terrain, float worldX, float worldZ)
        {
            if (terrain == null) return 0f;
            return terrain.SampleHeight(new Vector3(worldX, 0f, worldZ)) + terrain.transform.position.y;
        }

        private static void BuildHeights(TerrainData data)
        {
            float[,] heights = new float[HeightmapRes, HeightmapRes];
            float inv = 1f / (HeightmapRes - 1);
            for (int iz = 0; iz < HeightmapRes; iz++)
            {
                float z = Origin.z + iz * inv * TerrainSize;
                for (int ix = 0; ix < HeightmapRes; ix++)
                {
                    float x = Origin.x + ix * inv * TerrainSize;
                    float y = EvaluateWorldHeight(x, z);
                    heights[iz, ix] = Mathf.Clamp01((y - OriginY) / TerrainHeight);
                }
            }
            data.SetHeights(0, 0, heights);
        }

        private static float EvaluateWorldHeight(float x, float z)
        {
            float fbm =
                (Mathf.PerlinNoise(x * 0.014f + 3.1f, z * 0.014f + 5.7f) - 0.5f) * 7.0f +
                (Mathf.PerlinNoise(x * 0.032f + 17.4f, z * 0.032f + 9.2f) - 0.5f) * 2.8f +
                (Mathf.PerlinNoise(x * 0.072f + 41.0f, z * 0.072f + 23.6f) - 0.5f) * 0.9f;

            float r1 = Mathf.Pow(1f - Mathf.Abs(2f * Mathf.PerlinNoise(x * 0.018f + 11.3f, z * 0.018f + 7.1f) - 1f), 1.6f);
            float r2 = Mathf.Pow(1f - Mathf.Abs(2f * Mathf.PerlinNoise(x * 0.039f + 29.5f, z * 0.039f + 14.8f) - 1f), 1.5f);
            float ridgeMod = 0.65f + 0.42f * r1 + 0.18f * r2;

            float peaks = 0f;
            peaks = Mathf.Max(peaks, EvaluatePeak(x, z, 4f, 78f, 46f, 40f));
            peaks = Mathf.Max(peaks, EvaluatePeak(x, z, -52f, 62f, 42f, 36f));
            peaks = Mathf.Max(peaks, EvaluatePeak(x, z, 62f, 58f, 44f, 38f));
            peaks = Mathf.Max(peaks, EvaluatePeak(x, z, 82f, -8f, 40f, 26f));
            peaks = Mathf.Max(peaks, EvaluatePeak(x, z, -78f, 8f, 36f, 24f));

            float h = fbm + peaks * ridgeMod;

            // Deep misty gorge to the south and southwest.
            float southDrop = SmoothStep(-26f, -78f, z) * 26f;
            float chasmEnv = Mathf.Exp(-((x + 55f) * (x + 55f) + (z + 52f) * (z + 52f)) / (2f * 32f * 32f));
            h -= southDrop + chasmEnv * 18f;

            // Walkable east lookout bluff.
            float bluffEnv = Mathf.Exp(-((x - 28f) * (x - 28f) + (z - 8f) * (z - 8f)) / (2f * 13f * 13f));
            h = Mathf.Lerp(h, 7.5f, bluffEnv * 0.85f);

            // Blend walkable winding trails smoothly over terrain.
            float trailW = TrailMask(x, z, out float trailY);
            if (trailW > 0f)
                h = Mathf.Lerp(h, trailY, trailW);

            // Lock the 18x18 courtyard plateau slightly below y=0 to avoid Z-fighting.
            float boxDist = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            if (boxDist <= 8.8f) return -0.06f;
            if (boxDist <= 9.2f) return Mathf.Lerp(-0.06f, 0f, SmoothStep(8.8f, 9.2f, boxDist));
            if (boxDist < 18.0f) return Mathf.Lerp(0f, h, SmoothStep(9.2f, 18.0f, boxDist));
            return h;
        }

        private static float EvaluatePeak(float x, float z, float cx, float cz, float radius, float height)
        {
            float dx = x - cx;
            float dz = z - cz;
            float d2 = (dx * dx + dz * dz) / (radius * radius);
            if (d2 >= 2.8f) return 0f;
            return height * Mathf.Exp(-d2 * 1.45f);
        }

        private static float TrailMask(float x, float z, out float targetY)
        {
            float best = 0f;
            targetY = 0f;
            EvalTrailSeg(x, z, new Vector3(0f, 0f, -9.5f), new Vector3(-6f, -2.2f, -24f), 3.2f, 6.8f, ref best, ref targetY);
            EvalTrailSeg(x, z, new Vector3(-6f, -2.2f, -24f), new Vector3(-20f, -4.6f, -40f), 3.2f, 6.8f, ref best, ref targetY);
            EvalTrailSeg(x, z, new Vector3(-20f, -4.6f, -40f), new Vector3(-12f, -6.5f, -56f), 3.2f, 6.8f, ref best, ref targetY);
            EvalTrailSeg(x, z, new Vector3(9.5f, 0f, -1.5f), new Vector3(20f, 3.6f, 2f), 3.0f, 6.5f, ref best, ref targetY);
            EvalTrailSeg(x, z, new Vector3(20f, 3.6f, 2f), new Vector3(30f, 7.5f, 10f), 3.0f, 6.5f, ref best, ref targetY);
            return best;
        }

        private static void EvalTrailSeg(
            float x, float z, Vector3 a, Vector3 b, float innerHalfW, float outerHalfW,
            ref float bestWeight, ref float bestY)
        {
            Vector2 p = new Vector2(x, z);
            Vector2 p0 = new Vector2(a.x, a.z);
            Vector2 p1 = new Vector2(b.x, b.z);
            Vector2 ab = p1 - p0;
            float t = Mathf.Clamp01(Vector2.Dot(p - p0, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
            float dist = Vector2.Distance(p, p0 + ab * t);
            float w = 1f - SmoothStep(innerHalfW, outerHalfW, dist);
            if (w > bestWeight)
            {
                bestWeight = w;
                bestY = Mathf.Lerp(a.y, b.y, t);
            }
        }

        private static void BuildAlphamaps(TerrainData data)
        {
            float[,,] maps = new float[AlphamapRes, AlphamapRes, 4];
            float inv = 1f / (AlphamapRes - 1);
            for (int iz = 0; iz < AlphamapRes; iz++)
            {
                float v = iz * inv;
                float z = Origin.z + v * TerrainSize;
                for (int ix = 0; ix < AlphamapRes; ix++)
                {
                    float u = ix * inv;
                    float x = Origin.x + u * TerrainSize;
                    float y = data.GetInterpolatedHeight(u, v) + OriginY;
                    float steep = data.GetSteepness(u, v);

                    float boxDist = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
                    float yardCollar = 1f - SmoothStep(9.8f, 12.2f, boxDist);
                    float trailW = TrailMask(x, z, out _);
                    float wPath = Mathf.Max(yardCollar, trailW * (1f - SmoothStep(20f, 30f, steep)));
                    float wCliff = SmoothStep(22f, 36f, steep);
                    float wSummit = SmoothStep(18f, 30f, y) * (0.45f + 0.55f * SmoothStep(12f, 32f, steep));
                    float wGrass = Mathf.Max(0.01f, 1f - wPath - wCliff * 0.85f - wSummit * 0.8f);

                    float sum = wGrass + wPath + wCliff + wSummit;
                    maps[iz, ix, 0] = wGrass / sum;
                    maps[iz, ix, 1] = wPath / sum;
                    maps[iz, ix, 2] = wCliff / sum;
                    maps[iz, ix, 3] = wSummit / sum;
                }
            }
            data.SetAlphamaps(0, 0, maps);
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static Texture2D EnsureWhiteboxSwatch(string fileName, Color color)
        {
            string path = TerrainDir + "/" + fileName;
            if (!File.Exists(path))
            {
                var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
                var pixels = new Color[256];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = color;
                tex.SetPixels(pixels);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.sRGBTexture = true;
                importer.mipmapEnabled = true;
                importer.filterMode = FilterMode.Bilinear;
                importer.alphaIsTransparency = false;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static TerrainLayer EnsureTerrainLayer(string name, Texture2D tex, float smooth, float metal, float tile)
        {
            string path = TerrainDir + "/" + name + ".terrainlayer";
            TerrainLayer layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, path);
            }
            layer.diffuseTexture = tex;
            layer.tileSize = new Vector2(tile, tile);
            layer.smoothness = smooth;
            layer.metallic = metal;
            EditorUtility.SetDirty(layer);
            return layer;
        }
    }
}
