using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Xianxia.Runtime;

namespace Xianxia.Editor
{
    internal static class M3InkFoliageBuilder
    {
        private const string TexDir = "Assets/_Project/Art/Textures/InkFoliage";
        private const string MatDir = "Assets/_Project/Art/Materials";
        private const string DataPath = "Assets/_Project/Art/Terrain/InkGrassSeaData.asset";

        public static FluidWindFieldController BuildAll(Transform envRoot, Terrain terrain, Material fallbackNodeMat)
        {
            var meshes = M3InkTreeMeshGen.EnsureAll();
            var mats = EnsureMaterials();
            var grassData = BuildGrassSeaData(terrain);

            var seaGo = new GameObject("InkGrassSea");
            seaGo.transform.SetParent(envRoot, false);
            var sea = seaGo.AddComponent<InkGrassSeaRenderer>();
            sea.data = grassData;
            sea.grassMesh = meshes.grass; sea.reedMesh = meshes.reed;
            sea.grassMat = mats.grass; sea.flowerMat = mats.flower;
            sea.reedMat = mats.reed; sea.shrubMat = mats.shrub;
            sea.castShadows = ShadowCastingMode.Off; sea.receiveShadows = true;

            var windCtrl = seaGo.AddComponent<FluidWindFieldController>();
            windCtrl.fluidCompute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Project/Art/Shaders/FluidWind2D.compute");

            seaGo.AddComponent<MeadowSeasonController>();
            var velvet = seaGo.AddComponent<VelvetGrassFieldRenderer>();
            velvet.scatterCompute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Project/Art/Shaders/VelvetGrassScatter.compute");
            velvet.heightBakeCompute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Project/Art/Shaders/VelvetGrassHeightBake.compute");
            velvet.patchMesh = M3VelvetGrassMeshGen.EnsurePatchMesh();
            velvet.grassMaterial = EnsureVelvetGrassMaterial();
            velvet.terrain = terrain;

            var forest = new GameObject("InkWashForest").transform;
            forest.SetParent(envRoot, false);
            PlaceHeroTrees(forest, terrain, meshes.trunk, meshes.broadleaf, meshes.willow, meshes.pine, mats.trunk, mats.leafBroad, mats.leafWillow, mats.leafPine);
            PlaceBambooGroves(forest, terrain, meshes.bambooCrown, mats.culm, mats.leafBamboo, fallbackNodeMat);
            BuildMeadowBreezeMotes(forest);
            windCtrl.chaffParticles = BuildFluidWindChaff(forest);
            return windCtrl;
        }

        private struct FolMats { public Material grass, flower, reed, shrub, leafBroad, leafPine, leafWillow, leafBamboo, trunk, culm; }

