using UnityEngine;

namespace Xianxia.Editor
{
    internal static class M0SpriteGenerator
    {
        public static Texture2D CreateCultivatorSprite()
        {
            const int w = 32;
            const int h = 48;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            Color clear = new Color(0, 0, 0, 0);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) tex.SetPixel(x, y, clear);

            Color outline = new Color(0.08f, 0.09f, 0.12f, 1f);
            Color robeMain = new Color(0.24f, 0.56f, 0.62f, 1f);
            Color robeLight = new Color(0.84f, 0.90f, 0.88f, 1f);
            Color sash = new Color(0.86f, 0.64f, 0.24f, 1f);
            Color skin = new Color(0.95f, 0.82f, 0.70f, 1f);
            Color hair = new Color(0.14f, 0.14f, 0.18f, 1f);

            // Boots / hem
            FillRect(tex, 10, 2, 12, 5, outline);
            FillRect(tex, 11, 3, 4, 3, hair);
            FillRect(tex, 17, 3, 4, 3, hair);

            // Flowing Taoist robe
            FillRect(tex, 8, 6, 16, 18, outline);
            FillRect(tex, 9, 7, 14, 16, robeLight);
            FillRect(tex, 9, 7, 4, 16, robeMain);
            FillRect(tex, 19, 7, 4, 16, robeMain);
            FillRect(tex, 9, 18, 14, 3, sash);

            // Wide sleeves & torso
            FillRect(tex, 6, 21, 20, 12, outline);
            FillRect(tex, 7, 22, 18, 10, robeMain);
            FillRect(tex, 12, 22, 8, 10, robeLight);
            FillRect(tex, 15, 22, 2, 9, sash);

            // Head, face & hair topknot
            FillRect(tex, 10, 32, 12, 10, outline);
            FillRect(tex, 11, 33, 10, 8, skin);
            FillRect(tex, 11, 39, 10, 2, hair);
            FillRect(tex, 13, 41, 6, 5, outline);
            FillRect(tex, 14, 42, 4, 3, hair);
            FillRect(tex, 12, 43, 8, 1, sash); // Hairpin

            // Eyes
            tex.SetPixel(13, 36, outline);
            tex.SetPixel(18, 36, outline);

            tex.Apply();
            return tex;
        }

        private static void FillRect(Texture2D tex, int x0, int y0, int w, int h, Color c)
        {
            for (int y = y0; y < y0 + h; y++)
            for (int x = x0; x < x0 + w; x++)
            {
                if (x >= 0 && x < tex.width && y >= 0 && y < tex.height)
                    tex.SetPixel(x, y, c);
            }
        }
    }
}
