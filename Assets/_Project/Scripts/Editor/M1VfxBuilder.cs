using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Xianxia.Runtime;

namespace Xianxia.Editor
{
    internal static class M1VfxBuilder
    {
        private const string TexPath = "Assets/_Project/Art/Textures/Tex_SoftGlowParticle.png";
        private const string AddMatPath = "Assets/_Project/Art/Materials/Mat_VfxAdditiveGlow.mat";
        private const string SmokeMatPath = "Assets/_Project/Art/Materials/Mat_VfxSoftSmoke.mat";
        private const string RingMatPath = "Assets/_Project/Art/Materials/Mat_FurnaceSpiritRing.mat";

        public static (Material addMat, Material smokeMat, Material ringMat) EnsureAssets(Shader cutShader)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);
            if (tex == null)
            {
                tex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
                for (int y = 0; y < 32; y++)
                    for (int x = 0; x < 32; x++)
                    {
                        float dx = (x + 0.5f) / 16f - 1f;
                        float dy = (y + 0.5f) / 16f - 1f;
                        float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                    }
                tex.Apply();
                Directory.CreateDirectory(Path.GetDirectoryName(TexPath));
                File.WriteAllBytes(TexPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(TexPath, ImportAssetOptions.ForceUpdate);
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>(TexPath);
            }

            var pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var addMat = GetOrCreateParticleMat(AddMatPath, pShader, tex, true);
            var smokeMat = GetOrCreateParticleMat(SmokeMatPath, pShader, tex, false);

            var ringMat = AssetDatabase.LoadAssetAtPath<Material>(RingMatPath);
            if (ringMat == null) { ringMat = new Material(cutShader); AssetDatabase.CreateAsset(ringMat, RingMatPath); }
            else ringMat.shader = cutShader;
            ringMat.SetColor("_BaseColor", new Color(0.55f, 0.42f, 0.22f));
            ringMat.SetColor("_EmissionColor", new Color(0.45f, 0.30f, 0.12f));
            ringMat.SetFloat("_Smoothness", 0.65f); ringMat.SetFloat("_UseSharpBilinear", 0f); ringMat.SetFloat("_UseDitherCutaway", 0f);
            EditorUtility.SetDirty(ringMat);
            return (addMat, smokeMat, ringMat);
        }

        private static Material GetOrCreateParticleMat(string path, Shader shader, Texture2D tex, bool additive)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else m.shader = shader;
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_ZWrite", 0f);
            m.renderQueue = (int)RenderQueue.Transparent;
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            EditorUtility.SetDirty(m);
            return m;
        }

        public static ParticleSystem BuildEmbers(Transform parent, Material mat)
        {
            var go = new GameObject("Furnace_EmberPS"); go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = true; main.maxParticles = 120;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
            main.startColor = new Color(1f, 0.64f, 0.20f, 0.95f); main.gravityModifier = -0.18f;
            var em = ps.emission; em.rateOverTime = 3f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.36f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        public static ParticleSystem BuildSteam(Transform parent, Material mat)
        {
            var go = new GameObject("Furnace_SteamPS"); go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 1.24f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = true; main.maxParticles = 90;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.42f);
            main.startColor = new Color(0.90f, 0.94f, 0.98f, 0.55f); main.gravityModifier = -0.22f;
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 32f; sh.radius = 0.32f;
            sh.rotation = new Vector3(-90f, 0f, 0f);
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        public static void BuildIndoorDustMotes(Transform pavilion, Material mat)
        {
            var go = new GameObject("IndoorDustMotes"); go.transform.SetParent(pavilion, false);
            go.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = true; main.prewarm = true; main.maxParticles = 60;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5.0f, 9.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.16f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.095f);
            main.startColor = new Color(1f, 0.92f, 0.72f, 0.42f);
            var em = ps.emission; em.rateOverTime = 6.5f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(6.8f, 5.2f, 5.4f);
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
        }
    }
}