        private static FolMats EnsureMaterials()
        {
            Shader folSh = Shader.Find("Xianxia/URP/PixelFoliageLit");
            Shader cutSh = Shader.Find("Xianxia/URP/SharpBilinearCutawayLit");
            Color rootTint = new Color(0.76f, 0.81f, 0.72f);
            Color inkShd = new Color(0.30f, 0.38f, 0.42f);
            FolMats m;
            m.grass = MakeFolMat("Mat_InkGrass", folSh, "ink_grass_tuft.png", 0.34f, false, 0.20f, 1.55f, 0.95f, 0.36f, 0.18f, rootTint, inkShd, 1f, 0.92f, 0.10f, 0.40f);
            m.flower = MakeFolMat("Mat_InkGrassFlower", folSh, "ink_grass_flower.png", 0.34f, false, 0.22f, 1.60f, 0.95f, 0.34f, 0.18f, rootTint, inkShd, 1f, 0.95f, 0.12f, 0.40f);
            m.reed = MakeFolMat("Mat_InkReeds", folSh, "ink_reeds_tall.png", 0.32f, false, 0.22f, 1.45f, 1.15f, 0.40f, 0.24f, rootTint, inkShd, 1f, 1.20f, 0.16f, 0.52f);
            m.shrub = MakeFolMat("Mat_InkShrub", folSh, "ink_root_shrub.png", 0.36f, false, 0.10f, 1.25f, 0.55f, 0.42f, 0.06f, rootTint, inkShd, 1f, 0.35f, 0.04f, 0.40f);
            m.leafBroad = MakeFolMat("Mat_InkLeafBroadleaf", folSh, "ink_leaf_broadleaf.png", 0.38f, true, 0.14f, 1.25f, 0.18f, 0.52f, 0.08f, Color.white, inkShd, 0f, 0.30f, 0.05f, 0.40f);
            m.leafPine = MakeFolMat("Mat_InkLeafPine", folSh, "ink_leaf_pine.png", 0.38f, true, 0.10f, 1.10f, 0.12f, 0.48f, 0.05f, Color.white, new Color(0.22f, 0.30f, 0.34f), 0f, 0.30f, 0.05f, 0.40f);
            m.leafWillow = MakeFolMat("Mat_InkLeafWillow", folSh, "ink_leaf_willow.png", 0.36f, true, 0.22f, 1.35f, 0.25f, 0.46f, 0.09f, Color.white, inkShd, 0f, 0.30f, 0.05f, 0.40f);
            m.leafBamboo = MakeFolMat("Mat_InkLeafBamboo", folSh, "ink_leaf_bamboo.png", 0.36f, true, 0.18f, 1.45f, 0.22f, 0.44f, 0.08f, Color.white, new Color(0.24f, 0.34f, 0.32f), 0f, 0.30f, 0.05f, 0.40f);
            m.trunk = MakeBarkMat("Mat_InkTreeBark", cutSh, "ink_bark_trunk.png", new Color(0.95f, 0.92f, 0.88f));
            m.culm = MakeBarkMat("Mat_InkBambooCulm", cutSh, "ink_bark_bamboo.png", new Color(0.92f, 0.96f, 0.90f));
            return m;
        }

