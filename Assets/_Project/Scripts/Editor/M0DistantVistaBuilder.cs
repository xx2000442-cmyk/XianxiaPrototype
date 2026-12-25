using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Xianxia.Editor
{
    public static class M0DistantVistaBuilder
    {
        private const string MeshDir = "Assets/_Project/Art/Meshes";
        private const string MatDir = "Assets/_Project/Art/Materials";

        public static Mesh EnsureCloudSheetMesh()
        {
            Directory.CreateDirectory(MeshDir);
            string path = MeshDir + "/Mesh_CloudSeaSheet.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;
            var mesh = M0VistaMeshGen.CreateCloudSheetMesh(44);
            AssetDatabase.CreateAsset(mesh, path);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        public static void BuildAll(Transform landmarkRoot)
        {
            Directory.CreateDirectory(MeshDir);
            var vista = new GameObject("DistantMountainVista").transform;
            vista.SetParent(landmarkRoot, false);

            var sh = Shader.Find("Xianxia/URP/DistantMountainAerial");
            BuildRing(vista, "DistantPeaks_Ring1", "Mesh_DistantRing_Near.asset", "Mat_PeakRing_Near.mat", sh,
                101, 12, 165f, 225f, 88f, 138f, -30f,
                new Color(0.34f, 0.44f, 0.52f), new Color(0.17f, 0.25f, 0.34f), 0.18f, 52f);
            BuildRing(vista, "DistantPeaks_Ring2", "Mesh_DistantRing_Mid.asset", "Mat_PeakRing_Mid.mat", sh,
                202, 14, 255f, 335f, 128f, 196f, -34f,
                new Color(0.42f, 0.54f, 0.66f), new Color(0.24f, 0.34f, 0.46f), 0.40f, 76f);
            BuildRing(vista, "DistantPeaks_Ring3", "Mesh_DistantRing_Far.asset", "Mat_PeakRing_Far.mat", sh,
                303, 16, 375f, 465f, 172f, 255f, -38f,
                new Color(0.54f, 0.66f, 0.80f), new Color(0.34f, 0.46f, 0.60f), 0.64f, 102f);

            var sheet = EnsureCloudSheetMesh();
            var wispMat = SaveOrLoadMat(MatDir + "/Mat_PeakMistRibbon.mat", Shader.Find("Xianxia/URP/CloudSeaMist"));
            wispMat.SetFloat("_Opacity", 0.30f);
            wispMat.SetFloat("_WaveAmp", 2.2f);
            wispMat.SetFloat("_NoiseScale", 0.014f);
            wispMat.SetFloat("_SoftDepth", 12.0f);
            wispMat.SetVector("_DriftSpeed", new Vector4(0.014f, 0.004f, 0f, 0f));
            EditorUtility.SetDirty(wispMat);

            SpawnRibbon(vista, "PeakMistRibbon_N", new Vector3(0f, 26f, 195f), new Vector3(260f, 120f, 1f), sheet, wispMat);
            SpawnRibbon(vista, "PeakMistRibbon_E", new Vector3(195f, 22f, 15f), new Vector3(220f, 120f, 1f), sheet, wispMat);
            SpawnRibbon(vista, "PeakMistRibbon_W", new Vector3(-195f, 24f, 20f), new Vector3(220f, 120f, 1f), sheet, wispMat);
        }

        private static void BuildRing(
            Transform parent, string goName, string meshFile, string matFile, Shader sh,
            int seed, int count, float rMin, float rMax, float hMin, float hMax, float baseY,
            Color rock, Color shade, float aerial, float summitY)
        {
            string mPath = MeshDir + "/" + meshFile;
            string cleanName = Path.GetFileNameWithoutExtension(meshFile);
            var mesh = M0VistaMeshGen.CreateMountainRingMesh(cleanName, seed, count, rMin, rMax, hMin, hMax, baseY);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(mPath);
            if (existing != null) { EditorUtility.CopySerialized(mesh, existing); existing.name = cleanName; Object.DestroyImmediate(mesh); mesh = existing; }
            else { AssetDatabase.CreateAsset(mesh, mPath); }
            EditorUtility.SetDirty(mesh);

            var mat = SaveOrLoadMat(MatDir + "/" + matFile, sh);
            mat.SetColor("_RockColor", rock);
            mat.SetColor("_ShadeColor", shade);
            mat.SetColor("_SummitColor", new Color(0.80f, 0.87f, 0.94f));
            mat.SetColor("_AerialTint", new Color(0.68f, 0.81f, 0.94f));
            mat.SetFloat("_AerialStrength", aerial);
            mat.SetFloat("_SummitStartY", summitY);
            EditorUtility.SetDirty(mat);

            var go = new GameObject(goName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var ren = go.AddComponent<MeshRenderer>();
            ren.sharedMaterial = mat;
            ren.shadowCastingMode = ShadowCastingMode.Off;
            ren.receiveShadows = false;
        }

        private static void SpawnRibbon(Transform parent, string name, Vector3 pos, Vector3 scale, Mesh mesh, Material mat)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.transform.position = pos; go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var ren = go.AddComponent<MeshRenderer>();
            ren.sharedMaterial = mat; ren.shadowCastingMode = ShadowCastingMode.Off; ren.receiveShadows = false;
        }

        private static Material SaveOrLoadMat(string path, Shader sh)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = sh;
            return mat;
        }
    }
}