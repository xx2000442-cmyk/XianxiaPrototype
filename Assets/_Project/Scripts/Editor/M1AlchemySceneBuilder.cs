using UnityEngine;
using UnityEngine.Rendering;
using Xianxia.Runtime;

namespace Xianxia.Editor
{
    internal static class M1AlchemySceneBuilder
    {
        public static void Build(
            Transform envRoot, Terrain terrain, Transform furnaceTransform,
            CultivatorController player, Material stoneMat)
        {
            var herbGroup = new GameObject("SpiritHerbs").transform;
            herbGroup.SetParent(envRoot, false);

            var specs = new (string id, string name, Color col, float x, float z)[]
            {
                // Courtyard & Spirit Pond (easy first brew within seconds!)
                ("qingmu_lotus", "青木莲", new Color(0.36f, 0.84f, 0.44f), -5.6f, -4.6f),
                ("qingmu_lotus", "青木莲", new Color(0.36f, 0.84f, 0.44f),  5.8f,  4.8f),
                ("qingmu_lotus", "青木莲", new Color(0.36f, 0.84f, 0.44f), -13.5f, 10.5f),
                ("ninglu_grass", "凝露草", new Color(0.34f, 0.78f, 0.94f), -4.6f,  2.8f),
                ("ninglu_grass", "凝露草", new Color(0.34f, 0.78f, 0.94f), -5.2f, -1.6f),
                ("ninglu_grass", "凝露草", new Color(0.34f, 0.78f, 0.94f),  5.5f, -5.2f),
                // East Trestle & Lookout Pavilion
                ("chiyang_ganoderma", "赤阳芝", new Color(0.96f, 0.45f, 0.22f), 14.5f,  2.8f),
                ("chiyang_ganoderma", "赤阳芝", new Color(0.96f, 0.45f, 0.22f), 22.8f,  6.5f),
                ("chiyang_ganoderma", "赤阳芝", new Color(0.96f, 0.45f, 0.22f), 29.0f, 13.8f),
                // SW Stone Steps & Cloud-Sea Cliff Deck
                ("xuanyan_ginseng", "玄岩参", new Color(0.86f, 0.68f, 0.34f), -4.2f, -16.8f),
                ("xuanyan_ginseng", "玄岩参", new Color(0.86f, 0.68f, 0.34f), -12.8f, -31.5f),
                ("xuanyan_ginseng", "玄岩参", new Color(0.86f, 0.68f, 0.34f), -17.5f, -43.0f)
            };

            Shader cutShader = Shader.Find("Xianxia/URP/SharpBilinearCutawayLit");
            for (int i = 0; i < specs.Length; i++)
            {
                var s = specs[i];
                bool inYard = Mathf.Abs(s.x) <= 8.8f && Mathf.Abs(s.z) <= 8.8f;
                float y = inYard ? 0f : M0TerrainBuilder.SampleWorldHeight(terrain, s.x, s.z);
                BuildHerbNode(herbGroup, $"Herb_{s.id}_{i}", s.id, s.name, s.col, new Vector3(s.x, y, s.z), cutShader, stoneMat);
            }

            var vfxAssets = M1VfxBuilder.EnsureAssets(cutShader);
            AlchemyFurnaceStation station = null;
            if (furnaceTransform != null)
            {
                station = furnaceTransform.gameObject.GetComponent<AlchemyFurnaceStation>();
                if (station == null) station = furnaceTransform.gameObject.AddComponent<AlchemyFurnaceStation>();
                station.furnaceFlicker = furnaceTransform.GetComponentInChildren<FurnaceLightFlicker>();
                var fireCore = furnaceTransform.Find("CauldronBody/FurnaceFireCore") ?? furnaceTransform.Find("FurnaceFireCore");
                station.fireCoreRenderer = fireCore != null ? fireCore.GetComponent<Renderer>() : null;

                var ringTf = furnaceTransform.Find("FurnaceSpiritRing");
                var ringRen = ringTf != null ? ringTf.GetComponent<Renderer>() : null;
                if (ringRen != null) ringRen.sharedMaterial = vfxAssets.ringMat;

                var vfx = furnaceTransform.gameObject.GetComponent<FurnaceVfxController>() ?? furnaceTransform.gameObject.AddComponent<FurnaceVfxController>();
                vfx.furnaceLid = furnaceTransform.Find("FurnaceLid");
                vfx.cauldronBody = furnaceTransform.Find("CauldronBody");
                vfx.spiritRingRenderer = ringRen;
                vfx.emberParticles = M1VfxBuilder.BuildEmbers(furnaceTransform, vfxAssets.addMat);
                vfx.steamParticles = M1VfxBuilder.BuildSteam(furnaceTransform, vfxAssets.smokeMat);
                station.furnaceVfx = vfx;

                var meshRens = new System.Collections.Generic.List<Renderer>(12);
                foreach (var rr in furnaceTransform.GetComponentsInChildren<Renderer>(true))
                    if (!(rr is ParticleSystemRenderer)) meshRens.Add(rr);
                station.highlightRenderers = meshRens.ToArray();
                if (furnaceTransform.parent != null)
                    M1VfxBuilder.BuildIndoorDustMotes(furnaceTransform.parent, vfxAssets.addMat);
            }

            var vis = player.GetComponentInChildren<PixelBillboardVisual>(true);
            if (vis != null && vis.swordTrail != null) vis.swordTrail.sharedMaterial = vfxAssets.addMat;
            if (vis != null && vis.mountSwordRoot != null)
                vis.swordSparkParticles = M1VfxBuilder.BuildSwordSparks(vis.mountSwordRoot, vfxAssets.addMat);
            var camRig = Object.FindAnyObjectByType<XianxiaCameraRig>();
            if (camRig != null)
                camRig.flightWindStreaks = M1VfxBuilder.BuildFlightWindStreaks(camRig.transform, vfxAssets.addMat);

            var interactor = player.gameObject.GetComponent<PlayerInteractionController>();
            if (interactor == null) interactor = player.gameObject.AddComponent<PlayerInteractionController>();
            interactor.cultivator = player;
            player.interaction = interactor;
            player.externalInteractOverride = true;

            var cvfx = player.gameObject.GetComponent<CultivatorVfxController>() ?? player.gameObject.AddComponent<CultivatorVfxController>();
            var auraGo = new GameObject("Cultivator_AuraPS"); auraGo.transform.SetParent(player.transform, false);
            auraGo.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            var auraPs = auraGo.AddComponent<ParticleSystem>();
            var am = auraPs.main; am.loop = true; am.maxParticles = 140; am.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.3f);
            am.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.8f); am.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
            am.gravityModifier = -0.25f;
            var aem = auraPs.emission; aem.rateOverTime = 0f;
            var ash = auraPs.shape; ash.shapeType = ParticleSystemShapeType.Circle; ash.radius = 0.55f; ash.rotation = new Vector3(-90f, 0f, 0f);
            var ar = auraPs.GetComponent<ParticleSystemRenderer>(); ar.sharedMaterial = vfxAssets.addMat; ar.shadowCastingMode = ShadowCastingMode.Off;
            var alGo = new GameObject("Cultivator_AuraLight"); alGo.transform.SetParent(player.transform, false);
            alGo.transform.localPosition = new Vector3(0f, 1.1f, 0f);
            var al = alGo.AddComponent<Light>(); al.type = LightType.Point; al.range = 6.5f; al.intensity = 0f; al.shadows = LightShadows.None;
            cvfx.auraParticles = auraPs; cvfx.auraLight = al;
            interactor.cultivatorVfx = cvfx;

