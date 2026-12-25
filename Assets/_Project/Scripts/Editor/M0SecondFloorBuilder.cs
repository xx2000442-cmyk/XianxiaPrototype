using System.Collections.Generic;
using UnityEngine;
using Xianxia.Runtime;

namespace Xianxia.Editor
{
    internal static class M0SecondFloorBuilder
    {
        public static (FloorLevelData floor1, Renderer[] roof, Light upperLantern, Light upperWindowSpot) Build(
            Transform pavilion,
            Material woodMat, Material wallPlasterMat, Material wallCapMat,
            Material roofMat, Material cabinetMat, Material crateMat, Material lanternPaperMat,
            Material deskMat, Material matCushionMat)
        {
            const float yBase = 3.35f;
            BuildEastStaircase(pavilion, woodMat, wallCapMat);

            // Floor 1 slabs leave a real stairwell opening on the far East side (x > 4.95, z < 2.95).
            Renderer slabMain = Box("Floor1_Slab_Main", pavilion, new Vector3(-0.925f, yBase, 0f), new Vector3(11.55f, 0.16f, 9.0f), woodMat).GetComponent<Renderer>();
            Renderer slabLand = Box("Floor1_Slab_Landing", pavilion, new Vector3(5.825f, yBase, 3.725f), new Vector3(1.95f, 0.16f, 1.55f), woodMat).GetComponent<Renderer>();
            Renderer stairRail = Box("Floor1_StairRail", pavilion, new Vector3(4.90f, yBase + 0.53f, -0.45f), new Vector3(0.12f, 0.9f, 6.2f), wallCapMat).GetComponent<Renderer>();

            Renderer[] baseWalls = new[]
            {
                Box("F1_NorthBase", pavilion, new Vector3(0f, yBase + 0.33f, 4.65f), new Vector3(14f, 0.5f, 0.3f), wallCapMat).GetComponent<Renderer>(),
                Box("F1_EastBase", pavilion, new Vector3(6.85f, yBase + 0.33f, 0f), new Vector3(0.3f, 0.5f, 9.0f), wallCapMat).GetComponent<Renderer>(),
                Box("F1_WestBase", pavilion, new Vector3(-6.85f, yBase + 0.33f, 0f), new Vector3(0.3f, 0.5f, 9.0f), wallCapMat).GetComponent<Renderer>(),
                Box("F1_SouthBase_L", pavilion, new Vector3(-4.10f, yBase + 0.33f, -4.65f), new Vector3(5.8f, 0.5f, 0.3f), wallCapMat).GetComponent<Renderer>(),
                Box("F1_SouthBase_R", pavilion, new Vector3(4.10f, yBase + 0.33f, -4.65f), new Vector3(5.8f, 0.5f, 0.3f), wallCapMat).GetComponent<Renderer>()
            };

            Transform upperHolder = new GameObject("Floor1_UpperWalls").transform;
            upperHolder.SetParent(pavilion, false);
            upperHolder.localPosition = new Vector3(0f, yBase + 0.08f, 0f);

            Renderer[] northU = BuildWindowedWall("F1_NorthUpper", upperHolder, new Vector3(0f, 0f, 4.65f), true, 14.0f, 4.2f, wallPlasterMat, wallCapMat);
            Renderer[] eastU = BuildWindowedWall("F1_EastUpper", upperHolder, new Vector3(6.85f, 0f, 0f), false, 9.0f, 3.4f, wallPlasterMat, wallCapMat);
            Renderer[] westU = BuildWindowedWall("F1_WestUpper", upperHolder, new Vector3(-6.85f, 0f, 0f), false, 9.0f, 3.4f, wallPlasterMat, wallCapMat);
            Renderer[] southU = new[]
            {
                Box("F1_SouthUpper_L", upperHolder, new Vector3(-4.35f, 1.9f, -4.65f), new Vector3(5.3f, 2.8f, 0.3f), wallPlasterMat).GetComponent<Renderer>(),
                Box("F1_SouthUpper_R", upperHolder, new Vector3(4.35f, 1.9f, -4.65f), new Vector3(5.3f, 2.8f, 0.3f), wallPlasterMat).GetComponent<Renderer>(),
                Box("F1_SouthUpper_Lintel", upperHolder, new Vector3(0f, 2.85f, -4.65f), new Vector3(3.4f, 0.9f, 0.3f), wallPlasterMat).GetComponent<Renderer>()
            };

            Renderer shelf = Box("Floor1_ScriptureShelf", pavilion, new Vector3(-4.65f, yBase + 1.05f, 3.85f), new Vector3(2.4f, 2.0f, 0.65f), cabinetMat).GetComponent<Renderer>();
            Renderer desk = Box("Floor1_StudyDesk", pavilion, new Vector3(-2.15f, yBase + 0.45f, 0.2f), new Vector3(1.9f, 0.78f, 1.0f), deskMat).GetComponent<Renderer>();
            Renderer mat = Box("Floor1_MeditationMat", pavilion, new Vector3(0.45f, yBase + 0.12f, -0.35f), new Vector3(1.4f, 0.08f, 1.4f), matCushionMat).GetComponent<Renderer>();

            var lanternRoot = new GameObject("Floor1_Lantern").transform;
            lanternRoot.SetParent(pavilion, false);
            lanternRoot.localPosition = new Vector3(-1.35f, yBase + 1.05f, 0.1f);
            var lCap = Box("LanternCap", lanternRoot, new Vector3(0f, 0.18f, 0f), new Vector3(0.32f, 0.05f, 0.32f), wallCapMat);
            Object.DestroyImmediate(lCap.GetComponent<Collider>());
            var lBase = Box("LanternBase", lanternRoot, new Vector3(0f, -0.18f, 0f), new Vector3(0.30f, 0.05f, 0.30f), wallCapMat);
            Object.DestroyImmediate(lBase.GetComponent<Collider>());
            var lCore = Box("LanternCore", lanternRoot, Vector3.zero, new Vector3(0.24f, 0.31f, 0.24f), lanternPaperMat);
            Object.DestroyImmediate(lCore.GetComponent<Collider>());
            Renderer lanternRen = lCore.GetComponent<Renderer>();
            Light lanternLight = lanternRoot.gameObject.AddComponent<Light>();
            lanternLight.type = LightType.Point;
            lanternLight.color = new Color(1.0f, 0.78f, 0.44f);
            lanternLight.range = 8.0f;
            lanternLight.intensity = 0.5f;
            lanternLight.shadows = LightShadows.None;

            var f1WinGo = new GameObject("F1_WindowSpotLight");
            f1WinGo.transform.SetParent(pavilion, false);
            f1WinGo.transform.localPosition = new Vector3(0f, yBase + 3.1f, 5.4f);
            f1WinGo.transform.LookAt(pavilion.TransformPoint(new Vector3(0f, yBase + 0.15f, 0.3f)));
            Light f1WinSpot = f1WinGo.AddComponent<Light>();
            f1WinSpot.type = LightType.Spot;
            f1WinSpot.innerSpotAngle = 36f;
            f1WinSpot.spotAngle = 66f;
            f1WinSpot.range = 14f;
            f1WinSpot.color = new Color(1.0f, 0.90f, 0.68f);
            f1WinSpot.intensity = 1.5f;
            f1WinSpot.shadows = LightShadows.Soft;

            Renderer roofLow = Box("Roof_Eaves", pavilion, new Vector3(0f, 6.90f, 0f), new Vector3(15.8f, 0.35f, 11.4f), roofMat).GetComponent<Renderer>();
            Renderer roofMid = Box("Roof_Tier2", pavilion, new Vector3(0f, 7.50f, 0f), new Vector3(12.4f, 0.85f, 8.8f), roofMat).GetComponent<Renderer>();
            Renderer roofRidge = Box("Roof_Ridge", pavilion, new Vector3(0f, 8.10f, 0f), new Vector3(9.4f, 0.4f, 1.0f), wallCapMat).GetComponent<Renderer>();

            FloorLevelData f1 = new FloorLevelData
            {
                floorSlabRenderers = new[] { slabMain, slabLand },
                baseWallRenderers = baseWalls,
                furnitureRenderers = new[] { stairRail, shelf, desk, mat, lanternRen, lCap.GetComponent<Renderer>(), lBase.GetComponent<Renderer>() },
                southUpperWallRenderers = southU,
                northUpperWallRenderers = northU,
                eastUpperWallRenderers = eastU,
                westUpperWallRenderers = westU
            };
            return (f1, new[] { roofLow, roofMid, roofRidge }, lanternLight, f1WinSpot);
        }