        private static Texture2D LoadTex(string file, bool isCutout)
        {
            string p = $"{TexDir}/{file}";
            if (!File.Exists(Path.Combine(Directory.GetCurrentDirectory(), p))) return null;
            AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(p) is TextureImporter imp)
            {
                imp.filterMode = FilterMode.Bilinear; imp.mipmapEnabled = true;
                imp.mipMapBias = -0.30f; imp.alphaIsTransparency = isCutout;
                imp.wrapMode = isCutout ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                imp.textureCompression = TextureImporterCompression.CompressedHQ;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        private static Material MakeFolMat(string nm, Shader sh, string texFile, float cutoff, bool vcolSway, float windStr, float windSpd,
            float bend, float inkStr, float waveTint, Color gndCol, Color inkShd,
            float arcBend, float fluidScale, float tipFlutter, float translucency)
        {
            string p = $"{MatDir}/{nm}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, p); } else m.shader = sh;
            m.enableInstancing = true;
            m.SetTexture("_BaseMap", LoadTex(texFile, true)); m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Cutoff", cutoff); m.SetFloat("_Smoothness", 0.08f); m.SetFloat("_UseSharpBilinear", 0f);
            m.SetFloat("_SkipVfaceFlip", 1f); m.SetFloat("_SwayFromVertexColor", vcolSway ? 1f : 0f);
            m.SetFloat("_WindStrength", windStr); m.SetFloat("_WindSpeed", windSpd); m.SetFloat("_BendStrength", bend);
            m.SetFloat("_InkWashStrength", inkStr); m.SetColor("_InkShadowTint", inkShd);
            m.SetFloat("_GrassWaveTint", waveTint); m.SetColor("_GroundBlendColor", gndCol);
            m.SetFloat("_GroundBlendHeight", vcolSway ? 0f : 0.28f);
            m.SetFloat("_TranslucencyStrength", translucency); m.SetColor("_TranslucencyColor", new Color(0.76f, 0.90f, 0.68f));
            m.SetFloat("_ArcBendMode", arcBend); m.SetFloat("_FluidBendScale", fluidScale); m.SetFloat("_TipFlutterStrength", tipFlutter);
            m.SetFloat("_ExteriorDimStrength", 1f);
            EditorUtility.SetDirty(m); return m;
        }

        private static Material MakeBarkMat(string nm, Shader sh, string texFile, Color tint)
        {
            string p = $"{MatDir}/{nm}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, p); } else m.shader = sh;
            m.SetTexture("_BaseMap", LoadTex(texFile, false)); m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", 0.06f); m.SetFloat("_Metallic", 0f);
            m.SetFloat("_UseSharpBilinear", 0f); m.SetFloat("_UseDitherCutaway", 1f); m.SetFloat("_ExteriorDimStrength", 1f);
            EditorUtility.SetDirty(m); return m;
        }

        private static InkGrassSeaData BuildGrassSeaData(Terrain t) => M3InkGrassPlacer.BuildDataAsset(DataPath, t);

        private static void PlaceHeroTrees(Transform root, Terrain t, Mesh trunk, Mesh broad, Mesh willow, Mesh pine,
            Material mTrunk, Material mBroad, Material mWillow, Material mPine)
        {
            void Tree(string nm, float x, float z, float s, float yaw, Mesh can, Material mCan)
            {
                float y = M0TerrainBuilder.SampleWorldHeight(t, x, z) - 0.12f;
                var go = new GameObject(nm); go.transform.SetParent(root, false);
                go.transform.position = new Vector3(x, y, z); go.transform.rotation = Quaternion.Euler(0f, yaw, 0f); go.transform.localScale = Vector3.one * s;
                var tk = new GameObject("Trunk"); tk.transform.SetParent(go.transform, false);
                tk.AddComponent<MeshFilter>().sharedMesh = trunk;
                var tkr = tk.AddComponent<MeshRenderer>(); tkr.sharedMaterial = mTrunk; tkr.shadowCastingMode = ShadowCastingMode.On; tkr.receiveShadows = true;
                var col = tk.AddComponent<CapsuleCollider>(); col.radius = 0.55f; col.height = 4.2f; col.center = new Vector3(0f, 2.0f, 0f);
                var cn = new GameObject("Canopy"); cn.transform.SetParent(go.transform, false);
                cn.AddComponent<MeshFilter>().sharedMesh = can;
                var cnr = cn.AddComponent<MeshRenderer>(); cnr.sharedMaterial = mCan; cnr.shadowCastingMode = ShadowCastingMode.On; cnr.receiveShadows = true;
            }
            (float x, float z, float s, float yaw)[] broads = { (-22f, -15f, 1.38f, 24f), (21f, -18f, 1.32f, 145f), (-24f, 14f, 1.45f, 80f), (22f, 18f, 1.42f, 210f), (-8f, 24f, 1.50f, 320f), (10f, -29f, 1.25f, 65f) };
            for (int i = 0; i < broads.Length; i++) Tree($"InkTree_Broad_{i}", broads[i].x, broads[i].z, broads[i].s, broads[i].yaw, broad, mBroad);
            (float x, float z, float s, float yaw)[] willows = { (-18f, 4f, 1.22f, 15f), (-19f, -5f, 1.15f, 128f), (-11f, -20f, 1.28f, 250f), (-26f, -26f, 1.25f, 52f) };
            for (int i = 0; i < willows.Length; i++) Tree($"InkTree_Willow_{i}", willows[i].x, willows[i].z, willows[i].s, willows[i].yaw, willow, mWillow);
            (float x, float z, float s, float yaw)[] pines = { (19f, 29f, 1.45f, 30f), (-16f, 31f, 1.55f, 110f), (0f, 34f, 1.62f, 210f), (32f, -8f, 1.40f, 85f), (38f, 20f, 1.50f, 195f), (-35f, 12f, 1.42f, 295f), (-34f, -14f, 1.35f, 45f), (29f, -29f, 1.40f, 160f), (-24f, -42f, 1.48f, 235f) };
            for (int i = 0; i < pines.Length; i++) Tree($"InkTree_Pine_{i}", pines[i].x, pines[i].z, pines[i].s, pines[i].yaw, pine, mPine);
        }

        private static void PlaceBambooGroves(Transform root, Terrain t, Mesh crown, Material culmMat, Material leafMat, Material nodeMat)
        {
            (float x, float y)[] spots = { (-12.5f, -8.5f), (-13.4f, -4.5f), (12.2f, -8.2f), (13.2f, -4.2f), (-10.5f, 9.6f), (10.8f, 9.4f), (-18f, -16f), (-21f, -30f), (18f, -9f), (24f, 6f), (31f, 13f), (-19f, 12f), (19f, 12f), (-26f, -4f), (27f, -12f), (-10f, 18f), (10f, 19f), (-26f, -36f) };
            for (int i = 0; i < spots.Length; i++)
            {
                bool inYard = Mathf.Abs(spots[i].x) <= 14.8f && Mathf.Abs(spots[i].y) <= 11.8f;
                float y = inYard ? 0f : M0TerrainBuilder.SampleWorldHeight(t, spots[i].x, spots[i].y);
                var grp = new GameObject($"InkBamboo_{i}").transform; grp.SetParent(root, false); grp.position = new Vector3(spots[i].x, y, spots[i].y);
                var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder); pole.transform.SetParent(grp, false);
                pole.transform.localPosition = new Vector3(0f, 2.7f, 0f); pole.transform.localRotation = Quaternion.Euler((i % 2 == 0 ? 1.5f : -1.5f), i * 29f, (i % 2 == 0 ? 3f : -3f));
                pole.transform.localScale = new Vector3(0.13f, 2.7f, 0.13f); pole.GetComponent<Renderer>().sharedMaterial = culmMat;
                var sub = GameObject.CreatePrimitive(PrimitiveType.Cylinder); sub.transform.SetParent(grp, false);
                sub.transform.localPosition = new Vector3(0.32f, 2.0f, -0.18f); sub.transform.localRotation = Quaternion.Euler(-2f, i * 17f, -3.5f);
                sub.transform.localScale = new Vector3(0.095f, 2.0f, 0.095f); Object.DestroyImmediate(sub.GetComponent<Collider>()); sub.GetComponent<Renderer>().sharedMaterial = culmMat;
                var cr = new GameObject("Crown"); cr.transform.SetParent(grp, false); cr.transform.localRotation = Quaternion.Euler(0f, i * 47f, 0f);
                cr.AddComponent<MeshFilter>().sharedMesh = crown; var crr = cr.AddComponent<MeshRenderer>(); crr.sharedMaterial = leafMat; crr.shadowCastingMode = ShadowCastingMode.On;
            }
        }

