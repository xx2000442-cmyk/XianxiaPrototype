using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Xianxia.Editor
{
    internal static class M3InkTreeMeshGen
    {
        private const string MeshDir = "Assets/_Project/Art/Meshes/InkFoliage";

        public static (Mesh grass, Mesh reed, Mesh trunk, Mesh broadleaf, Mesh pine, Mesh willow, Mesh bambooCrown) EnsureAll()
        {
            Directory.CreateDirectory(MeshDir);
            return (
                SaveOrLoad("Mesh_InkGrassClump.asset", () => BuildCrossClump(1.12f, 0.78f, 3, 0.14f, 3)),
                SaveOrLoad("Mesh_InkReedClump.asset", () => BuildCrossClump(1.34f, 1.78f, 3, 0.22f, 5)),
                SaveOrLoad("Mesh_InkTreeTrunk.asset", BuildStylizedTrunk),
                SaveOrLoad("Mesh_InkCanopyBroadleaf.asset", BuildBroadleafCanopy),
                SaveOrLoad("Mesh_InkCanopyPine.asset", BuildPineCanopy),
                SaveOrLoad("Mesh_InkCanopyWillow.asset", BuildWillowCanopy),
                SaveOrLoad("Mesh_InkBambooCrown.asset", BuildBambooCrown)
            );
        }

        public static Mesh EnsureBambooCulmMesh() => SaveOrLoad("Mesh_InkBambooCulm.asset", BuildBambooCulm);

        private static Mesh BuildBambooCulm()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color>(); var t = new List<int>();
            AddTube(v, n, uv, c, t, Vector3.zero, new Vector3(0.14f, 5.40f, 0.06f), 0.13f, 0.08f, 0.10f, 6, 4);
            AddTube(v, n, uv, c, t, new Vector3(0.32f, 0.0f, -0.18f), new Vector3(0.20f, 4.00f, -0.26f), 0.095f, 0.06f, 0.08f, 6, 3);
            return FinalizeMesh(v, n, uv, c, t);
        }

        private static Mesh SaveOrLoad(string file, System.Func<Mesh> gen)
        {
            string path = $"{MeshDir}/{file}";
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (m != null) return m;
            m = gen();
            m.name = Path.GetFileNameWithoutExtension(file);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static Mesh BuildCrossClump(float w, float h, int planes, float arch, int vSegs = 5)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color>(); var t = new List<int>();
            Vector3 upNrm = new Vector3(0f, 0.94f, 0.34f).normalized;
            for (int i = 0; i < planes; i++)
            {
                float ang = i * (180f / planes) * Mathf.Deg2Rad;
                Vector3 right = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * (w * 0.5f);
                Vector3 outDir = new Vector3(-Mathf.Sin(ang), 0f, Mathf.Cos(ang)) * arch;
                int b = v.Count;
                for (int r = 0; r <= vSegs; r++)
                {
                    float k = r / (float)vSegs;
                    float widthScale = 1f + 0.10f * k;
                    Vector3 archOff = outDir * Mathf.Pow(k, 1.55f);
                    Vector3 rowCtr = Vector3.up * (h * k) + archOff;
                    v.Add(rowCtr - right * widthScale);
                    v.Add(rowCtr + right * widthScale);
                    n.Add(upNrm); n.Add(upNrm);
                    uv.Add(new Vector2(0f, k)); uv.Add(new Vector2(1f, k));
                    float sw = k * k;
                    c.Add(new Color(sw, 0f, 0f, 1f)); c.Add(new Color(sw, 0f, 0f, 1f));
                }
                for (int r = 0; r < vSegs; r++)
                {
                    int row = b + r * 2;
                    t.AddRange(new[] { row, row + 2, row + 1, row + 1, row + 2, row + 3 });
                }
            }
            return FinalizeMesh(v, n, uv, c, t);
        }

        private static Mesh BuildStylizedTrunk()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color>(); var t = new List<int>();
            AddTube(v, n, uv, c, t, Vector3.zero, new Vector3(0.14f, 3.45f, 0.06f), 0.56f, 0.22f, 0.24f, 8, 5);
            AddTube(v, n, uv, c, t, new Vector3(0.10f, 2.35f, 0.04f), new Vector3(-1.15f, 3.55f, -0.40f), 0.22f, 0.08f, 0.14f, 6, 3);
            AddTube(v, n, uv, c, t, new Vector3(0.12f, 2.55f, 0.05f), new Vector3(1.22f, 3.72f, 0.36f), 0.20f, 0.08f, 0.12f, 6, 3);
            AddTube(v, n, uv, c, t, new Vector3(0.12f, 2.75f, 0.06f), new Vector3(-0.28f, 3.95f, 1.05f), 0.18f, 0.07f, 0.09f, 6, 3);
            return FinalizeMesh(v, n, uv, c, t);
        }

        private static void AddTube(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<Color> c, List<int> t,
            Vector3 p0, Vector3 p1, float r0, float r1, float bow, int seg, int rings)
        {
            int start = v.Count;
            Vector3 dir = (p1 - p0).normalized;
            Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
            Vector3 fwd = Vector3.Cross(side, dir).normalized;
            for (int r = 0; r <= rings; r++)
            {
                float k = r / (float)rings;
                Vector3 ctr = Vector3.Lerp(p0, p1, k) + side * (Mathf.Sin(k * Mathf.PI) * bow);
                float rad = Mathf.Lerp(r0, r1, k) * (r == 0 ? 1.25f : 1f);
                for (int s = 0; s <= seg; s++)
                {
                    float a = (s / (float)seg) * Mathf.PI * 2f;
                    Vector3 nr = (side * Mathf.Cos(a) + fwd * Mathf.Sin(a)).normalized;
                    v.Add(ctr + nr * rad); n.Add(nr); uv.Add(new Vector2(s / (float)seg * 2f, k * 2.5f)); c.Add(Color.black);
                }
            }
            int stride = seg + 1;
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < seg; s++)
                {
                    int i0 = start + r * stride + s, i1 = i0 + 1, i2 = i0 + stride, i3 = i2 + 1;
                    t.AddRange(new[] { i0, i2, i1, i1, i2, i3 });
                }
        }

        private static Mesh BuildBroadleafCanopy()
        {
            var (v, n, uv, c, t) = NewBuf();
            Vector3[] lobes = { new Vector3(0f, 4.45f, 0f), new Vector3(-1.35f, 3.75f, -0.45f), new Vector3(1.42f, 3.88f, 0.42f), new Vector3(-0.32f, 4.05f, 1.15f), new Vector3(0.25f, 5.15f, -0.25f) };
            float[] radii = { 2.05f, 1.55f, 1.58f, 1.48f, 1.62f };
            for (int l = 0; l < lobes.Length; l++)
            {
                for (int k = 0; k < 7; k++)
                {
                    float a = (k / 7f) * 360f + l * 41f;
                    float el = (k % 3 - 0.55f) * 0.38f;
                    Vector3 off = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * 0.62f, el, Mathf.Sin(a * Mathf.Deg2Rad) * 0.62f) * radii[l];
                    Vector3 pos = lobes[l] + off;
                    AddCard(v, n, uv, c, t, pos, Quaternion.Euler(20f + (k % 3) * 16f, a + 25f, (k % 2 == 0 ? 12f : -12f)), radii[l] * 1.85f, radii[l] * 1.48f, lobes[l], 0.45f + (k % 3) * 0.25f);
                }
            }
            return FinalizeMesh(v, n, uv, c, t);
        }

        private static Mesh BuildPineCanopy()
        {
            var (v, n, uv, c, t) = NewBuf();
            Vector3[] pads = { new Vector3(0f, 4.2f, 0f), new Vector3(-1.35f, 3.45f, 0.25f), new Vector3(1.45f, 3.65f, -0.3f), new Vector3(-0.35f, 2.95f, -1.0f), new Vector3(0.45f, 3.15f, 0.95f) };
            float[] sc = { 2.85f, 2.45f, 2.55f, 2.15f, 2.15f };
            for (int i = 0; i < pads.Length; i++)
                for (int k = 0; k < 4; k++)
                    AddCard(v, n, uv, c, t, pads[i] + Vector3.up * (k * 0.16f), Quaternion.Euler(14f + k * 7f, k * 45f + i * 28f, 0f), sc[i] * 1.65f, sc[i] * 0.98f, pads[i] + Vector3.down * 0.6f, 0.30f + k * 0.18f);
            return FinalizeMesh(v, n, uv, c, t);
        }

        private static Mesh BuildWillowCanopy()
        {
            var (v, n, uv, c, t) = NewBuf();
            Vector3 ctr = new Vector3(0f, 5.10f, 0f);
            for (int i = 0; i < 18; i++)
            {
                float a = i * (360f / 18f);
                float ring = (i % 2 == 0) ? 1.65f : 0.95f;
                float h = (i % 2 == 0) ? 4.35f : 3.75f;
                Vector3 pos = ctr + new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * ring, (i % 2 == 0 ? 0.05f : 0.55f), Mathf.Sin(a * Mathf.Deg2Rad) * ring);
                AddCard(v, n, uv, c, t, pos, Quaternion.Euler(8f, -a + 90f, 0f), 2.15f, h, ctr + Vector3.down * 0.6f, 0.85f, true);
            }
            // Lush dome cap sealing all upper branch tips completely.
            for (int k = 0; k < 6; k++)
            {
                float a = k * 60f;
                AddCard(v, n, uv, c, t, ctr + Vector3.up * 0.35f, Quaternion.Euler(42f, a, 0f), 3.6f, 2.8f, ctr + Vector3.down * 0.8f, 0.38f, false);
            }
            return FinalizeMesh(v, n, uv, c, t);
        }

        private static Mesh BuildBambooCrown()
        {
            var (v, n, uv, c, t) = NewBuf();
            Vector3 ctr = new Vector3(0f, 4.1f, 0f);
            for (int i = 0; i < 10; i++)
            {
                float a = i * 36f;
                float fy = 2.95f + (i / 9f) * 2.1f;
                float rad = 0.55f + (i % 2) * 0.32f;
                Vector3 p = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * rad, fy, Mathf.Sin(a * Mathf.Deg2Rad) * rad);
                AddCard(v, n, uv, c, t, p, Quaternion.Euler(20f + (i % 3) * 14f, -a, 14f), 1.65f, 1.45f, ctr, 0.72f);
            }
            return FinalizeMesh(v, n, uv, c, t);
        }

        private static void AddCard(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<Color> c, List<int> t,
            Vector3 ctr, Quaternion rot, float w, float h, Vector3 sphereCtr, float sway, bool hangTop = false)
        {
            float y0 = hangTop ? -h : -h * 0.5f, y1 = hangTop ? 0f : h * 0.5f;
            Vector3[] pts = { new Vector3(-w * 0.5f, y0, 0f), new Vector3(w * 0.5f, y0, 0f), new Vector3(-w * 0.5f, y1, 0f), new Vector3(w * 0.5f, y1, 0f) };
            Vector2[] uvs = { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            int b = v.Count;
            for (int i = 0; i < 4; i++)
            {
                Vector3 wp = ctr + rot * pts[i];
                Vector3 spN = ((wp - sphereCtr).normalized + Vector3.up * 0.55f).normalized;
                v.Add(wp); n.Add(spN); uv.Add(uvs[i]);
                float sw = hangTop ? (i < 2 ? sway : sway * 0.15f) : sway;
                c.Add(new Color(sw, 0f, 0f, 1f));
            }
            t.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 });
        }

        private static (List<Vector3>, List<Vector3>, List<Vector2>, List<Color>, List<int>) NewBuf() =>
            (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<Color>(), new List<int>());

        private static Mesh FinalizeMesh(List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<Color> c, List<int> t)
        {
            var m = new Mesh(); m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateBounds(); return m;
        }
    }
}