        private static void BuildEastStaircase(Transform pavilion, Material stepMat, Material railMat)
        {
            Transform grp = new GameObject("EastStaircase").transform;
            grp.SetParent(pavilion, false);
            const int steps = 14;
            const float x = 5.85f;
            const float zStart = -2.8f;
            const float zEnd = 2.8f;
            const float yStart = 0.08f;
            const float yEnd = 3.43f;
            for (int i = 0; i < steps; i++)
            {
                float t = (i + 0.5f) / steps;
                GameObject s = Box($"Step_{i}", grp, new Vector3(x, Mathf.Lerp(yStart, yEnd, t), Mathf.Lerp(zStart, zEnd, t)), new Vector3(1.3f, 0.24f, 0.44f), stepMat);
                Object.DestroyImmediate(s.GetComponent<Collider>());
            }
            // Single smooth invisible ramp collider so CharacterController walks smoothly up & down.
            GameObject ramp = new GameObject("Stairs_WalkRamp");
            ramp.transform.SetParent(grp, false);
            float dz = zEnd - zStart; float dy = yEnd - yStart;
            float length = Mathf.Sqrt(dz * dz + dy * dy);
            float slopeDeg = Mathf.Atan2(dy, dz) * Mathf.Rad2Deg;
            ramp.transform.localPosition = new Vector3(x, (yStart + yEnd) * 0.5f - 0.05f, (zStart + zEnd) * 0.5f);
            ramp.transform.localRotation = Quaternion.Euler(-slopeDeg, 0f, 0f);
            BoxCollider bc = ramp.AddComponent<BoxCollider>();
            bc.size = new Vector3(1.35f, 0.14f, length + 0.5f);
            Box("StairRail_East", grp, new Vector3(5.10f, (yStart + yEnd) * 0.5f + 0.45f, (zStart + zEnd) * 0.5f), new Vector3(0.08f, 0.08f, length), railMat).transform.localRotation = Quaternion.Euler(-slopeDeg, 0f, 0f);
        }

