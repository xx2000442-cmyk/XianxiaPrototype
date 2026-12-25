using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Xianxia.Editor
{
    /// <summary>
    /// Generates a dense 18-blade curved 3D velvet grass patch mesh for GPU indirect instancing.
    /// Upward-biased normals produce seamless silky shading matching the stylized meadow terrain.
    /// </summary>
    internal static class M3VelvetGrassMeshGen
    {
        private const string MeshDir = "Assets/_Project/Art/Meshes/InkFoliage";
        private const string PatchPath = MeshDir + "/Mesh_VelvetGrassPatch.asset";

        public static Mesh EnsurePatchMesh()
        {
            Directory.CreateDirectory(MeshDir);
            if (AssetDatabase.LoadAssetAtPath<Mesh>(PatchPath) != null)
                AssetDatabase.DeleteAsset(PatchPath);

            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var c = new List<Color>();
            var t = new List<int>();
            var rng = new System.Random(20260401);
            float Rf(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            const int bladeCount = 28;
            const int vSegs = 3; // 4 rings: base, 33%, 67%, pointed tip
            for (int b = 0; b < bladeCount; b++)
            {
                float r = Mathf.Sqrt((float)rng.NextDouble()) * 0.88f;
                float a = Rf(0f, Mathf.PI * 2f);
                Vector3 root = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                float yaw = Rf(0f, Mathf.PI * 2f);
                Vector3 right = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
                Vector3 outDir = new Vector3(-Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));

                float h = Rf(0.22f, 0.40f);
                float wBase = Rf(0.095f, 0.135f);
                float arch = Rf(0.11f, 0.24f);
                Color vcol = new Color(Rf(0f, 1f), Rf(0f, 1f), Rf(0.6f, 1.0f), 1f);
                Vector3 nrm = (Vector3.up * 0.90f + outDir * 0.22f).normalized;

                int start = v.Count;
                for (int s = 0; s < vSegs; s++)
                {
                    float k = s / (float)vSegs;
                    float w = wBase * Mathf.Lerp(1.0f, 0.34f, k);
                    Vector3 ctr = root + Vector3.up * (h * k) + outDir * (arch * k * k);
                    v.Add(ctr - right * (w * 0.5f));
                    v.Add(ctr + right * (w * 0.5f));
                    n.Add(nrm); n.Add(nrm);
                    uv.Add(new Vector2(0f, k)); uv.Add(new Vector2(1f, k));
                    c.Add(vcol); c.Add(vcol);
                }
                // Pointed blade tip
                Vector3 tip = root + Vector3.up * h + outDir * arch;
                v.Add(tip); n.Add(Vector3.up); uv.Add(new Vector2(0.5f, 1f)); c.Add(vcol);

                for (int s = 0; s < vSegs - 1; s++)
                {
                    int row = start + s * 2;
                    t.AddRange(new[] { row, row + 2, row + 1, row + 1, row + 2, row + 3 });
                }
                int lastRow = start + (vSegs - 1) * 2;
                int tipIdx = start + vSegs * 2;
                t.AddRange(new[] { lastRow, tipIdx, lastRow + 1 });
            }

            var mesh = new Mesh { name = "Mesh_VelvetGrassPatch" };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetColors(c); mesh.SetTriangles(t, 0);
            mesh.bounds = new Bounds(new Vector3(0f, 0.35f, 0f), new Vector3(2.4f, 1.4f, 2.4f));
            AssetDatabase.CreateAsset(mesh, PatchPath);
            AssetDatabase.SaveAssets();
            return mesh;
        }
    }
}
