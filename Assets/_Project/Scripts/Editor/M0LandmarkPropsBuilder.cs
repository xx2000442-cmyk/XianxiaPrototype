using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Xianxia.Editor
{
    public static class M0LandmarkPropsBuilder
    {
        private const string MatDir = "Assets/_Project/Art/Materials";

        public static Light[] BuildAll(
            Transform envRoot, Terrain terrain,
            Material stoneMat, Material woodMat, Material capMat,
            Material plasterMat, Material roofMat, Material emissiveMat, Material bambooPoleMat)
        {
            var root = new GameObject("ScenicLandmarks").transform;
            root.SetParent(envRoot, false);
            var lights = new List<Light>();

            BuildSpiritSpringPond(root, stoneMat, capMat, plasterMat, bambooPoleMat);
            BuildCloudSea(root);
            M0DistantVistaBuilder.BuildAll(root);
            BuildCourtyardGateAndCurbs(root, stoneMat, capMat, emissiveMat, lights);
            BuildSouthWestTrailAndDeck(root, terrain, stoneMat, woodMat, capMat, emissiveMat, lights);
            BuildEastTrestleAndPavilion(root, terrain, stoneMat, woodMat, capMat, roofMat, emissiveMat, lights);
            return lights.ToArray();
        }

        private static void BuildSpiritSpringPond(
            Transform parent, Material stoneMat, Material capMat, Material plasterMat, Material bambooPoleMat)
        {
            var pond = new GameObject("SpiritSpringPond").transform;
            pond.SetParent(parent, false);
            pond.position = new Vector3(-11.4f, 0f, 1.4f);

            // Outer stone coping curbs framing a 3.4 x 4.8 basin.
            MakeBox("Rim_N", pond, new Vector3(0f, 0.13f, 2.28f), new Vector3(3.4f, 0.26f, 0.24f), stoneMat);
            MakeBox("Rim_S", pond, new Vector3(0f, 0.13f, -2.28f), new Vector3(3.4f, 0.26f, 0.24f), stoneMat);
            MakeBox("Rim_E", pond, new Vector3(1.58f, 0.13f, 0f), new Vector3(0.24f, 0.26f, 4.32f), stoneMat);
            MakeBox("Rim_W", pond, new Vector3(-1.58f, 0.13f, 0f), new Vector3(0.24f, 0.26f, 4.32f), stoneMat);
            MakeBox("BasinFloor", pond, new Vector3(0f, 0.02f, 0f), new Vector3(3.0f, 0.04f, 4.4f), capMat);

            Material waterMat = SaveOrLoadMat(MatDir + "/Mat_SpiritWater.mat", "Xianxia/URP/SpiritWaterLit");
            var water = GameObject.CreatePrimitive(PrimitiveType.Quad);
            water.name = "SpiritWaterSurface";
            water.transform.SetParent(pond, false);
            water.transform.localPosition = new Vector3(0f, 0.18f, 0f);
            water.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            water.transform.localScale = new Vector3(3.0f, 4.4f, 1f);
            Object.DestroyImmediate(water.GetComponent<Collider>());
            var wRen = water.GetComponent<Renderer>();
            wRen.sharedMaterial = waterMat;
            wRen.shadowCastingMode = ShadowCastingMode.Off;

            // Minimal whitebox jade rock island and bamboo water spout.
            var rockA = MakeBox("JadeRock_A", pond, new Vector3(-0.65f, 0.36f, 1.35f), new Vector3(0.95f, 0.65f, 0.85f), plasterMat);
            rockA.transform.localRotation = Quaternion.Euler(6f, 22f, -4f);
            var rockB = MakeBox("JadeRock_B", pond, new Vector3(0.10f, 0.24f, 1.65f), new Vector3(0.55f, 0.42f, 0.55f), stoneMat);
            rockB.transform.localRotation = Quaternion.Euler(-4f, -18f, 5f);
            var spout = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            spout.name = "BambooSpout";
            spout.transform.SetParent(pond, false);
            spout.transform.localPosition = new Vector3(-0.45f, 0.52f, 1.85f);
            spout.transform.localRotation = Quaternion.Euler(72f, 18f, 0f);
            spout.transform.localScale = new Vector3(0.10f, 0.48f, 0.10f);
            Object.DestroyImmediate(spout.GetComponent<Collider>());
            spout.GetComponent<Renderer>().sharedMaterial = bambooPoleMat;

            var rpGo = new GameObject("SpiritPond_ReflectionProbe");
            rpGo.transform.SetParent(pond, false);
            rpGo.transform.localPosition = new Vector3(0f, 1.1f, 0f);
            var rp = rpGo.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Realtime;
            rp.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            rp.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            rp.hdr = true;
            rp.boxProjection = true;
            rp.resolution = 256;
            rp.importance = 2;
            rp.blendDistance = 1.5f;
            rp.size = new Vector3(9f, 7f, 10f);
        }

        private static void BuildCloudSea(Transform parent)
        {
            var sheet = M0DistantVistaBuilder.EnsureCloudSheetMesh();

            var abyssMat = SaveOrLoadMat(MatDir + "/Mat_CloudSeaAbyss.mat", "Xianxia/URP/CloudSeaMist");
            abyssMat.SetFloat("_Opacity", 0.96f);
            abyssMat.SetFloat("_BaseFill", 0.90f);
            abyssMat.SetFloat("_WaveAmp", 2.4f);
            abyssMat.SetVector("_DriftSpeed", new Vector4(-0.005f, 0.002f, 0f, 0f));
            abyssMat.SetFloat("_SoftDepth", 12.5f);
            abyssMat.SetFloat("_NoiseScale", 0.011f);
            EditorUtility.SetDirty(abyssMat);

            var midMat = SaveOrLoadMat(MatDir + "/Mat_CloudSeaMid.mat", "Xianxia/URP/CloudSeaMist");
            midMat.SetFloat("_Opacity", 0.72f);
            midMat.SetFloat("_BaseFill", 0.22f);
            midMat.SetFloat("_WaveAmp", 2.0f);
            midMat.SetVector("_DriftSpeed", new Vector4(0.010f, 0.004f, 0f, 0f));
            midMat.SetFloat("_SoftDepth", 9.0f);
            midMat.SetFloat("_NoiseScale", 0.016f);
            EditorUtility.SetDirty(midMat);

            var wispMat = SaveOrLoadMat(MatDir + "/Mat_CloudSeaHighWisps.mat", "Xianxia/URP/CloudSeaMist");
            wispMat.SetFloat("_Opacity", 0.38f);
            wispMat.SetFloat("_BaseFill", 0.0f);
            wispMat.SetFloat("_WaveAmp", 1.2f);
            wispMat.SetVector("_DriftSpeed", new Vector4(0.016f, -0.006f, 0f, 0f));
            wispMat.SetFloat("_SoftDepth", 7.5f);
            wispMat.SetFloat("_NoiseScale", 0.023f);
            EditorUtility.SetDirty(wispMat);

            CreateCloudLayer("CloudSea_AbyssBase", parent, new Vector3(0f, -15.5f, -55f), new Vector3(620f, 620f, 1f), sheet, abyssMat);
            CreateCloudLayer("CloudSea_MidBillow", parent, new Vector3(0f, -10.5f, -45f), new Vector3(520f, 520f, 1f), sheet, midMat);
            CreateCloudLayer("CloudSea_HighWisps", parent, new Vector3(0f, -5.2f, -42f), new Vector3(420f, 420f, 1f), sheet, wispMat);
        }

        private static void CreateCloudLayer(string name, Transform parent, Vector3 pos, Vector3 scale, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private static void BuildCourtyardGateAndCurbs(
            Transform parent, Material stoneMat, Material capMat, Material emissiveMat, List<Light> lights)
        {
            var grp = new GameObject("CourtyardCurbsAndGate").transform;
            grp.SetParent(parent, false);

            // Low architectural perimeter curbs framing the 30x24 courtyard, leaving South & East trailheads open.
            MakeBox("Curb_N", grp, new Vector3(0f, 0.12f, 11.87f), new Vector3(30.0f, 0.24f, 0.26f), stoneMat);
            MakeBox("Curb_W", grp, new Vector3(-14.87f, 0.12f, 0f), new Vector3(0.26f, 0.24f, 23.5f), stoneMat);
            MakeBox("Curb_S_L", grp, new Vector3(-8.85f, 0.12f, -11.87f), new Vector3(12.3f, 0.24f, 0.26f), stoneMat);
            MakeBox("Curb_S_R", grp, new Vector3(8.85f, 0.12f, -11.87f), new Vector3(12.3f, 0.24f, 0.26f), stoneMat);
            MakeBox("Curb_E_N", grp, new Vector3(14.87f, 0.12f, 6.2f), new Vector3(0.26f, 0.24f, 11.6f), stoneMat);
            MakeBox("Curb_E_S", grp, new Vector3(14.87f, 0.12f, -7.6f), new Vector3(0.26f, 0.24f, 8.8f), stoneMat);

            lights.Add(BuildStoneLantern("StoneLantern_South_L", grp, new Vector3(-2.85f, 0f, -11.85f), stoneMat, capMat, emissiveMat, 9.0f));
            lights.Add(BuildStoneLantern("StoneLantern_South_R", grp, new Vector3(2.85f, 0f, -11.85f), stoneMat, capMat, emissiveMat, 9.0f));
        }

        private static void BuildSouthWestTrailAndDeck(
            Transform parent, Terrain terrain, Material stoneMat, Material woodMat, Material capMat, Material emissiveMat, List<Light> lights)
        {
            var grp = new GameObject("SW_TrailAndOverlook").transform;
            grp.SetParent(parent, false);

            Vector2[] pts = { new Vector2(0f, -12.5f), new Vector2(-6f, -28f), new Vector2(-16f, -44f) };
            int stepIdx = 0;
            for (int s = 0; s < pts.Length - 1; s++)
            {
                Vector2 dir = (pts[s + 1] - pts[s]).normalized;
                float yaw = Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg;
                for (int k = 0; k < 6; k++)
                {
                    float t = (k + 0.5f) / 6f;
                    Vector2 p = Vector2.Lerp(pts[s], pts[s + 1], t);
                    float y = M0TerrainBuilder.SampleWorldHeight(terrain, p.x, p.y);
                    var slab = MakeBox($"TrailSlab_{stepIdx++}", grp, new Vector3(p.x, y - 0.02f, p.y), new Vector3(2.8f, 0.16f, 1.4f), stoneMat);
                    slab.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    Object.DestroyImmediate(slab.GetComponent<Collider>());
                }
            }

            float deckY = M0TerrainBuilder.SampleWorldHeight(terrain, -16f, -44f) + 0.15f;
            var deck = new GameObject("SW_CliffOverlookDeck").transform;
            deck.SetParent(grp, false);
            deck.position = new Vector3(-16f, deckY, -44f);
            MakeBox("DeckFloor", deck, Vector3.zero, new Vector3(6.4f, 0.22f, 5.2f), woodMat);
            Vector3[] stilts = { new Vector3(-2.8f, -1.2f, -2.2f), new Vector3(2.8f, -1.2f, -2.2f), new Vector3(-2.8f, -1.2f, 2.2f), new Vector3(2.8f, -1.2f, 2.2f) };
            for (int i = 0; i < stilts.Length; i++) MakeBox($"Stilt_{i}", deck, stilts[i], new Vector3(0.32f, 2.4f, 0.32f), capMat);
            MakeBox("Rail_S", deck, new Vector3(0f, 0.95f, -2.48f), new Vector3(6.4f, 0.12f, 0.12f), capMat);
            MakeBox("Rail_W", deck, new Vector3(-3.08f, 0.95f, 0f), new Vector3(0.12f, 0.12f, 5.0f), capMat);
            MakeBox("Rail_E", deck, new Vector3(3.08f, 0.95f, 0f), new Vector3(0.12f, 0.12f, 5.0f), capMat);
            lights.Add(BuildStoneLantern("OverlookLantern", deck, new Vector3(2.4f, 0.11f, -2.0f), stoneMat, capMat, emissiveMat, 10.5f));
        }

        private static void BuildEastTrestleAndPavilion(
            Transform parent, Terrain terrain, Material stoneMat, Material woodMat, Material capMat,
            Material roofMat, Material emissiveMat, List<Light> lights)
        {
            var grp = new GameObject("East_TrestleAndPavilion").transform;
            grp.SetParent(parent, false);

            Vector3 p0 = new Vector3(15.5f, 0.05f, -1.5f);
            Vector3 p1 = new Vector3(26.0f, M0TerrainBuilder.SampleWorldHeight(terrain, 26f, 2f) + 0.25f, 2.0f);
            float pavY = M0TerrainBuilder.SampleWorldHeight(terrain, 36.0f, 8.0f) + 0.18f;
            Vector3 p2 = new Vector3(33.6f, pavY + 0.05f, 6.4f);

            BuildTrestleSegment("Trestle_Seg0", grp, p0, p1, 2.5f, woodMat, capMat);
            BuildTrestleSegment("Trestle_Seg1", grp, p1, p2, 2.5f, woodMat, capMat);

            var pav = new GameObject("East_LookoutPavilion").transform;
            pav.SetParent(grp, false);
            pav.position = new Vector3(36.0f, pavY, 8.0f);
            MakeBox("Plinth", pav, new Vector3(0f, -1.1f, 0f), new Vector3(6.0f, 2.2f, 6.0f), stoneMat);
            MakeBox("Deck", pav, Vector3.zero, new Vector3(5.8f, 0.24f, 5.8f), woodMat);

            Vector3[] cols = { new Vector3(-2.55f, 1.6f, -2.55f), new Vector3(2.55f, 1.6f, -2.55f), new Vector3(-2.55f, 1.6f, 2.55f), new Vector3(2.55f, 1.6f, 2.55f) };
            for (int i = 0; i < cols.Length; i++) MakeBox($"Pillar_{i}", pav, cols[i], new Vector3(0.28f, 3.0f, 0.28f), capMat);
            MakeBox("Rail_N", pav, new Vector3(0f, 0.88f, 2.62f), new Vector3(5.0f, 0.12f, 0.12f), capMat);
            MakeBox("Rail_S", pav, new Vector3(0f, 0.88f, -2.62f), new Vector3(5.0f, 0.12f, 0.12f), capMat);
            MakeBox("Rail_E", pav, new Vector3(2.62f, 0.88f, 0f), new Vector3(0.12f, 0.12f, 5.0f), capMat);

            MakeBox("Roof_Lower", pav, new Vector3(0f, 3.25f, 0f), new Vector3(7.4f, 0.36f, 7.4f), roofMat);
            MakeBox("Roof_Upper", pav, new Vector3(0f, 3.85f, 0f), new Vector3(4.2f, 0.55f, 4.2f), roofMat);
            MakeBox("Roof_Finial", pav, new Vector3(0f, 4.35f, 0f), new Vector3(0.65f, 0.65f, 0.65f), capMat);

            var lCore = MakeBox("PavilionLanternCore", pav, new Vector3(0f, 2.55f, 0f), new Vector3(0.42f, 0.48f, 0.42f), emissiveMat);
            Object.DestroyImmediate(lCore.GetComponent<Collider>());
            var pl = lCore.AddComponent<Light>();
            pl.type = LightType.Point;
            pl.color = new Color(1.0f, 0.68f, 0.32f);
            pl.range = 12.5f;
            pl.intensity = 0.6f;
            pl.shadows = LightShadows.None;
            lights.Add(pl);
        }

        private static void BuildTrestleSegment(string name, Transform parent, Vector3 a, Vector3 b, float width, Material woodMat, Material capMat)
        {
            var seg = new GameObject(name).transform;
            seg.SetParent(parent, false);
            Vector3 delta = b - a;
            float len = delta.magnitude;
            seg.position = (a + b) * 0.5f;
            seg.rotation = Quaternion.LookRotation(delta.normalized, Vector3.up);

            // Smooth invisible ramp collider aligned to plank tops.
            var ramp = new GameObject("WalkRamp");
            ramp.transform.SetParent(seg, false);
            ramp.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            var col = ramp.AddComponent<BoxCollider>();
            col.size = new Vector3(width, 0.14f, len + 0.4f);

            int planks = Mathf.Max(8, Mathf.CeilToInt(len / 0.68f));
            for (int i = 0; i < planks; i++)
            {
                float z = -len * 0.5f + (i + 0.5f) * (len / planks);
                var p = MakeBox($"Plank_{i}", seg, new Vector3(0f, -0.04f, z), new Vector3(width, 0.10f, 0.58f), woodMat);
                Object.DestroyImmediate(p.GetComponent<Collider>());
            }
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (width * 0.5f - 0.08f);
                var rail = MakeBox($"Handrail_{side}", seg, new Vector3(x, 0.85f, 0f), new Vector3(0.10f, 0.10f, len), capMat);
                Object.DestroyImmediate(rail.GetComponent<Collider>());
                for (int k = 0; k <= 2; k++)
                {
                    float t = k * 0.5f;
                    Vector3 wp = Vector3.Lerp(a, b, t) + seg.right * x;
                    MakeBox($"Post_{side}_{k}", parent, wp + new Vector3(0f, -1.6f, 0f), new Vector3(0.16f, 5.0f, 0.16f), capMat);
                }
            }
        }

        private static Light BuildStoneLantern(string name, Transform parent, Vector3 pos, Material stoneMat, Material capMat, Material emissiveMat, float range)
        {
            var go = new GameObject(name).transform;
            go.SetParent(parent, false);
            go.localPosition = pos;
            MakeBox("Base", go, new Vector3(0f, 0.72f, 0f), new Vector3(0.42f, 1.44f, 0.42f), stoneMat);
            MakeBox("Cap", go, new Vector3(0f, 1.92f, 0f), new Vector3(0.74f, 0.18f, 0.74f), capMat);
            var core = MakeBox("Core", go, new Vector3(0f, 1.62f, 0f), new Vector3(0.32f, 0.34f, 0.32f), emissiveMat);
            Object.DestroyImmediate(core.GetComponent<Collider>());
            var l = core.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1.0f, 0.66f, 0.30f); l.range = range; l.intensity = 0.6f; l.shadows = LightShadows.None;
            return l;
        }

        private static Material SaveOrLoadMat(string path, string shaderName)
        {
            Shader sh = Shader.Find(shaderName);
            if (sh == null) throw new System.Exception("Missing shader " + shaderName);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = sh;
            return mat;
        }

        private static GameObject MakeBox(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }
    }
}
