using System.IO;
using UnityEditor;
using UnityEngine;

namespace Xianxia.Editor
{
    internal static class M2PixelInteriorTex
    {
        public static Texture2D SavePixelTex(string assetPath, Texture2D tex, bool isSprite)
        {
            string fullPath = Path.Combine(Directory.GetCurrentDirectory(), assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter imp)
            {
                if (isSprite)
                {
                    imp.filterMode = FilterMode.Point;
                    imp.mipmapEnabled = false;
                    imp.textureCompression = TextureImporterCompression.Uncompressed;
                    imp.alphaIsTransparency = true;
                    imp.wrapMode = TextureWrapMode.Clamp;
                }
                else
                {
                    imp.filterMode = FilterMode.Bilinear;
                    imp.mipmapEnabled = true;
                    imp.mipMapBias = -0.5f;
                    imp.mipmapFilter = TextureImporterMipFilter.BoxFilter;
                    imp.textureCompression = TextureImporterCompression.CompressedHQ;
                    imp.alphaIsTransparency = false;
                    imp.wrapMode = TextureWrapMode.Repeat;
                }
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        public static Texture2D CreateWoodFloor()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            Color seam = new Color(0.18f, 0.11f, 0.07f);
            Color peg = new Color(0.24f, 0.15f, 0.10f);
            Color[] bases =
            {
                new Color(0.58f, 0.39f, 0.24f), new Color(0.52f, 0.35f, 0.21f),
                new Color(0.61f, 0.42f, 0.26f), new Color(0.54f, 0.36f, 0.22f)
            };
            int[] joints = { 12, 42, 26, 54 };
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                int row = y / 16, ly = y % 16;
                int jx = joints[row];
                bool isSeam = ly == 0 || x == jx;
                bool isPeg = (x == (jx + 2) % s || x == (jx + s - 2) % s) && (ly == 4 || ly == 11);
                Color c = bases[row];
                if (isSeam) c = seam;
                else if (isPeg) c = peg;
                else
                {
                    if (ly == 15) c = Color.Lerp(c, new Color(0.76f, 0.56f, 0.36f), 0.32f);
                    else if (ly == 1) c *= 0.88f;
                    else if (ly == 6 || ly == 11) c *= 0.94f;
                }
                tex.SetPixel(x, y, c);
            }
            tex.Apply(); return tex;
        }

        public static Texture2D CreateWainscotPlaster()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float g = y / (float)(s - 1);
                Color c = Color.Lerp(new Color(0.89f, 0.86f, 0.80f), new Color(0.95f, 0.92f, 0.87f), g);
                // Very subtle vertical rice-paper/lime-plaster panel joints (barely perceptible, zero noise).
                if (x == 0 || x == 32) c *= 0.95f;
                tex.SetPixel(x, y, c);
            }
            tex.Apply(); return tex;
        }

        public static Texture2D CreateWallCap()
        {
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            Color ink = new Color(0.086f, 0.094f, 0.114f), bronze = new Color(0.545f, 0.451f, 0.306f), slate = new Color(0.149f, 0.161f, 0.188f);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                int b = Mathf.Min(Mathf.Min(x, y), Mathf.Min(s - 1 - x, s - 1 - y));
                tex.SetPixel(x, y, b < 2 ? ink : (b < 4 ? bronze : slate));
            }
            tex.Apply(); return tex;
        }
    }
}