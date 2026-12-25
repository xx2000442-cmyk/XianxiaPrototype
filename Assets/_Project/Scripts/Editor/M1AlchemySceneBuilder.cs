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

            AlchemyFurnaceStation station = null;
            if (furnaceTransform != null)
            {
                station = furnaceTransform.gameObject.GetComponent<AlchemyFurnaceStation>();
                if (station == null) station = furnaceTransform.gameObject.AddComponent<AlchemyFurnaceStation>();
                station.furnaceFlicker = furnaceTransform.GetComponentInChildren<FurnaceLightFlicker>();
                var fireCore = furnaceTransform.Find("FurnaceFireCore");
                station.fireCoreRenderer = fireCore != null ? fireCore.GetComponent<Renderer>() : null;
                station.highlightRenderers = fireCore != null
                    ? new[] { furnaceTransform.GetComponent<Renderer>(), fireCore.GetComponent<Renderer>() }
                    : new[] { furnaceTransform.GetComponent<Renderer>() };
            }

            var interactor = player.gameObject.GetComponent<PlayerInteractionController>();
            if (interactor == null) interactor = player.gameObject.AddComponent<PlayerInteractionController>();
            interactor.cultivator = player;
            player.externalInteractOverride = true;

            var hudGo = new GameObject("AlchemyHud_UI");
            var hud = hudGo.AddComponent<AlchemyHudView>();
            hud.interactor = interactor;
            hud.furnace = station;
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
            basePad.name = "StemPad";
            basePad.transform.SetParent(vis.transform, false);
            basePad.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            basePad.transform.localScale = new Vector3(0.55f, 0.08f, 0.55f);
            Object.DestroyImmediate(basePad.GetComponent<Collider>());
            basePad.GetComponent<Renderer>().sharedMaterial = stoneMat;

            var bud = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bud.name = "CrystalBud";
            bud.transform.SetParent(vis.transform, false);
            bud.transform.localPosition = new Vector3(0f, 0.44f, 0f);
            bud.transform.localRotation = Quaternion.Euler(35f, 45f, 25f);
            bud.transform.localScale = Vector3.one * 0.36f;
            Object.DestroyImmediate(bud.GetComponent<Collider>());
            var budRen = bud.GetComponent<Renderer>();
            budRen.sharedMaterial = mat;

            var leafA = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leafA.name = "Leaf_A";
            leafA.transform.SetParent(vis.transform, false);
            leafA.transform.localPosition = new Vector3(-0.22f, 0.24f, 0.08f);
            leafA.transform.localRotation = Quaternion.Euler(18f, 20f, 28f);
            leafA.transform.localScale = new Vector3(0.46f, 0.08f, 0.18f);
            Object.DestroyImmediate(leafA.GetComponent<Collider>());
            var leafRenA = leafA.GetComponent<Renderer>();
            leafRenA.sharedMaterial = mat;

            var leafB = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leafB.name = "Leaf_B";
            leafB.transform.SetParent(vis.transform, false);
            leafB.transform.localPosition = new Vector3(0.22f, 0.22f, -0.06f);
            leafB.transform.localRotation = Quaternion.Euler(-14f, -30f, -26f);
            leafB.transform.localScale = new Vector3(0.42f, 0.08f, 0.16f);
            Object.DestroyImmediate(leafB.GetComponent<Collider>());
            var leafRenB = leafB.GetComponent<Renderer>();
            leafRenB.sharedMaterial = mat;

            var node = go.AddComponent<SpiritHerbNode>();
            node.herbId = herbId;
            node.displayName = displayName;
            node.visualRoot = vis;
            node.highlightColor = new Color(color.r, color.g, color.b, 1f);
            node.highlightRenderers = new[] { budRen, leafRenA, leafRenB };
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
