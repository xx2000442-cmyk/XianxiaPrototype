using System.IO;
using UnityEditor;
using UnityEngine;

namespace Xianxia.Editor
{
    internal static class M2NanoBananaAssetLoader
    {
        public const string TexDir = "Assets/_Project/Art/Textures/NanoBanana";
        public const string MatDir = "Assets/_Project/Art/Materials";
        private const string QuadPath = "Assets/_Project/Art/Meshes/Mesh_UnitBottomQuad.asset";

        public static bool HasCoreAssets() => File.Exists(Path.Combine(Directory.GetCurrentDirectory(), TexDir + "/nb_floor_1f.png"));

        public static Mesh EnsureUnitBottomQuad()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(QuadPath));
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(QuadPath);
            Vector3 n = new Vector3(0f, 0.88f, -0.47f).normalized;
            if (mesh != null)
            {
                mesh.normals = new[] { n, n, n, n };
                EditorUtility.SetDirty(mesh);
                AssetDatabase.SaveAssets();
                return mesh;
            }
            mesh = new Mesh
            {
                name = "Mesh_UnitBottomQuad",
                vertices = new[]
                {
                    new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f),
                    new Vector3(-0.5f, 1f, 0f), new Vector3(0.5f, 1f, 0f)
                },
                normals = new[] { n, n, n, n },
                uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) },
                triangles = new[] { 0, 2, 1, 1, 2, 3 }
            };
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, QuadPath);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        public static Texture2D LoadTex(string fileName, bool isPointSprite, bool hasAlpha, bool mipmaps)
        {
            string assetPath = $"{TexDir}/{fileName}";
            if (!File.Exists(Path.Combine(Directory.GetCurrentDirectory(), assetPath))) return null;
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter imp)
            {
                imp.filterMode = isPointSprite ? FilterMode.Point : FilterMode.Bilinear;
                imp.mipmapEnabled = mipmaps;
                if (mipmaps) { imp.mipMapBias = -0.5f; imp.mipmapFilter = TextureImporterMipFilter.BoxFilter; }
                imp.textureCompression = (isPointSprite || !mipmaps) ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
                imp.alphaIsTransparency = hasAlpha;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        public static Material MakeCutawayMat(string matName, Texture2D tex, bool alphaClip, bool sharpBilinear,
            float smooth, float specSteps, float specStr, float specPow, int cullMode, Color emission)
        {
            Shader shader = Shader.Find("Xianxia/URP/SharpBilinearCutawayLit");
            string path = $"{MatDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = shader;
            mat.SetTexture("_BaseMap", tex);
            mat.SetTextureScale("_BaseMap", Vector2.one);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetColor("_EmissionColor", emission);
            mat.SetFloat("_Smoothness", smooth);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_UseSharpBilinear", sharpBilinear ? 1f : 0f);
            mat.SetFloat("_UseDitherCutaway", 0f);
            mat.SetFloat("_PixelSpecularSteps", specSteps);
            mat.SetFloat("_PixelSpecularStrength", specStr);
            mat.SetFloat("_PixelSpecularPower", specPow);
            mat.SetFloat("_ExteriorDimStrength", 0f);
            mat.SetFloat("_Cutoff", 0.5f);
            mat.SetFloat("_Cull", cullMode);
            mat.SetFloat("_AlphaClip", alphaClip ? 1f : 0f);
            if (alphaClip) mat.EnableKeyword("_ALPHATEST_ON"); else mat.DisableKeyword("_ALPHATEST_ON");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static Material MakeContactShadowMat(Texture2D shadowTex)
        {
            string path = $"{MatDir}/Mat_NB_ContactShadow.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = shader;
            mat.SetTexture("_BaseMap", shadowTex);
            mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.72f));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 2990;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static void TryApplyCultivatorSheet(Material pixelCultivatorMat)
        {
            if (pixelCultivatorMat == null) return;
            Texture2D sheet = LoadTex("nb_cultivator_sheet.png", true, true, false);
            if (sheet == null) return;
            pixelCultivatorMat.SetTexture("_BaseMap", sheet);
            EditorUtility.SetDirty(pixelCultivatorMat);
        }
    }
}