        private static void BuildMeadowBreezeMotes(Transform root)
        {
            var go = new GameObject("MeadowBreezeMotes"); go.transform.SetParent(root, false); go.transform.position = new Vector3(0f, 4.2f, -4f);
            var ps = go.AddComponent<ParticleSystem>(); var main = ps.main;
            main.loop = true; main.prewarm = true; main.maxParticles = 140; main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.65f); main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.13f);
            main.startColor = new Color(0.95f, 0.96f, 0.88f, 0.72f);
            var em = ps.emission; em.rateOverTime = 16f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(58f, 8f, 52f);
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.x = 1.6f; vel.y = -0.35f; vel.z = 0.7f;
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_VfxAdditiveGlow.mat"); r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static ParticleSystem BuildFluidWindChaff(Transform root)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/Mat_VfxAdditiveGlow.mat");
            var go = new GameObject("FluidWindChaff"); go.transform.SetParent(root, false); go.transform.position = new Vector3(-22f, 2.2f, 0f);
            var ps = go.AddComponent<ParticleSystem>(); var main = ps.main;
            main.loop = true; main.prewarm = true; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 140; main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.8f); main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.08f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.86f, 0.82f, 0.68f, 0.55f), new Color(0.98f, 0.95f, 0.84f, 0.45f));
            var em = ps.emission; em.rateOverTime = 20f;
            var shMod = ps.shape; shMod.shapeType = ParticleSystemShapeType.Box; shMod.scale = new Vector3(36f, 4.0f, 36f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return ps;
        }

        private static Material EnsureVelvetGrassMaterial()
        {
            string matPath = MatDir + "/Mat_VelvetGrass.mat";
            Shader sh = Shader.Find("Xianxia/URP/VelvetGrassLit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, matPath); } else m.shader = sh;
            m.SetVector("_WindDirXZ", new Vector4(0.92f, 0.39f, 0f, 0f));
            m.SetFloat("_WindWaveFreq", 0.22f);
            m.SetFloat("_WindWaveSpeed", 2.15f);
            m.SetFloat("_BaseBendStrength", 0.28f);
            m.SetFloat("_FluidBendScale", 1.05f);
            m.SetFloat("_InteractorBend", 1.45f);
            m.SetFloat("_TranslucencyStrength", 0.38f);
            m.SetFloat("_ExteriorDimStrength", 1.0f);
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
