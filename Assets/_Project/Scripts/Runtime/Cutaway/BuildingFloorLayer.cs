using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Xianxia.Runtime
{
    [Serializable]
    public struct FloorLevelData
    {
        public Renderer[] floorSlabRenderers;
        public Renderer[] baseWallRenderers;
        public Renderer[] furnitureRenderers;
        public Renderer[] southUpperWallRenderers;
        public Renderer[] northUpperWallRenderers;
        public Renderer[] eastUpperWallRenderers;
        public Renderer[] westUpperWallRenderers;
    }

    /// <summary>
    /// Height-aware multi-floor cutaway controller.
    /// Walking on Floor 0 hides Roof + all of Floor 1 to ShadowsOnly; ascending to Floor 1 reveals Floor 1.
    /// </summary>
    public sealed class BuildingFloorLayer : MonoBehaviour
    {
        public Renderer[] roofRenderers = new Renderer[0];
        public FloorLevelData[] floors = new FloorLevelData[0];

        [Range(0f, 0.8f)]
        public float wallCullDotThreshold = 0.18f;
        public bool fixedSouthCutaway = true;

        private bool _wasInside;

        public void ApplyCutaway(bool isPlayerInside, int playerFloorLevel, Vector3 cameraForwardXZ)
        {
            if (!isPlayerInside)
            {
                if (_wasInside)
                {
                    RestoreAll();
                    _wasInside = false;
                }
                return;
            }

            _wasInside = true;
            SetMode(roofRenderers, ShadowCastingMode.ShadowsOnly);
            Vector3 toCam = -cameraForwardXZ; toCam.y = 0f;
            if (toCam.sqrMagnitude > 1e-4f) toCam.Normalize();

            for (int f = 0; f < floors.Length; f++)
            {
                FloorLevelData data = floors[f];
                if (f > playerFloorLevel)
                {
                    SetMode(data.floorSlabRenderers, ShadowCastingMode.ShadowsOnly);
                    SetMode(data.baseWallRenderers, ShadowCastingMode.ShadowsOnly);
                    SetMode(data.furnitureRenderers, ShadowCastingMode.ShadowsOnly);
                    SetMode(data.southUpperWallRenderers, ShadowCastingMode.ShadowsOnly);
                    SetMode(data.northUpperWallRenderers, ShadowCastingMode.ShadowsOnly);
                    SetMode(data.eastUpperWallRenderers, ShadowCastingMode.ShadowsOnly);
                    SetMode(data.westUpperWallRenderers, ShadowCastingMode.ShadowsOnly);
                    continue;
                }

                SetMode(data.floorSlabRenderers, ShadowCastingMode.On);
                SetMode(data.baseWallRenderers, ShadowCastingMode.On);
                SetMode(data.furnitureRenderers, ShadowCastingMode.On);

                if (fixedSouthCutaway)
                {
                    SetMode(data.southUpperWallRenderers, ShadowCastingMode.ShadowsOnly);
                    SetMode(data.northUpperWallRenderers, ShadowCastingMode.On);
                    SetMode(data.eastUpperWallRenderers, ShadowCastingMode.On);
                    SetMode(data.westUpperWallRenderers, ShadowCastingMode.On);
                }
                else
                {
                    ApplyWallBucket(data.southUpperWallRenderers, -transform.forward, toCam);
                    ApplyWallBucket(data.northUpperWallRenderers, transform.forward, toCam);
                    ApplyWallBucket(data.eastUpperWallRenderers, transform.right, toCam);
                    ApplyWallBucket(data.westUpperWallRenderers, -transform.right, toCam);
                }
            }
        }

        private void ApplyWallBucket(Renderer[] bucket, Vector3 outwardNormal, Vector3 toCameraXZ)
        {
            outwardNormal.y = 0f;
            bool facing = Vector3.Dot(outwardNormal.normalized, toCameraXZ) > wallCullDotThreshold;
            SetMode(bucket, facing ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On);
        }

        public void RestoreAll()
        {
            SetMode(roofRenderers, ShadowCastingMode.On);
            for (int f = 0; f < floors.Length; f++)
            {
                SetMode(floors[f].floorSlabRenderers, ShadowCastingMode.On);
                SetMode(floors[f].baseWallRenderers, ShadowCastingMode.On);
                SetMode(floors[f].furnitureRenderers, ShadowCastingMode.On);
                SetMode(floors[f].southUpperWallRenderers, ShadowCastingMode.On);
                SetMode(floors[f].northUpperWallRenderers, ShadowCastingMode.On);
                SetMode(floors[f].eastUpperWallRenderers, ShadowCastingMode.On);
                SetMode(floors[f].westUpperWallRenderers, ShadowCastingMode.On);
            }
        }

        private static void SetMode(Renderer[] renderers, ShadowCastingMode mode)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null && renderers[i].shadowCastingMode != mode)
                    renderers[i].shadowCastingMode = mode;
        }
    }
}
