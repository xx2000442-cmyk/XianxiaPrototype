using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Xianxia.Editor
{
    internal static class M2NanoBananaRoomBuilder
    {
        public static void ApplyToPavilion(
            Transform pavilion, ref Renderer[] floor0Slabs, ref Renderer[] floor0NorthU,
            ref Renderer[] floor0WestU, ref Renderer[] floor0EastU, ref Renderer[] floor0Furn,
            Material pixelCultivatorMat)
        {
            M2NanoBananaAssetLoader.TryApplyCultivatorSheet(pixelCultivatorMat);
            if (!M2NanoBananaAssetLoader.HasCoreAssets()) return;

            foreach (string old in new[] { "HerbCabinet", "StorageCrate_A", "StorageCrate_B" })
            {
                Transform t = pavilion.Find(old);
                if (t != null) Object.DestroyImmediate(t.gameObject);
            }
            ApplyWalnutTrim(pavilion);

            Transform oldRoot = pavilion.Find("NB_Room1F");
            if (oldRoot != null) Object.DestroyImmediate(oldRoot.gameObject);
            Transform root = new GameObject("NB_Room1F").transform;
            root.SetParent(pavilion, false);

            var floorTex = M2NanoBananaAssetLoader.LoadTex("nb3_floor_1f_wide.png", false, false, true);
            if (floorTex == null) floorTex = M2NanoBananaAssetLoader.LoadTex("nb_floor_1f.png", false, false, true);
            var floorMat = M2NanoBananaAssetLoader.MakeCutawayMat("Mat_NB_Floor1F", floorTex, false, true, 0.62f, 3f, 0.28f, 26f, 2, Color.black);
            var floorRen = MakeQuad("InteriorFloor1F_PixelArt", root, new Vector3(0f, 0.082f, 0f), Quaternion.Euler(90f, 0f, 0f), new Vector3(13.40f, 9.00f, 1f), floorMat);
            floor0Slabs = Append(floor0Slabs, floorRen);

            floor0NorthU = Append(floor0NorthU, BuildWallLiner(root, "NorthWall1F_PixelLiner", "nb3_northwall_wide.png", new Vector3(0f, 1.69f, 4.485f), Quaternion.identity, new Vector3(13.40f, 3.22f, 1f)));
            floor0WestU = Append(floor0WestU, BuildWallLiner(root, "WestWall1F_PixelLiner", "nb_westwall_1f.png", new Vector3(-6.685f, 1.69f, 0f), Quaternion.Euler(0f, -90f, 0f), new Vector3(9.00f, 3.22f, 1f)));
            floor0EastU = Append(floor0EastU, BuildWallLiner(root, "EastWall1F_PixelLiner", "nb_eastwall_1f.png", new Vector3(6.685f, 1.69f, 0f), Quaternion.Euler(0f, 90f, 0f), new Vector3(9.00f, 3.22f, 1f)));

            Mesh unitQuad = M2NanoBananaAssetLoader.EnsureUnitBottomQuad();
            var shadowTex = M2NanoBananaAssetLoader.LoadTex("nb_contact_shadow.png", false, true, false);
            Material shadowMat = shadowTex != null ? M2NanoBananaAssetLoader.MakeContactShadowMat(shadowTex) : null;
            var added = new List<Renderer>(42);

            M2GrandHallPropsPlacer.PlaceAll(root, added, unitQuad, shadowMat);

            AddFillLight(root, "NB_CeilingFill_SW", new Vector3(-4.0f, 2.85f, -2.0f), new Color(1.0f, 0.94f, 0.85f), 3.4f, 12.0f);
            AddFillLight(root, "NB_CeilingFill_SE", new Vector3(3.4f, 2.85f, -2.0f), new Color(1.0f, 0.94f, 0.85f), 3.4f, 12.0f);
            AddFillLight(root, "NB_CeilingFill_NW", new Vector3(-3.8f, 2.85f, 2.3f), new Color(1.0f, 0.94f, 0.85f), 3.1f, 12.0f);
            AddFillLight(root, "NB_CeilingFill_NE", new Vector3(3.4f, 2.85f, 2.3f), new Color(1.0f, 0.94f, 0.85f), 3.1f, 12.0f);
            BuildCutawayWallCapFrame(root, ref floor0NorthU, ref floor0WestU, ref floor0EastU, ref floor0Slabs);
            AlignFurnaceToBagua(pavilion);
            Transform cornerL = pavilion.Find("IndoorCorner_LanternLight");
            if (cornerL != null) cornerL.localPosition = new Vector3(-3.85f, 2.45f, 3.35f);
            HideOldLanternCubes(cornerL);
            var clean = new List<Renderer>(floor0Furn.Length + added.Count);
            foreach (var r in floor0Furn) if (r != null) clean.Add(r);
            clean.AddRange(added);
            floor0Furn = clean.ToArray();
        }

        private static void ApplyWalnutTrim(Transform pavilion)
        {
            Shader s = Shader.Find("Xianxia/URP/SharpBilinearCutawayLit");
            string p = M2NanoBananaAssetLoader.MatDir + "/Mat_InteriorWalnutTrim.mat";
            Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { m = new Material(s); AssetDatabase.CreateAsset(m, p); } else m.shader = s;
            m.SetTexture("_BaseMap", null); m.SetColor("_BaseColor", new Color(0.24f, 0.16f, 0.11f));
            m.SetFloat("_Smoothness", 0.28f); m.SetFloat("_UseSharpBilinear", 0f); m.SetFloat("_ExteriorDimStrength", 0f);
            EditorUtility.SetDirty(m);
            string[] names = { "NorthBase", "WestBase", "EastBase", "NorthUpper_MullionV1", "NorthUpper_MullionV2", "NorthUpper_MullionH", "WestUpper_MullionV1", "WestUpper_MullionV2", "WestUpper_MullionH", "EastUpper_MullionV1", "EastUpper_MullionV2", "EastUpper_MullionH", "EastStaircase/StairRail_East" };
            foreach (string n in names) { Transform t = pavilion.Find(n); if (t != null && t.TryGetComponent<Renderer>(out var r)) r.sharedMaterial = m; }
        }

        private static Renderer BuildWallLiner(Transform root, string nm, string file, Vector3 pos, Quaternion rot, Vector3 scl)
        {
            var tex = M2NanoBananaAssetLoader.LoadTex(file, false, true, true);
            if (tex == null) return null;
            var mat = M2NanoBananaAssetLoader.MakeCutawayMat("Mat_" + nm, tex, true, true, 0.14f, 0f, 0f, 26f, 2, Color.black);
            return MakeQuad(nm, root, pos, rot, scl, mat);
        }

        internal static void AddProp(Transform root, List<Renderer> added, Mesh quad, Material shdMat, string nm, string file,
            Vector3 pos, float tilt, float w, float h, Vector3 colCtr, Vector3 colSz, Color emis)
        {
            var tex = M2NanoBananaAssetLoader.LoadTex(file, true, true, false);
            if (tex == null) return;
            float asp = tex.width / (float)Mathf.Max(1, tex.height);
            if (w <= 0f) w = h * asp; else if (h <= 0f) h = w / asp;
            var mat = M2NanoBananaAssetLoader.MakeCutawayMat("Mat_" + nm, tex, true, false, 0.16f, 0f, 0f, 26f, 0, emis);
            var go = new GameObject(nm); go.transform.SetParent(root, false);
            go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(tilt, 0f, 0f);
            go.transform.localScale = new Vector3(w, h, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = quad;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = true;
            added.Add(r);
            if (colSz.sqrMagnitude > 0.001f)
            {
                var cg = new GameObject(nm + "_Col"); cg.transform.SetParent(root, false);
                cg.transform.localPosition = colCtr; cg.AddComponent<BoxCollider>().size = colSz;
            }
            if (shdMat != null)
                added.Add(MakeQuad(nm + "_Shd", root, new Vector3(pos.x, 0.084f, pos.z + 0.18f), Quaternion.Euler(90f, 0f, 0f), new Vector3(w * 1.04f, Mathf.Max(0.45f, w * 0.42f), 1f), shdMat));
        }

        private static Renderer MakeQuad(string nm, Transform root, Vector3 pos, Quaternion rot, Vector3 scl, Material mat)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Quad); g.name = nm; g.transform.SetParent(root, false);
            g.transform.localPosition = pos; g.transform.localRotation = rot; g.transform.localScale = scl;
            Object.DestroyImmediate(g.GetComponent<Collider>());
            var r = g.GetComponent<Renderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = true;
            return r;
        }

        private static void AddFillLight(Transform root, string nm, Vector3 pos, Color col, float intensity, float range)
        {
            var g = new GameObject(nm); g.transform.SetParent(root, false); g.transform.localPosition = pos;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = col;
            l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
        }

        private static void AlignFurnaceToBagua(Transform pavilion)
        {
            Transform f = pavilion.Find("AlchemyFurnace_Bronze");
            if (f == null) return;
            f.localPosition = new Vector3(0.0f, 0.08f, 0.20f);
            Transform ring = f.Find("FurnaceSpiritRing");
            if (ring != null)
            {
                ring.localScale = new Vector3(0.86f, 0.014f, 0.86f);
                if (ring.TryGetComponent<Renderer>(out var rr)) rr.enabled = false;
            }
        }

        private static void BuildCutawayWallCapFrame(
            Transform root, ref Renderer[] northU, ref Renderer[] westU, ref Renderer[] eastU, ref Renderer[] slabs)
        {
            var capTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Art/Textures/Tex_PixelWallCap.png");
            var capMat = M2NanoBananaAssetLoader.MakeCutawayMat(
                "Mat_NB_WallCapFrame", capTex, false, true, 0.22f, 0f, 0f, 24f, 2, Color.black);
            capMat.SetColor("_BaseColor", new Color(0.78f, 0.62f, 0.46f));
            capMat.SetTextureScale("_BaseMap", new Vector2(14f, 1f));
            EditorUtility.SetDirty(capMat);

            // Crisp dark-bordered cutaway wall cap frame on North/West/East top edges (y = 3.305)
            northU = Append(northU, MakeQuad("WallCap_NorthTop", root, new Vector3(0f, 3.305f, 4.65f), Quaternion.Euler(90f, 0f, 0f), new Vector3(14.02f, 0.34f, 1f), capMat));
            westU  = Append(westU,  MakeQuad("WallCap_WestTop",  root, new Vector3(-6.85f, 3.305f, 0f), Quaternion.Euler(90f, 90f, 0f), new Vector3(9.32f, 0.34f, 1f), capMat));
            eastU  = Append(eastU,  MakeQuad("WallCap_EastTop",  root, new Vector3(6.85f, 3.305f, 0f),  Quaternion.Euler(90f, 90f, 0f), new Vector3(9.32f, 0.34f, 1f), capMat));

            // South cutaway base wall top cap (y = 0.505, leaving grand 2.4m doorway open)
            slabs = Append(slabs, MakeQuad("WallCap_SouthL", root, new Vector3(-4.10f, 0.505f, -4.65f), Quaternion.Euler(90f, 0f, 0f), new Vector3(5.82f, 0.34f, 1f), capMat));
            slabs = Append(slabs, MakeQuad("WallCap_SouthR", root, new Vector3(4.10f, 0.505f, -4.65f),  Quaternion.Euler(90f, 0f, 0f), new Vector3(5.82f, 0.34f, 1f), capMat));
        }

        private static void HideOldLanternCubes(Transform l) { if (l == null) return; foreach (var r in l.GetComponentsInChildren<Renderer>(true)) r.enabled = false; }
        private static Renderer[] Append(Renderer[] a, Renderer x) { if (x == null) return a; var l = new List<Renderer>(a ?? new Renderer[0]) { x }; return l.ToArray(); }
    }
}
