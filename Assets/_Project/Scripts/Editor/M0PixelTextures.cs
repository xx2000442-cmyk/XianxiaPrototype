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
                bool highlightRow = (y % 8 == 1 || y % 8 == 2) && !seam;
                float streak = Mathf.Sin((x * 0.28f) + plank * 2.3f) * 0.06f;
                float grain = (((x * 11 + y * 5) ^ (plank * 13)) & 7) * 0.012f;
                float tone = ((plank * 17) % 5) * 0.03f;
                Color c = seam
                    ? new Color(0.11f, 0.065f, 0.045f)
                    : new Color(0.38f + tone + streak + grain, 0.24f + tone * 0.7f + grain * 0.6f, 0.13f + tone * 0.4f);
                if (highlightRow) c *= 1.12f;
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
            Color ink = new Color(0.05f, 0.047f, 0.063f);
            Color goldBevel = new Color(0.65f, 0.52f, 0.32f);
            Color inner = new Color(0.18f, 0.16f, 0.15f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int border = Mathf.Min(Mathf.Min(x, y), Mathf.Min(size - 1 - x, size - 1 - y));
                Color c = border < 2 ? ink : (border < 5 ? goldBevel : inner);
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

        public static Texture2D CreateCrateTexture(int size = 32)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color ink = new Color(0.08f, 0.06f, 0.05f);
            Color wood = new Color(0.56f, 0.40f, 0.24f);
            Color plankDark = new Color(0.36f, 0.24f, 0.14f);
            Color rivet = new Color(0.72f, 0.74f, 0.76f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool outer = x < 2 || y < 2 || x >= size - 2 || y >= size - 2;
                bool frame = x < 5 || y < 5 || x >= size - 5 || y >= size - 5;
                bool diag = Mathf.Abs(x - y) < 2;
                bool isRivet = (x == 3 || x == size - 4) && (y == 3 || y == size - 4);
                Color c = outer ? ink : (isRivet ? rivet : (frame || diag ? plankDark : wood));
                if (!outer && !frame && !diag && (y % 6 == 0)) c *= 0.80f;
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            return tex;
        }

        public static Texture2D CreateHerbCabinetTexture(int size = 64)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color ink = new Color(0.07f, 0.05f, 0.04f);
            Color frame = new Color(0.28f, 0.17f, 0.11f);
            Color drawer = new Color(0.44f, 0.27f, 0.16f);
            Color brass = new Color(0.86f, 0.68f, 0.28f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool outer = x < 2 || y < 2 || x >= size - 2 || y >= size - 2;
                int lx = x % 16; int ly = y % 16;
                bool grid = lx < 2 || ly < 2 || lx >= 14 || ly >= 14;
                bool pull = (lx == 7 || lx == 8) && (ly == 7 || ly == 8);
                Color c = outer ? ink : (pull ? brass : (grid ? frame : drawer));
                if (!outer && !grid && ly >= 11) c *= 1.12f;
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            return tex;
        }

        public static Texture2D CreateBronzeFurnaceTexture(int size = 32)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color patina = new Color(0.28f, 0.34f, 0.30f);
            Color bronze = new Color(0.52f, 0.38f, 0.22f);
            Color rune = new Color(0.95f, 0.56f, 0.20f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool rim = y < 3 || y >= size - 3;
                bool band = y >= 14 && y <= 17 && (x % 4 != 0);
                float n = (((x * 13 + y * 29) & 7) / 7f) * 0.22f;
                Color c = rim ? new Color(0.16f, 0.12f, 0.09f) : (band ? rune : Color.Lerp(bronze, patina, n));
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            return tex;
        }
    }
}
