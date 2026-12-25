using UnityEngine;

namespace Xianxia.Editor
{
    internal static class M2PixelSpriteDrawer
    {
        public static readonly Color Outline = new Color(0.078f, 0.086f, 0.118f, 1f);
        public static readonly Color Hair = new Color(0.16f, 0.17f, 0.22f, 1f);
        public static readonly Color Crown = new Color(0.84f, 0.67f, 0.32f, 1f);
        public static readonly Color Skin = new Color(0.95f, 0.83f, 0.71f, 1f);
        public static readonly Color Robe = new Color(0.86f, 0.91f, 0.89f, 1f);
        public static readonly Color RobeShd = new Color(0.68f, 0.76f, 0.76f, 1f);
        public static readonly Color Collar = new Color(0.28f, 0.38f, 0.48f, 1f);
        public static readonly Color Sash = new Color(0.76f, 0.58f, 0.24f, 1f);
        public static readonly Color Jade = new Color(0.32f, 0.72f, 0.56f, 1f);
        public static readonly Color Blade = new Color(0.80f, 0.88f, 0.94f, 1f);
        public static readonly Color Boot = new Color(0.20f, 0.21f, 0.25f, 1f);

        public static void Rect(Texture2D t, int ox, int oy, int x0, int y0, int w, int h, Color c)
        {
            for (int y = y0; y < y0 + h; y++)
            for (int x = x0; x < x0 + w; x++)
                if (x >= 0 && x < 32 && y >= 0 && y < 48)
                    t.SetPixel(ox + x, oy + y, c);
        }

        public static void DiagLine(Texture2D t, int ox, int oy, int x0, int y0, int x1, int y1, int thick, Color c)
        {
            int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
            for (int i = 0; i <= steps; i++)
            {
                float u = steps == 0 ? 0f : i / (float)steps;
                int px = Mathf.RoundToInt(Mathf.Lerp(x0, x1, u));
                int py = Mathf.RoundToInt(Mathf.Lerp(y0, y1, u));
                Rect(t, ox, oy, px, py, thick, thick, c);
            }
        }

        public static void ApplyCellOutline(Texture2D t, int ox, int oy)
        {
            var buf = new Color[32 * 48];
            for (int y = 0; y < 48; y++)
            for (int x = 0; x < 32; x++)
                buf[y * 32 + x] = t.GetPixel(ox + x, oy + y);

            for (int y = 0; y < 48; y++)
            for (int x = 0; x < 32; x++)
            {
                if (buf[y * 32 + x].a > 0.5f) continue;
                bool hit = (x > 0 && buf[y * 32 + x - 1].a > 0.5f)
                        || (x < 31 && buf[y * 32 + x + 1].a > 0.5f)
                        || (y > 0 && buf[(y - 1) * 32 + x].a > 0.5f)
                        || (y < 47 && buf[(y + 1) * 32 + x].a > 0.5f);
                if (hit) t.SetPixel(ox + x, oy + y, Outline);
            }
        }
    }
}