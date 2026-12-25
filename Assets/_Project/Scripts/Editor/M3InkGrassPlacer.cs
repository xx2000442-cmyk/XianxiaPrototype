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

            // Base grass carpet is now rendered by GPU-driven VelvetGrassFieldRenderer (~100k+ 3D blades).
            // Keep sparse wildflowers, root shrubs, and focus white reeds in the West Pond & Willow Marsh.
            for (int i = 0; i < 650 && flower.Count < 260; i++)
            {
                float ang = Rf(0f, Mathf.PI * 2f);
                float rad = Mathf.Lerp(15.2f, 50f, Mathf.Pow((float)rng.NextDouble(), 0.78f));
                TryAdd(flower, Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad, 0.92f, 1.38f, 0.92f);
            }
            // Iconic West Pond & Willow Marsh white reeds, leaving open velvet meadow across South/East/North!
            for (int i = 0; i < 2400 && reed.Count < 560; i++)
            {
                float x = Rf(-31f, -15.6f), z = Rf(-11f, 13f);
                float density = Mathf.PerlinNoise((x + 50f) * 0.16f, (z + 50f) * 0.16f);
                if (density < 0.25f && (x < -21.5f || z < -7f || z > 10f)) continue;
                TryAdd(reed, x, z, 0.85f, 1.38f, 1.02f);
            }
            // Low ink-wash shrubs tucked strictly around tree roots so open velvet grass stays unbroken.
            Vector2[] anchors = { new(-22, -15), new(21, -18), new(-24, 14), new(22, 18), new(-18, 4), new(-19, -5), new(-11, -20), new(-8, 24), new(10, -29) };
            for (int k = 0; k < anchors.Length; k++)
                for (int j = 0; j < 4; j++)
                    TryAdd(shrub, anchors[k].x + Rf(-1.8f, 1.8f), anchors[k].y + Rf(-1.8f, 1.8f), 0.90f, 1.38f, 0.80f);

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
