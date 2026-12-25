using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Xianxia.Core;
using Xianxia.Runtime;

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

            Texture2D meadowTex = LoadInkTile("ink_ground_meadow.png") ?? EnsureWhiteboxSwatch("Tex_WhiteboxGrass.png", new Color(0.48f, 0.62f, 0.44f, 1f));
            Texture2D pathTex = LoadInkTile("ink_ground_path.png") ?? EnsureWhiteboxSwatch("Tex_WhiteboxPath.png", new Color(0.76f, 0.74f, 0.69f, 1f));
            var layers = new[]
            {
                EnsureTerrainLayer("TL_MountainGrass", meadowTex, 0.06f, 0.00f, 22f),
                EnsureTerrainLayer("TL_StonePath", pathTex, 0.14f, 0.00f, 12f),
                EnsureTerrainLayer("TL_CliffRock", EnsureWhiteboxSwatch("Tex_WhiteboxCliff.png", new Color(0.46f, 0.51f, 0.57f, 1f)), 0.12f, 0.02f, 14f),
                EnsureTerrainLayer("TL_HighPeakMistStone", EnsureWhiteboxSwatch("Tex_WhiteboxSummit.png", new Color(0.68f, 0.74f, 0.79f, 1f)), 0.10f, 0.00f, 16f)
            };
            data.terrainLayers = layers;

            BuildHeights(data);
            BuildAlphamaps(data);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();

            string matPath = TerrainDir + "/Mat_XianxiaTerrain.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            Shader terrainShader = Shader.Find("Xianxia/URP/MeadowStylizedTerrain");
            if (mat == null)
            {
                mat = new Material(terrainShader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else
            {
                mat.shader = terrainShader;
            }
            mat.SetFloat("_Smoothness", 0.08f);
            mat.SetFloat("_ExteriorDimStrength", 1.0f);
            EditorUtility.SetDirty(mat);

            GameObject go = Terrain.CreateTerrainGameObject(data);
            go.name = "Xianxia_CliffTerrain";
            go.transform.SetParent(parent, false);
            go.transform.position = Origin;

            Terrain terrain = go.GetComponent<Terrain>();
            terrain.drawInstanced = false;
            terrain.heightmapPixelError = 3f;
            terrain.basemapDistance = 250f;
            terrain.shadowCastingMode = ShadowCastingMode.On;
            terrain.materialTemplate = mat;
            return terrain;
        }

        public static InfiniteTerrainManager BuildInfiniteTerrain(Transform parent)
        {
            Directory.CreateDirectory(TerrainDir);
            Texture2D pathTex = LoadInkTile("ink_ground_path.png") ?? EnsureWhiteboxSwatch("Tex_WhiteboxPath.png", new Color(0.76f, 0.74f, 0.69f, 1f));

            string matPath = TerrainDir + "/Mat_InfiniteBiomeTerrain.mat";
            Shader sh = Shader.Find("Xianxia/URP/InfiniteBiomeTerrain");
            if (sh == null) throw new System.Exception("Missing shader Xianxia/URP/InfiniteBiomeTerrain");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, matPath); }
            else mat.shader = sh;
            mat.SetTexture("_PathMap", pathTex);
            mat.SetFloat("_Smoothness", 0.08f);
            mat.SetFloat("_ExteriorDimStrength", 1.0f);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();

            GameObject go = new GameObject("InfiniteTerrainManager");
            go.transform.SetParent(parent, false);
            var mgr = go.AddComponent<InfiniteTerrainManager>();
            mgr.config = WorldGenConfig.Default;
            mgr.terrainMaterial = mat;
            mgr.worldRoot = parent;
            mgr.chunkSize = 64f;
            mgr.viewRadiusChunks = 8;
            mgr.colliderRadiusChunks = 1;
            mgr.BuildImmediateAround(Vector3.zero, 8);

            Shader distSh = Shader.Find("Xianxia/URP/DistantBiomeTerrain");
            if (distSh == null) throw new System.Exception("Missing shader Xianxia/URP/DistantBiomeTerrain");
            string distMatPath = TerrainDir + "/Mat_DistantBiomeTerrain.mat";
            Material distMat = AssetDatabase.LoadAssetAtPath<Material>(distMatPath);
            if (distMat == null) { distMat = new Material(distSh); AssetDatabase.CreateAsset(distMat, distMatPath); }
            else distMat.shader = distSh;
            distMat.SetFloat("_Smoothness", 0.08f);
            distMat.SetFloat("_ExteriorDimStrength", 1.0f);
            EditorUtility.SetDirty(distMat);
            AssetDatabase.SaveAssets();

            var clipGo = new GameObject("DistantTerrainClipmap");
            clipGo.transform.SetParent(go.transform, false);
            var clip = clipGo.AddComponent<DistantTerrainClipmapRenderer>();
            clip.bakeCompute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Project/Art/Shaders/DistantClipmapBake.compute");
            clip.cullCompute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Project/Art/Shaders/DistantClipmapCull.compute");
            clip.distantMaterial = distMat;
            clip.infiniteTerrain = mgr;

            BuildBiomeFloraAndHerbs(go.transform, mgr);
            return mgr;
        }

        private static void BuildBiomeFloraAndHerbs(Transform parent, InfiniteTerrainManager mgr)
        {
            Shader floraSh = Shader.Find("Xianxia/URP/BiomePropIndirectLit");
            if (floraSh == null) throw new System.Exception("Missing shader Xianxia/URP/BiomePropIndirectLit");
            var meshes = M3InkTreeMeshGen.EnsureAll();
            Mesh bambooCulmMesh = M3InkTreeMeshGen.EnsureBambooCulmMesh();

            var floraGo = new GameObject("BiomeFloraIndirect");
            floraGo.transform.SetParent(parent, false);
            var flora = floraGo.AddComponent<BiomeFloraIndirectRenderer>();
            flora.scatterCompute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Project/Art/Shaders/BiomeFloraScatter.compute");
            flora.infiniteTerrain = mgr;
            flora.trunkMesh = meshes.trunk; flora.broadleafCanopyMesh = meshes.broadleaf;
            flora.pineCanopyMesh = meshes.pine; flora.willowCanopyMesh = meshes.willow;
            flora.bambooCulmMesh = bambooCulmMesh; flora.bambooCrownMesh = meshes.bambooCrown;
            flora.reedMesh = meshes.reed;

            flora.barkMat = MakeFloraMat("Mat_FloraIndirect_Bark", floraSh, "ink_bark_trunk.png", false, 0.0f, 0.0f, 0.0f);
            flora.broadleafMat = MakeFloraMat("Mat_FloraIndirect_Broadleaf", floraSh, "ink_leaf_broadleaf.png", true, 0.14f, 1.0f, 0.42f);
            flora.pineMat = MakeFloraMat("Mat_FloraIndirect_Pine", floraSh, "ink_leaf_pine.png", true, 0.10f, 1.0f, 0.35f);
            flora.willowMat = MakeFloraMat("Mat_FloraIndirect_Willow", floraSh, "ink_leaf_willow.png", true, 0.22f, 1.0f, 0.44f);
            flora.bambooCulmMat = MakeFloraMat("Mat_FloraIndirect_BambooCulm", floraSh, "ink_bark_bamboo.png", false, 0.08f, 0.0f, 0.0f);
            flora.bambooCrownMat = MakeFloraMat("Mat_FloraIndirect_BambooCrown", floraSh, "ink_leaf_bamboo.png", true, 0.18f, 1.0f, 0.42f);
            flora.reedMat = MakeFloraMat("Mat_FloraIndirect_Reeds", floraSh, "ink_reeds_tall.png", true, 0.26f, 0.0f, 0.48f);

            var herbGo = new GameObject("InfiniteBiomeHerbs");
            herbGo.transform.SetParent(parent, false);
            var spawner = herbGo.AddComponent<InfiniteBiomeHerbSpawner>();
            spawner.infiniteTerrain = mgr;
            spawner.stoneMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Mat_StoneTile.mat");
            spawner.lotusMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Mat_Herb_herb_wood_lotus.mat");
            spawner.dewMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Mat_Herb_herb_water_dew.mat");
            spawner.lingzhiMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Mat_Herb_herb_fire_lingzhi.mat");
            spawner.ginsengMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Materials/Mat_Herb_herb_earth_ginseng.mat");
        }

        private static Material MakeFloraMat(string name, Shader sh, string texFile, bool clip, float wind, float vcolSway, float sss)
        {
            string p = $"Assets/_Project/Art/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, p); } else m.shader = sh;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/_Project/Art/Textures/InkFoliage/{texFile}");
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_AlphaClip", clip ? 1f : 0f);
            m.SetFloat("_Cutoff", 0.36f);
            m.SetFloat("_WindStrength", wind);
            m.SetFloat("_SwayFromVertexColor", vcolSway);
            m.SetFloat("_TranslucencyStrength", sss);
            EditorUtility.SetDirty(m);
            return m;
        }

        public static float SampleWorldHeight(Terrain terrain, float worldX, float worldZ)
        {
            if (terrain != null)
                return terrain.SampleHeight(new Vector3(worldX, 0f, worldZ)) + terrain.transform.position.y;
            return XianxiaWorldGen.EvaluateHeight(worldX, worldZ, WorldGenConfig.Default);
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
            // Calm, spacious flat highland meadow with gentle distant foothills (no steep cliffs near yard).
            float gentleRoll =
                (Mathf.PerlinNoise(x * 0.011f + 3.1f, z * 0.011f + 5.7f) - 0.5f) * 3.4f +
                (Mathf.PerlinNoise(x * 0.026f + 17.4f, z * 0.026f + 9.2f) - 0.5f) * 1.1f;

            float radial = Mathf.Sqrt(x * x + z * z);
            float outerRise = SmoothStep(58f, 118f, radial) * 9.5f;
            float northBack = SmoothStep(48f, 110f, z) * 8.0f;
            float h = gentleRoll + outerRise * 0.55f + northBack;

            float trailW = TrailMask(x, z, out float trailY);
            if (trailW > 0f)
                h = Mathf.Lerp(h, trailY, trailW);

            // Lock the expanded 30x24 courtyard plateau slightly below y=0 to avoid Z-fighting.
            float padDist = Mathf.Max(Mathf.Abs(x) - 15.2f, Mathf.Abs(z) - 12.2f);
            if (padDist <= 0f) return -0.06f;
            if (padDist <= 0.6f) return Mathf.Lerp(-0.06f, 0f, SmoothStep(0f, 0.6f, padDist));
            if (padDist < 14.0f) return Mathf.Lerp(0f, h, SmoothStep(0.6f, 14.0f, padDist));
            return h;
        }

        private static float TrailMask(float x, float z, out float targetY)
        {
            float best = 0f;
            targetY = 0f;
            EvalTrailSeg(x, z, new Vector3(0f, 0f, -12.5f), new Vector3(-6f, -0.3f, -28f), 3.4f, 7.2f, ref best, ref targetY);
            EvalTrailSeg(x, z, new Vector3(-6f, -0.3f, -28f), new Vector3(-16f, -0.6f, -44f), 3.4f, 7.2f, ref best, ref targetY);
            EvalTrailSeg(x, z, new Vector3(15.5f, 0f, -1.5f), new Vector3(26f, 0.6f, 2f), 3.2f, 6.8f, ref best, ref targetY);
            EvalTrailSeg(x, z, new Vector3(26f, 0.6f, 2f), new Vector3(36f, 1.2f, 8f), 3.2f, 6.8f, ref best, ref targetY);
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

                    float pad = Mathf.Max(Mathf.Abs(x) - 15.5f, Mathf.Abs(z) - 12.5f);
                    float yardCollar = 1f - SmoothStep(0f, 3.0f, pad);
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

        private static Texture2D LoadInkTile(string fileName)
        {
            string path = "Assets/_Project/Art/Textures/InkFoliage/" + fileName;
            if (!File.Exists(path)) return null;
            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.sRGBTexture = true; importer.mipmapEnabled = true;
                importer.filterMode = FilterMode.Bilinear; importer.wrapMode = TextureWrapMode.Repeat;
                importer.alphaIsTransparency = false; importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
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