        private static Renderer[] BuildWindowedWall(string prefix, Transform parent, Vector3 center, bool alongX, float totalLen, float winLen, Material wallMat, Material frameMat)
        {
            float sideLen = (totalLen - winLen) * 0.5f;
            float sideOff = winLen * 0.5f + sideLen * 0.5f;
            Vector3 P(float a, float y) => alongX ? center + new Vector3(a, y, 0f) : center + new Vector3(0f, y, a);
            Vector3 S(float l, float h, float t) => alongX ? new Vector3(l, h, t) : new Vector3(t, h, l);
            return new[]
            {
                Box(prefix + "_L", parent, P(-sideOff, 1.9f), S(sideLen, 2.8f, 0.3f), wallMat).GetComponent<Renderer>(),
                Box(prefix + "_R", parent, P(sideOff, 1.9f), S(sideLen, 2.8f, 0.3f), wallMat).GetComponent<Renderer>(),
                Box(prefix + "_Sill", parent, P(0f, 0.85f), S(winLen, 0.7f, 0.3f), wallMat).GetComponent<Renderer>(),
                Box(prefix + "_Lintel", parent, P(0f, 2.95f), S(winLen, 0.7f, 0.3f), wallMat).GetComponent<Renderer>(),
                Box(prefix + "_MullionV1", parent, P(-winLen * 0.22f, 1.9f), S(0.11f, 1.4f, 0.14f), frameMat).GetComponent<Renderer>(),
                Box(prefix + "_MullionV2", parent, P(winLen * 0.22f, 1.9f), S(0.11f, 1.4f, 0.14f), frameMat).GetComponent<Renderer>(),
                Box(prefix + "_MullionH", parent, P(0f, 1.92f), S(winLen, 0.11f, 0.14f), frameMat).GetComponent<Renderer>()
            };
        }

        private static GameObject Box(string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }
    }
}
