using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Xianxia.Editor
{
    internal static class M3InkGrassPlacer
    {
        public static Runtime.InkGrassSeaData BuildDataAsset(string path, Terrain terrain)
        {
            var data = AssetDatabase.LoadAssetAtPath<Runtime.InkGrassSeaData>(path);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<Runtime.InkGrassSeaData>();
                AssetDatabase.CreateAsset(data, path);
            }

            var grass = new List<Matrix4x4>(4200);
            var flower = new List<Matrix4x4>(600);
            var reed = new List<Matrix4x4>(420);
            var shrub = new List<Matrix4x4>(300);
            var rng = new System.Random(20261225);

            float Rf(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            bool Excluded(float x, float z)
            {
                if (Mathf.Abs(x) < 15.6f && Mathf.Abs(z) < 12.6f) return true; // Courtyard & Pavilion
                if (DistToSeg(x, z, 0f, -12.5f, -6f, -28f) < 3.4f) return true;
                if (DistToSeg(x, z, -6f, -28f, -16f, -44f) < 3.4f) return true;
                if (Mathf.Abs(x + 16f) < 4.2f && Mathf.Abs(z + 44f) < 3.8f) return true; // SW deck
                if (DistToSeg(x, z, 15.5f, -1.5f, 36f, 8f) < 3.6f) return true; // East trestle
                if (Mathf.Abs(x - 36f) < 4.6f && Mathf.Abs(z - 8f) < 4.6f) return true; // East lookout
                return false;
            }

            void TryAdd(List<Matrix4x4> list, float x, float z, float sMin, float sMax, float yScale = 1f)
            {
                if (Excluded(x, z)) return;
                float y = M0TerrainBuilder.SampleWorldHeight(terrain, x, z) - 0.04f;
                float s = Rf(sMin, sMax);
                list.Add(Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(0f, Rf(0f, 360f), 0f), new Vector3(s, s * yScale * Rf(0.85f, 1.18f), s)));
            }

            // Lush sea of swaying meadow grass (denser near camera/yard, softer wash further out).
            for (int i = 0; i < 9800 && grass.Count < 6400; i++)
            {
                float ang = Rf(0f, Mathf.PI * 2f);
                float rad = Mathf.Lerp(13.5f, 64f, Mathf.Pow((float)rng.NextDouble(), 0.72f));
                TryAdd(grass, Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad, 1.15f, 1.98f, 0.94f);
            }
            for (int i = 0; i < 1400 && flower.Count < 680; i++)
            {
                float ang = Rf(0f, Mathf.PI * 2f);
                float rad = Mathf.Lerp(14.5f, 52f, Mathf.Pow((float)rng.NextDouble(), 0.75f));
                TryAdd(flower, Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad, 1.00f, 1.55f, 1.0f);
            }
            // Tall reeds clustered gracefully near the West pond edge and willow groves.
            for (int i = 0; i < 420 && reed.Count < 210; i++)
            {
                float x, z;
                if (i < 240) { x = Rf(-21.5f, -15.6f); z = Rf(-9f, 12f); }
                else { float a = Rf(0f, Mathf.PI * 2f), r = Rf(18f, 40f); x = Mathf.Cos(a) * r; z = Mathf.Sin(a) * r; }
                TryAdd(reed, x, z, 0.85f, 1.38f, 1.02f);
            }
            // Low ink-wash fern/sage shrubs tucked around courtyard perimeter & tree roots.
            Vector2[] anchors = { new(-22, -15), new(21, -18), new(-24, 14), new(22, 18), new(-18, 4), new(-19, -5), new(-11, -20), new(-8, 24), new(10, -29) };
            for (int k = 0; k < anchors.Length; k++)
                for (int j = 0; j < 8; j++)
                    TryAdd(shrub, anchors[k].x + Rf(-3.2f, 3.2f), anchors[k].y + Rf(-3.2f, 3.2f), 1.05f, 1.75f, 0.90f);
            for (int i = 0; i < 450 && shrub.Count < 240; i++)
            {
                float a = Rf(0f, Mathf.PI * 2f), r = Rf(15.8f, 38f);
                TryAdd(shrub, Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0.95f, 1.55f, 0.82f);
            }

            data.grassMatrices = grass.ToArray(); data.flowerMatrices = flower.ToArray();
            data.reedMatrices = reed.ToArray(); data.shrubMatrices = shrub.ToArray();
            data.worldBounds = new Bounds(Vector3.zero, new Vector3(170f, 30f, 170f));
            EditorUtility.SetDirty(data); AssetDatabase.SaveAssets();
            return data;
        }

        private static float DistToSeg(float px, float pz, float ax, float az, float bx, float bz)
        {
            float abx = bx - ax, abz = bz - az;
            float t = Mathf.Clamp01(((px - ax) * abx + (pz - az) * abz) / Mathf.Max(abx * abx + abz * abz, 1e-4f));
            float dx = px - (ax + abx * t), dz = pz - (az + abz * t);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
