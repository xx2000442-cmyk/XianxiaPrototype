using System.IO;
using UnityEditor;
using UnityEngine;

namespace Xianxia.Editor
{
    internal static class M2PixelCultivatorSheet
    {
        private const string QuadPath = "Assets/_Project/Art/Meshes/Mesh_BottomPivotQuad.asset";

        public static Mesh EnsureBottomPivotQuad()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(QuadPath));
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(QuadPath);
            if (m != null) return m;
            m = new Mesh
            {
                name = "Mesh_BottomPivotQuad",
                vertices = new[] { new Vector3(-0.59f, 0f, 0f), new Vector3(0.59f, 0f, 0f), new Vector3(-0.59f, 1.78f, 0f), new Vector3(0.59f, 1.78f, 0f) },
                uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) },
                triangles = new[] { 0, 2, 1, 1, 2, 3 }
            };
            m.RecalculateNormals(); m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, QuadPath); AssetDatabase.SaveAssets();
            return m;
        }

        public static Texture2D CreateSpriteSheet()
        {
            var t = new Texture2D(128, 144, TextureFormat.RGBA32, false);
            var clear = new Color(0, 0, 0, 0);
            var fill = new Color[128 * 144];
            for (int i = 0; i < fill.Length; i++) fill[i] = clear;
            t.SetPixels(fill);

            int[] bob = { 0, 1, 1, 1 };
            int[] stride = { 0, 1, 0, -1 };
            for (int col = 0; col < 4; col++)
            {
                DrawFront(t, col * 32, 96, bob[col], stride[col]);
                DrawBack(t, col * 32, 48, bob[col], stride[col]);
                DrawSide(t, col * 32, 0, bob[col], stride[col]);
                M2PixelSpriteDrawer.ApplyCellOutline(t, col * 32, 96);
                M2PixelSpriteDrawer.ApplyCellOutline(t, col * 32, 48);
                M2PixelSpriteDrawer.ApplyCellOutline(t, col * 32, 0);
            }
            t.Apply(); return t;
        }

        private static void DrawFront(Texture2D t, int ox, int oy, int by, int st)
        {
            // Sword hilt peeking behind right shoulder
            M2PixelSpriteDrawer.DiagLine(t, ox, oy, 20, 31 + by, 24, 38 + by, 2, M2PixelSpriteDrawer.Blade);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 22, 36 + by, 4, 2, M2PixelSpriteDrawer.Crown);
            // Boots
            M2PixelSpriteDrawer.Rect(t, ox, oy, 11, 2 + (st > 0 ? 1 : 0), 4, 4, M2PixelSpriteDrawer.Boot);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 17, 2 + (st < 0 ? 1 : 0), 4, 4, M2PixelSpriteDrawer.Boot);
            // Robe skirt + wide sleeves + cross collar + sash + jade pendant
            M2PixelSpriteDrawer.Rect(t, ox, oy, 9, 6 + by, 14, 15, M2PixelSpriteDrawer.Robe);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 9, 6 + by, 3, 15, M2PixelSpriteDrawer.RobeShd);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 20, 6 + by, 3, 15, M2PixelSpriteDrawer.RobeShd);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 6, 20 + by, 20, 10, M2PixelSpriteDrawer.Robe);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 6, 20 + by, 4, 9, M2PixelSpriteDrawer.Collar);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 22, 20 + by, 4, 9, M2PixelSpriteDrawer.Collar);
            M2PixelSpriteDrawer.DiagLine(t, ox, oy, 11, 29 + by, 17, 22 + by, 2, M2PixelSpriteDrawer.Collar);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 9, 19 + by, 14, 3, M2PixelSpriteDrawer.Sash);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 15, 14 + by, 2, 5, M2PixelSpriteDrawer.Jade);
            // Head, eyes, hair, bronze crown
            M2PixelSpriteDrawer.Rect(t, ox, oy, 11, 30 + by, 10, 9, M2PixelSpriteDrawer.Skin);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 11, 37 + by, 10, 3, M2PixelSpriteDrawer.Hair);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 13, 34 + by, 2, 2, M2PixelSpriteDrawer.Outline);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 18, 34 + by, 2, 2, M2PixelSpriteDrawer.Outline);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 13, 40 + by, 6, 2, M2PixelSpriteDrawer.Crown);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 14, 42 + by, 4, 3, M2PixelSpriteDrawer.Hair);
        }

        private static void DrawBack(Texture2D t, int ox, int oy, int by, int st)
        {
            M2PixelSpriteDrawer.Rect(t, ox, oy, 11, 2 + (st > 0 ? 1 : 0), 4, 4, M2PixelSpriteDrawer.Boot);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 17, 2 + (st < 0 ? 1 : 0), 4, 4, M2PixelSpriteDrawer.Boot);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 9, 6 + by, 14, 15, M2PixelSpriteDrawer.Robe);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 6, 20 + by, 20, 10, M2PixelSpriteDrawer.Collar);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 9, 19 + by, 14, 3, M2PixelSpriteDrawer.Sash);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 11, 30 + by, 10, 10, M2PixelSpriteDrawer.Hair);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 13, 40 + by, 6, 2, M2PixelSpriteDrawer.Crown);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 14, 42 + by, 4, 3, M2PixelSpriteDrawer.Hair);
            // Full diagonal back flying sword
            M2PixelSpriteDrawer.DiagLine(t, ox, oy, 10, 14 + by, 23, 38 + by, 2, M2PixelSpriteDrawer.Blade);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 19, 31 + by, 6, 2, M2PixelSpriteDrawer.Crown);
            M2PixelSpriteDrawer.DiagLine(t, ox, oy, 22, 34 + by, 24, 38 + by, 2, M2PixelSpriteDrawer.Boot);
        }

        private static void DrawSide(Texture2D t, int ox, int oy, int by, int st)
        {
            M2PixelSpriteDrawer.DiagLine(t, ox, oy, 9, 25 + by, 13, 37 + by, 2, M2PixelSpriteDrawer.Blade);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 10, 34 + by, 5, 2, M2PixelSpriteDrawer.Crown);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 12 + st * 2, 2, 4, 4, M2PixelSpriteDrawer.Boot);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 16 - st * 2, 2, 4, 4, M2PixelSpriteDrawer.Boot);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 11, 6 + by, 10, 15, M2PixelSpriteDrawer.Robe);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 10, 20 + by, 12, 10, M2PixelSpriteDrawer.Robe);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 10, 20 + by, 4, 9, M2PixelSpriteDrawer.Collar);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 11, 19 + by, 10, 3, M2PixelSpriteDrawer.Sash);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 12, 30 + by, 9, 9, M2PixelSpriteDrawer.Skin);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 11, 30 + by, 4, 9, M2PixelSpriteDrawer.Hair);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 11, 37 + by, 10, 3, M2PixelSpriteDrawer.Hair);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 18, 34 + by, 2, 2, M2PixelSpriteDrawer.Outline);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 13, 40 + by, 6, 2, M2PixelSpriteDrawer.Crown);
            M2PixelSpriteDrawer.Rect(t, ox, oy, 14, 42 + by, 4, 3, M2PixelSpriteDrawer.Hair);
        }
    }
}