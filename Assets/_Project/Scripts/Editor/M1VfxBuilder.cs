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
            BuildMoteEmitter("IndoorDustMotes", pavilion, new Vector3(0f, 3.2f, 0f), new Vector3(6.8f, 5.2f, 5.4f),
                110, 16f, new Color(1f, 0.92f, 0.68f, 0.72f), mat);
            BuildMoteEmitter("WindowShaftMotes", pavilion, new Vector3(0f, 1.85f, 1.45f), new Vector3(3.4f, 2.5f, 2.8f),
                85, 14f, new Color(1f, 0.95f, 0.76f, 0.85f), mat);
        }

        private static void BuildMoteEmitter(string name, Transform parent, Vector3 pos, Vector3 box, int maxP, float rate, Color col, Material mat)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false); go.transform.localPosition = pos;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = true; main.prewarm = true; main.maxParticles = maxP;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4.5f, 8.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.04f, 0.14f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            main.startColor = col;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = box;
            ApplySoftAlphaFade(ps, 0.18f, 0.82f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.18f; noise.frequency = 0.45f; noise.scrollSpeed = 0.2f;
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
        }

        public static ParticleSystem BuildSwordSparks(Transform mountSwordRoot, Material mat)
        {
            if (mountSwordRoot == null) return null;
            var go = new GameObject("SwordSparkPS"); go.transform.SetParent(mountSwordRoot, false);
            go.transform.localPosition = new Vector3(0f, 0.02f, -0.82f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = true; main.maxParticles = 120;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.72f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.15f);
            main.startColor = new Color(0.55f, 0.96f, 1.0f, 0.95f);
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.22f;
            ApplySoftAlphaFade(ps, 0.08f, 1.0f);
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        public static ParticleSystem BuildFlightWindStreaks(Transform camTransform, Material mat)
        {
            if (camTransform == null) return null;
            var go = new GameObject("FlightWindStreaks"); go.transform.SetParent(camTransform, false);
            go.transform.localPosition = new Vector3(0f, 0f, 9.5f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = true; main.maxParticles = 90;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.50f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
            main.startColor = new Color(0.84f, 0.96f, 1.0f, 0.42f);
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 5.6f; sh.radiusThickness = 0.32f;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local; vel.z = -30f;
            ApplySoftAlphaFade(ps, 0.15f, 0.85f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
            r.renderMode = ParticleSystemRenderMode.Stretch; r.lengthScale = 7.5f; r.velocityScale = 0.04f;
            return ps;
        }

        private static void ApplySoftAlphaFade(ParticleSystem ps, float fadeInEnd, float fadeOutStart)
        {
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, fadeInEnd), new GradientAlphaKey(1f, fadeOutStart), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }
    }
}