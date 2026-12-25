using System.Collections.Generic;
using UnityEngine;

namespace Xianxia.Editor
{
    internal static class M0VistaMeshGen
    {
        public static Mesh CreateCloudSheetMesh(int segs = 44)
        {
            int n = segs + 1;
            var verts = new Vector3[n * n];
            var uvs = new Vector2[n * n];
            var tris = new int[segs * segs * 6];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)segs, v = y / (float)segs;
                    verts[y * n + x] = new Vector3(u - 0.5f, v - 0.5f, 0f);
                    uvs[y * n + x] = new Vector2(u, v);
                }
            int ti = 0;
            for (int y = 0; y < segs; y++)
                for (int x = 0; x < segs; x++)
                {
                    int i0 = y * n + x, i1 = i0 + 1, i2 = i0 + n, i3 = i2 + 1;
                    tris[ti++] = i0; tris[ti++] = i2; tris[ti++] = i1;
                    tris[ti++] = i1; tris[ti++] = i2; tris[ti++] = i3;
                }
            var m = new Mesh { name = "Mesh_CloudSeaSheet", vertices = verts, uv = uvs, triangles = tris };
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        public static Mesh CreateMountainRingMesh(
            string meshName, int seed, int peakCount,
            float rMin, float rMax, float hMin, float hMax, float baseY)
        {
            var rng = new System.Random(seed);
            var verts = new List<Vector3>(peakCount * 192);
            var tris = new List<int>(peakCount * 192);
            for (int p = 0; p < peakCount; p++)
            {
                float t = (p + (float)rng.NextDouble() * 0.55f) / peakCount;
                float ang = t * Mathf.PI * 2f;
                // Keep a majestic open Cloud-Sea vista corridor toward South/SW (-135°..-65°).
                float deg = ang * Mathf.Rad2Deg;
                if (deg > 225f && deg < 292f) continue;

                float dist = Mathf.Lerp(rMin, rMax, (float)rng.NextDouble());
                float h = Mathf.Lerp(hMin, hMax, (float)rng.NextDouble());
                float rad = h * Mathf.Lerp(0.46f, 0.72f, (float)rng.NextDouble());
                Vector3 center = new Vector3(Mathf.Cos(ang) * dist, baseY, Mathf.Sin(ang) * dist);
                AppendPeak(verts, tris, center, rad, h, rng);
                // Secondary shoulder buttress for layered karst spire silhouette.
                float sAng = ang + ((float)rng.NextDouble() - 0.5f) * 0.24f;
                Vector3 sPos = new Vector3(Mathf.Cos(sAng) * (dist + rad * 0.2f), baseY, Mathf.Sin(sAng) * (dist + rad * 0.2f));
                AppendPeak(verts, tris, sPos, rad * 0.74f, h * 0.64f, rng);
            }
            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AppendPeak(List<Vector3> verts, List<int> tris, Vector3 c, float baseR, float height, System.Random rng)
        {
            const int sides = 8, tiers = 4;
            var ringR = new float[tiers + 1, sides];
            var tierY = new float[tiers + 1];
            float ridgeYaw = (float)rng.NextDouble() * Mathf.PI * 2f;
            float tipX = ((float)rng.NextDouble() - 0.5f) * baseR * 0.16f;
            float tipZ = ((float)rng.NextDouble() - 0.5f) * baseR * 0.16f;
            for (int ty = 0; ty <= tiers; ty++)
            {
                float u = ty / (float)tiers;
                tierY[ty] = c.y + height * Mathf.Pow(u, 0.92f);
                float profile = Mathf.Pow(1f - u, 0.78f);
                for (int s = 0; s < sides; s++)
                {
                    float a = (s / (float)sides) * Mathf.PI * 2f + ridgeYaw;
                    float pinch = 0.78f + 0.34f * Mathf.Abs(Mathf.Cos(a * 2f));
                    float jitter = 0.84f + (float)rng.NextDouble() * 0.30f;
                    ringR[ty, s] = ty == tiers ? 0f : baseR * profile * pinch * jitter;
                }
            }
            for (int ty = 0; ty < tiers; ty++)
            {
                Vector3 o0 = Vector3.Lerp(Vector3.zero, new Vector3(tipX, 0f, tipZ), ty / (float)tiers);
                Vector3 o1 = Vector3.Lerp(Vector3.zero, new Vector3(tipX, 0f, tipZ), (ty + 1) / (float)tiers);
                for (int s = 0; s < sides; s++)
                {
                    int sn = (s + 1) % sides;
                    float a0 = (s / (float)sides) * Mathf.PI * 2f + ridgeYaw;
                    float a1 = (sn / (float)sides) * Mathf.PI * 2f + ridgeYaw;
                    Vector3 b0 = new Vector3(c.x + o0.x + Mathf.Cos(a0) * ringR[ty, s], tierY[ty], c.z + o0.z + Mathf.Sin(a0) * ringR[ty, s]);
                    Vector3 b1 = new Vector3(c.x + o0.x + Mathf.Cos(a1) * ringR[ty, sn], tierY[ty], c.z + o0.z + Mathf.Sin(a1) * ringR[ty, sn]);
                    Vector3 t0 = new Vector3(c.x + o1.x + Mathf.Cos(a0) * ringR[ty + 1, s], tierY[ty + 1], c.z + o1.z + Mathf.Sin(a0) * ringR[ty + 1, s]);
                    Vector3 t1 = new Vector3(c.x + o1.x + Mathf.Cos(a1) * ringR[ty + 1, sn], tierY[ty + 1], c.z + o1.z + Mathf.Sin(a1) * ringR[ty + 1, sn]);
                    if (ty < tiers - 1)
                    {
                        AddTri(verts, tris, b0, t0, t1);
                        AddTri(verts, tris, b0, t1, b1);
                    }
                    else
                    {
                        AddTri(verts, tris, b0, t0, b1);
                    }
                }
            }
        }

        private static void AddTri(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c)
        {
            int idx = verts.Count;
            verts.Add(a); verts.Add(b); verts.Add(c);
            tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
        }
    }
}