            var medGo = GameObject.Find("Floor1_MeditationMat");
            MeditationStation medStation = null;
            if (medGo != null)
            {
                medStation = medGo.GetComponent<MeditationStation>() ?? medGo.AddComponent<MeditationStation>();
                medStation.highlightRenderers = new[] { medGo.GetComponent<Renderer>() };
            }
            var shelfGo = GameObject.Find("Floor1_ScriptureShelf");
            ScriptureShelfStation shelfStation = null;
            if (shelfGo != null)
            {
                shelfStation = shelfGo.GetComponent<ScriptureShelfStation>() ?? shelfGo.AddComponent<ScriptureShelfStation>();
                shelfStation.highlightRenderers = new[] { shelfGo.GetComponent<Renderer>() };
            }

            var hudGo = new GameObject("AlchemyHud_UI");
            var hud = hudGo.AddComponent<AlchemyHudView>();
            hud.interactor = interactor;
            hud.furnace = station;
            var cultHud = hudGo.AddComponent<CultivationHudPanel>();
            cultHud.hud = hud; cultHud.interactor = interactor;
            cultHud.meditation = medStation; cultHud.scripture = shelfStation;
        }

        private static void BuildHerbNode(
            Transform parent, string name, string herbId, string displayName,
            Color color, Vector3 worldPos, Shader shader, Material stoneMat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = worldPos;

            var vis = new GameObject("Visual");
            vis.transform.SetParent(go.transform, false);

            var mat = GetOrCreateHerbMat($"Mat_Herb_{herbId}", shader, color);

            var basePad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            basePad.name = "MossBase";
            basePad.transform.SetParent(vis.transform, false);
            basePad.transform.localPosition = new Vector3(0f, 0.045f, 0f);
            basePad.transform.localScale = new Vector3(0.56f, 0.045f, 0.56f);
            Object.DestroyImmediate(basePad.GetComponent<Collider>());
            basePad.GetComponent<Renderer>().sharedMaterial = stoneMat;

            var stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stem.name = "LotusStem";
            stem.transform.SetParent(vis.transform, false);
            stem.transform.localPosition = new Vector3(0f, 0.22f, 0f);
            stem.transform.localScale = new Vector3(0.055f, 0.17f, 0.055f);
            Object.DestroyImmediate(stem.GetComponent<Collider>());
            stem.GetComponent<Renderer>().sharedMaterial = stoneMat;

            var hl = new Renderer[6];
            for (int p = 0; p < 5; p++)
            {
                float ang = p * 72f;
                float rad = ang * Mathf.Deg2Rad;
                var petal = GameObject.CreatePrimitive(PrimitiveType.Cube);
                petal.name = $"Petal_{p}";
                petal.transform.SetParent(vis.transform, false);
                petal.transform.localPosition = new Vector3(Mathf.Cos(rad) * 0.21f, 0.36f, Mathf.Sin(rad) * 0.21f);
                petal.transform.localRotation = Quaternion.Euler(0f, -ang, 28f);
                petal.transform.localScale = new Vector3(0.30f, 0.042f, 0.14f);
                Object.DestroyImmediate(petal.GetComponent<Collider>());
                hl[p] = petal.GetComponent<Renderer>();
                hl[p].sharedMaterial = mat;
            }

            var stamen = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stamen.name = "CrystalStamen";
            stamen.transform.SetParent(vis.transform, false);
            stamen.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            stamen.transform.localRotation = Quaternion.Euler(35f, 45f, 35f);
            stamen.transform.localScale = Vector3.one * 0.15f;
            Object.DestroyImmediate(stamen.GetComponent<Collider>());
            hl[5] = stamen.GetComponent<Renderer>();
            hl[5].sharedMaterial = mat;

            var node = go.AddComponent<SpiritHerbNode>();
            node.herbId = herbId;
            node.displayName = displayName;
            node.visualRoot = vis;
            node.highlightColor = new Color(color.r, color.g, color.b, 1f);
            node.highlightRenderers = hl;
        }

        private static Material GetOrCreateHerbMat(string matName, Shader shader, Color color)
        {
            string path = $"Assets/_Project/Art/Materials/{matName}.mat";
            var mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                UnityEditor.AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            mat.SetColor("_BaseColor", color);
            mat.SetColor("_EmissionColor", color * 0.85f);
            mat.SetFloat("_Smoothness", 0.55f);
            mat.SetFloat("_UseSharpBilinear", 0f);
            mat.SetFloat("_UseDitherCutaway", 0f);
            UnityEditor.EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
