using System.IO;
using UnityEditor;
using UnityEngine;

namespace Xianxia.Editor
{
    internal static class M0PixelTextures
    {
        public static Texture2D SaveAndImport(string assetPath, Texture2D tex, bool isSprite, bool hasAlpha)
        {
            string fullPath = Path.Combine(Directory.GetCurrentDirectory(), assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                if (isSprite)
                {
                    importer.filterMode = FilterMode.Point;
                    importer.mipmapEnabled = false;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.alphaIsTransparency = true;
                }
                else
                {
                    // 3D textures use Bilinear + Mipmaps so Sharp Bilinear shader stays crisp without shimmering.
                    importer.filterMode = FilterMode.Bilinear;
                    importer.mipmapEnabled = true;
                    importer.mipMapBias = -0.5f;
                    importer.mipmapFilter = TextureImporterMipFilter.BoxFilter;
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    importer.alphaIsTransparency = hasAlpha;
                }
                importer.wrapMode = hasAlpha ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        public static Texture2D CreateStoneTile(int size = 64)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int row = y / 16;
                int offsetX = (x + (row % 2) * 16) % 32;
                int localY = y % 16;
                bool mortar = offsetX == 0 || localY == 0;
                float grain = (((x * 13 + y * 37) ^ (x * 7)) & 15) / 15f;
                Color c = mortar
                    ? new Color(0.24f, 0.27f, 0.28f)
                    : Color.Lerp(new Color(0.42f, 0.47f, 0.46f), new Color(0.50f, 0.54f, 0.52f), grain);
                if (localY == 15 && !mortar) c *= 1.09f;
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            return tex;
        }

        public static Texture2D CreateWoodFloor(int size = 64)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int plank = y / 8;
                bool seam = (y % 8 == 0) || ((x + plank * 23) % 64 == 0);
                float streak = Mathf.Sin((x * 0.22f) + plank * 1.9f) * 0.04f;
                float tone = ((plank * 17) % 5) * 0.025f;
                Color c = seam
                    ? new Color(0.16f, 0.10f, 0.07f)
                    : new Color(0.36f + tone + streak, 0.23f + tone * 0.7f, 0.14f + tone * 0.4f);
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            return tex;
        }

        public static Texture2D CreatePlasterWall(int size = 64)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool beam = x < 4 || x >= size - 4 || y < 5 || y >= size - 4;
                float n = (((x * 19 + y * 29) & 7) - 3) * 0.008f;
                Color c = beam
                    ? new Color(0.24f, 0.16f, 0.12f)
                    : new Color(0.84f + n, 0.81f + n, 0.74f + n);
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            return tex;
        }

        public static Texture2D CreateWallCap(int size = 32)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool edge = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                Color c = edge ? new Color(0.11f, 0.11f, 0.13f) : new Color(0.20f, 0.21f, 0.23f);
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            return tex;
        }

        public static Texture2D CreateRoofTile(int size = 64)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int col = x % 8;
                int row = y % 12;
                float shade = Mathf.Sin((col / 8f) * Mathf.PI) * 0.11f;
                Color c = (row == 0 || col == 0)
                    ? new Color(0.12f, 0.16f, 0.20f)
                    : new Color(0.22f + shade, 0.28f + shade, 0.34f + shade);
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            return tex;
        }

        public static Texture2D CreateBambooLeaf(int size = 64)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color clear = new Color(0f, 0f, 0f, 0f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++) tex.SetPixel(x, y, clear);

            DrawLeafBlob(tex, 32, 42, 22, 10, 0.25f, new Color(0.22f, 0.44f, 0.24f));
            DrawLeafBlob(tex, 20, 30, 18, 8, -0.35f, new Color(0.28f, 0.52f, 0.26f));
            DrawLeafBlob(tex, 44, 30, 18, 8, 0.45f, new Color(0.19f, 0.39f, 0.22f));
            DrawLeafBlob(tex, 32, 22, 16, 7, 0.05f, new Color(0.32f, 0.56f, 0.28f));
            tex.Apply();
            return tex;
        }

        private static void DrawLeafBlob(Texture2D tex, float cx, float cy, float rx, float ry, float ang, Color col)
        {
            float ca = Mathf.Cos(ang); float sa = Mathf.Sin(ang);
            for (int y = 0; y < tex.height; y++)
            for (int x = 0; x < tex.width; x++)
            {
                float dx = x - cx; float dy = y - cy;
                float u = (dx * ca - dy * sa) / rx;
                float v = (dx * sa + dy * ca) / ry;
                float d = u * u + v * v;
                if (d <= 1.0f)
                {
                    Color final = d > 0.78f ? col * 0.65f : col * (1.0f + (y - cy) * 0.015f);
                    final.a = 1f;
                    tex.SetPixel(x, y, final);
                }
            }
        }
    }
}
