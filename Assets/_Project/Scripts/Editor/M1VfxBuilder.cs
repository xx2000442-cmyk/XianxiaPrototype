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

        public static (Mesh crescentMesh, Material slashMat) EnsureSwordQiAssets()
        {
            const string meshPath = "Assets/_Project/Art/Meshes/Mesh_SwordQiCrescent.asset";
            const string matPath = "Assets/_Project/Art/Materials/Mat_SwordQiSlash.mat";
            System.IO.Directory.CreateDirectory("Assets/_Project/Art/Meshes");

            const int segs = 14;
            var verts = new System.Collections.Generic.List<Vector3>();
            var cols = new System.Collections.Generic.List<Color>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var tris = new System.Collections.Generic.List<int>();
            for (int i = 0; i <= segs; i++)
            {
                float t = i / (float)segs;
                float u = t * 2f - 1f;
                float x = u * 1.90f;
                float sweepZ = 0.72f - u * u * 1.32f;
                float s = Mathf.Max(0f, Mathf.Sin(t * Mathf.PI));
                float tipFade = Mathf.Clamp01(s * 1.45f);
                float chord = Mathf.Lerp(0.22f, 1.45f, Mathf.Pow(s, 0.72f));
                verts.Add(new Vector3(x, 0.06f, sweepZ));
                verts.Add(new Vector3(x, -0.04f, sweepZ - chord));
                cols.Add(new Color(0.88f, 1.0f, 1.0f, tipFade));
                cols.Add(new Color(0.04f, 0.56f, 0.88f, 0.0f));
                uvs.Add(new Vector2(t, 1f));
                uvs.Add(new Vector2(t, 0f));
                if (i < segs)
                {
                    int b = i * 2;
                    tris.Add(b); tris.Add(b + 2); tris.Add(b + 1);
                    tris.Add(b + 1); tris.Add(b + 2); tris.Add(b + 3);
                }
            }
            if (AssetDatabase.LoadAssetAtPath<Mesh>(meshPath) != null) AssetDatabase.DeleteAsset(meshPath);
            var mesh = new Mesh { name = "Mesh_SwordQiCrescent" };
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, meshPath);

            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) { mat = new Material(sh); AssetDatabase.CreateAsset(mat, matPath); } else mat.shader = sh;
            mat.SetFloat("_Surface", 1f); mat.SetFloat("_Blend", 0f); mat.SetFloat("_Cull", 0f); mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = 3000;
            mat.SetColor("_BaseColor", new Color(0.08f, 0.92f, 1.18f, 0.98f));
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return (mesh, mat);
        }

        public static (ParticleSystem drops, ParticleSystem splashes) BuildWeatherRainSystems(Transform parent)
        {
            const string rainMatPath = "Assets/_Project/Art/Materials/Mat_WeatherRainStreak.mat";
            Shader sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var rMat = AssetDatabase.LoadAssetAtPath<Material>(rainMatPath);
            if (rMat == null) { rMat = new Material(sh); AssetDatabase.CreateAsset(rMat, rainMatPath); } else rMat.shader = sh;
            rMat.SetFloat("_Surface", 1f); rMat.SetFloat("_Blend", 0f); rMat.SetFloat("_ZWrite", 0f);
            rMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            rMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            rMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            rMat.SetOverrideTag("RenderType", "Transparent");
            rMat.renderQueue = 3000;
            rMat.SetColor("_BaseColor", new Color(0.80f, 0.88f, 0.96f, 0.50f));
            EditorUtility.SetDirty(rMat);

            var dropGo = new GameObject("WeatherRainDrops"); dropGo.transform.SetParent(parent, false);
            var drops = dropGo.AddComponent<ParticleSystem>();
            var dm = drops.main; dm.loop = true; dm.playOnAwake = true; dm.simulationSpace = ParticleSystemSimulationSpace.World;
            dm.maxParticles = 1400; dm.startLifetime = 0.85f; dm.startSpeed = 0f;
            dm.startSize = new ParticleSystem.MinMaxCurve(0.014f, 0.026f);
            dm.startColor = new Color(0.84f, 0.92f, 1.0f, 0.42f);
            var dem = drops.emission; dem.rateOverTime = 0f;
            var dsh = drops.shape; dsh.shapeType = ParticleSystemShapeType.Box; dsh.scale = new Vector3(38f, 1.5f, 38f);
            var dvel = drops.velocityOverLifetime; dvel.enabled = true; dvel.space = ParticleSystemSimulationSpace.World; dvel.y = -24f;
            var dr = drops.GetComponent<ParticleSystemRenderer>();
            dr.renderMode = ParticleSystemRenderMode.Stretch; dr.velocityScale = 0.062f; dr.lengthScale = 3.2f;
            dr.sharedMaterial = rMat; dr.shadowCastingMode = ShadowCastingMode.Off; dr.receiveShadows = false;

            var mistGo = new GameObject("WeatherRainMist"); mistGo.transform.SetParent(parent, false);
            var splashes = mistGo.AddComponent<ParticleSystem>();
            var sm = splashes.main; sm.loop = true; sm.playOnAwake = true; sm.simulationSpace = ParticleSystemSimulationSpace.World;
            sm.maxParticles = 160; sm.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.65f); sm.startSpeed = 0.4f;
            sm.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.62f);
            sm.startColor = new Color(0.82f, 0.89f, 0.96f, 0.20f);
            var sem = splashes.emission; sem.rateOverTime = 0f;
            var ssh = splashes.shape; ssh.shapeType = ParticleSystemShapeType.Box; ssh.scale = new Vector3(32f, 0.25f, 32f);
            ApplySoftAlphaFade(splashes, 0.2f, 0.8f);
            var sr = splashes.GetComponent<ParticleSystemRenderer>();
            sr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(SmokeMatPath) ?? AssetDatabase.LoadAssetAtPath<Material>(AddMatPath);
            sr.shadowCastingMode = ShadowCastingMode.Off;
            return (drops, splashes);
        }
    }
}