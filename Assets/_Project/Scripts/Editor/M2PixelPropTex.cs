using UnityEngine;

namespace Xianxia.Editor
{
    internal static class M2PixelPropTex
    {
        public static Texture2D CreateHerbCabinet()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            Color frame = new Color(0.24f, 0.14f, 0.09f), groove = new Color(0.12f, 0.07f, 0.05f);
            Color drawer = new Color(0.45f, 0.28f, 0.17f), bevel = new Color(0.56f, 0.37f, 0.23f);
            Color label = new Color(0.90f, 0.86f, 0.76f), brass = new Color(0.88f, 0.70f, 0.30f);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                if (x < 2 || y < 2 || x >= s - 2 || y >= s - 2) { tex.SetPixel(x, y, frame); continue; }
                int lx = (x - 2) % 15, ly = (y - 2) % 15;
                Color c = (lx == 0 || ly == 0) ? groove : (ly == 13 ? bevel : drawer);
                if (lx >= 10 && lx <= 11 && ly >= 6 && ly <= 9) c = label;
                if (lx >= 6 && lx <= 7 && ly >= 6 && ly <= 7) c = brass;
                tex.SetPixel(x, y, c);
            }
            tex.Apply(); return tex;
        }

        public static Texture2D CreateCrate()
        {
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            Color ink = new Color(0.10f, 0.07f, 0.05f), trim = new Color(0.42f, 0.28f, 0.17f);
            Color slat = new Color(0.64f, 0.47f, 0.30f), hi = new Color(0.74f, 0.56f, 0.37f), stud = new Color(0.28f, 0.30f, 0.33f);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                int b = Mathf.Min(Mathf.Min(x, y), Mathf.Min(s - 1 - x, s - 1 - y));
                if (b == 0) { tex.SetPixel(x, y, ink); continue; }
                if ((x == 2 || x == s - 3) && (y == 2 || y == s - 3)) { tex.SetPixel(x, y, stud); continue; }
                if (b < 4) { tex.SetPixel(x, y, trim); continue; }
                bool diag = Mathf.Abs(x - y) <= 1;
                if (diag) { tex.SetPixel(x, y, trim); continue; }
                int ly = (y - 4) % 8;
                tex.SetPixel(x, y, ly == 0 ? ink : (ly == 7 ? hi : slat));
            }
            tex.Apply(); return tex;
        }

        public static Texture2D CreateStudyDesk()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            Color wood = new Color(0.30f, 0.19f, 0.12f), border = new Color(0.66f, 0.52f, 0.30f);
            Color paper = new Color(0.92f, 0.88f, 0.78f), rod = new Color(0.48f, 0.32f, 0.18f), ink = new Color(0.16f, 0.16f, 0.20f);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                int b = Mathf.Min(Mathf.Min(x, y), Mathf.Min(s - 1 - x, s - 1 - y));
                Color c = (b == 3 || b == 4) ? border : wood;
                if (x >= 18 && x < 46 && y >= 22 && y < 42)
                {
                    if (x < 20 || x >= 44) c = rod;
                    else
                    {
                        c = paper;
                        bool line = (x >= 23 && x <= 40) && (y == 36 || y == 32 || y == 28 || (y == 25 && x <= 34));
                        if (line && ((x + y) % 5 != 0)) c = ink;
                    }
                }
                tex.SetPixel(x, y, c);
            }
            tex.Apply(); return tex;
        }

        public static Texture2D CreateMeditationMat()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            Color jade = new Color(0.28f, 0.44f, 0.38f), rim = new Color(0.20f, 0.31f, 0.27f);
            Color rushA = new Color(0.76f, 0.64f, 0.42f), rushB = new Color(0.66f, 0.54f, 0.34f);
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32f, 32f));
                Color c = d > 27f ? rim : (d > 23f ? jade : (((int)(d / 3f) % 2 == 0) ? rushA : rushB));
                tex.SetPixel(x, y, c);
            }
            tex.Apply(); return tex;
        }
    }
}