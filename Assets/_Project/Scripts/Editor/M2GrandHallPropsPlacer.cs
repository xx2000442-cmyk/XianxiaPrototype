using System.Collections.Generic;
using UnityEngine;

namespace Xianxia.Editor
{
    internal static class M2GrandHallPropsPlacer
    {
        public static void PlaceAll(Transform root, List<Renderer> added, Mesh quad, Material shdMat)
        {
            Color warmLantern = new Color(0.45f, 0.28f, 0.10f);
            Color warmEmber = Color.black;

            // Zone 1: Central-North Cauldron Sanctuary
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_WindowSillHerbs", "nb_prop_sill_herbs.png", new Vector3(0.0f, 0.08f, 4.02f), 22f, 0f, 0.88f, new Vector3(0f, 0.44f, 4.18f), new Vector3(1.80f, 0.78f, 0.46f), Color.black);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_BrazierWood_L", "nb3_prop_brazier_wood.png", new Vector3(-2.15f, 0.08f, 0.65f), 24f, 0f, 1.24f, new Vector3(-2.15f, 0.56f, 0.88f), new Vector3(1.10f, 1.05f, 0.72f), warmEmber);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_BrazierWood_R", "nb3_prop_brazier_wood.png", new Vector3(2.15f, 0.08f, 0.65f), 24f, 0f, 1.24f, new Vector3(2.15f, 0.56f, 0.88f), new Vector3(1.10f, 1.05f, 0.72f), warmEmber);

            // Zone 2: West Wing — Apothecary & Herb Prep
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_ApothecaryCabinet", "nb_prop_cabinet.png", new Vector3(-5.10f, 0.08f, 3.82f), 22f, 0f, 2.15f, new Vector3(-5.10f, 1.02f, 4.06f), new Vector3(2.10f, 1.92f, 0.70f), Color.black);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_HerbDryingRack", "nb3_prop_drying_rack.png", new Vector3(-2.75f, 0.08f, 3.78f), 22f, 0f, 2.02f, new Vector3(-2.75f, 0.95f, 4.02f), new Vector3(1.55f, 1.80f, 0.65f), Color.black);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_JarsStoolCluster", "nb_prop_jars_stool.png", new Vector3(-5.90f, 0.08f, 1.85f), 22f, 0f, 1.24f, new Vector3(-5.90f, 0.52f, 2.08f), new Vector3(1.05f, 0.90f, 0.70f), Color.black);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_HerbWashBasin", "nb3_prop_wash_basin.png", new Vector3(-5.65f, 0.08f, -0.45f), 24f, 1.82f, 0f, new Vector3(-5.65f, 0.50f, -0.18f), new Vector3(1.55f, 0.88f, 0.82f), Color.black);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_HerbWorkbench_L", "nb_prop_herb_table.png", new Vector3(-3.35f, 0.08f, -1.55f), 26f, 2.05f, 0f, new Vector3(-3.35f, 0.50f, -1.20f), new Vector3(1.85f, 0.88f, 0.76f), Color.black);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_CratesCharcoalVat", "nb_prop_crates_vat.png", new Vector3(-5.65f, 0.08f, -3.55f), 24f, 1.82f, 0f, new Vector3(-5.65f, 0.52f, -3.28f), new Vector3(1.62f, 0.94f, 0.78f), Color.black);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_FoldingScreen_SW", "nb3_prop_screen.png", new Vector3(-3.45f, 0.08f, -3.72f), 20f, 0f, 1.88f, new Vector3(-3.45f, 0.90f, -3.50f), new Vector3(1.45f, 1.70f, 0.36f), Color.black);

            // Zone 3: East Wing — Bottling, Ledger & Tea Nook (leaves East stairs approach x in [4.6, 6.6] clear!)
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_ElixirDisplayCab", "nb3_prop_display_cab.png", new Vector3(2.85f, 0.08f, 3.82f), 22f, 0f, 2.10f, new Vector3(2.85f, 1.00f, 4.06f), new Vector3(1.55f, 1.88f, 0.65f), Color.black);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_ScrollElixirShelf", "nb_prop_scroll_shelf.png", new Vector3(4.55f, 0.08f, 3.82f), 22f, 0f, 1.85f, new Vector3(4.55f, 0.88f, 4.06f), new Vector3(1.45f, 1.65f, 0.65f), Color.black);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_LedgerDesk_E", "nb3_prop_ledger_desk.png", new Vector3(3.92f, 0.08f, 1.15f), 24f, 1.85f, 0f, new Vector3(3.92f, 0.48f, 1.44f), new Vector3(1.55f, 0.86f, 0.78f), Color.black);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_ElixirWorkbench_R", "nb_prop_elixir_table.png", new Vector3(2.80f, 0.08f, -1.55f), 26f, 1.95f, 0f, new Vector3(2.80f, 0.48f, -1.20f), new Vector3(1.70f, 0.86f, 0.76f), Color.black);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_TeaTable_SE", "nb3_prop_tea_table.png", new Vector3(3.05f, 0.08f, -3.55f), 26f, 1.88f, 0f, new Vector3(3.05f, 0.34f, -3.28f), new Vector3(1.60f, 0.56f, 0.90f), Color.black);

            // Zone 4: Grand South Foyer Bonsai & Hanging Lanterns
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_Bonsai_DoorL", "nb3_prop_bonsai.png", new Vector3(-1.85f, 0.08f, -3.95f), 22f, 0f, 1.38f, new Vector3(-1.85f, 0.62f, -3.76f), new Vector3(0.75f, 1.15f, 0.60f), Color.black);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, shdMat, "NB_Bonsai_DoorR", "nb3_prop_bonsai.png", new Vector3(1.85f, 0.08f, -3.95f), 22f, 0f, 1.38f, new Vector3(1.85f, 0.62f, -3.76f), new Vector3(0.75f, 1.15f, 0.60f), Color.black);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, null, "NB_HangingLantern_W", "nb_prop_lantern.png", new Vector3(-3.85f, 2.15f, 3.35f), 18f, 0f, 0.78f, Vector3.zero, Vector3.zero, warmLantern);
            M2NanoBananaRoomBuilder.AddProp(root, added, quad, null, "NB_HangingLantern_E", "nb_prop_lantern.png", new Vector3(1.98f, 2.15f, 3.35f), 18f, 0f, 0.78f, Vector3.zero, Vector3.zero, warmLantern);
        }
    }
}
