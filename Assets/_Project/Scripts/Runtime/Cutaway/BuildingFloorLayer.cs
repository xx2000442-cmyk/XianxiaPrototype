using UnityEngine;
using UnityEngine.Rendering;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Modular building floor cutaway bucket controller.
    /// Switches occluded roofs and camera-facing upper walls to ShadowsOnly so indoor lighting stays sealed.
    /// </summary>
    public sealed class BuildingFloorLayer : MonoBehaviour
    {
        [Header("Floor & Roof Buckets")]
        public Renderer[] roofRenderers = new Renderer[0];
        public Renderer[] upperFloorRenderers = new Renderer[0];
        public Renderer[] upperFurnitureRenderers = new Renderer[0];

        [Header("Directional Upper-Wall Buckets (BaseWall 0..0.5m stays visible)")]
        public Renderer[] southUpperWallRenderers = new Renderer[0];
        public Renderer[] northUpperWallRenderers = new Renderer[0];
        public Renderer[] eastUpperWallRenderers = new Renderer[0];
        public Renderer[] westUpperWallRenderers = new Renderer[0];

        [Range(0f, 0.8f)]
        public float wallCullDotThreshold = 0.18f;
        [Tooltip("Fixed Back-to-the-Dawn 2.5D mode: always hide South upper wall and keep N/E/W framing intact.")]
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
            SetShadowCastingMode(roofRenderers, ShadowCastingMode.ShadowsOnly);
            SetShadowCastingMode(upperFloorRenderers, ShadowCastingMode.ShadowsOnly);
            SetShadowCastingMode(upperFurnitureRenderers, ShadowCastingMode.ShadowsOnly);

            if (fixedSouthCutaway)
            {
                SetShadowCastingMode(southUpperWallRenderers, ShadowCastingMode.ShadowsOnly);
                SetShadowCastingMode(northUpperWallRenderers, ShadowCastingMode.On);
                SetShadowCastingMode(eastUpperWallRenderers, ShadowCastingMode.On);
                SetShadowCastingMode(westUpperWallRenderers, ShadowCastingMode.On);
                return;
            }

            Vector3 toCameraXZ = -cameraForwardXZ;
            toCameraXZ.y = 0f;
            if (toCameraXZ.sqrMagnitude > 1e-4f)
            {
                toCameraXZ.Normalize();
            }

            ApplyWallBucket(southUpperWallRenderers, -transform.forward, toCameraXZ);
            ApplyWallBucket(northUpperWallRenderers, transform.forward, toCameraXZ);
            ApplyWallBucket(eastUpperWallRenderers, transform.right, toCameraXZ);
            ApplyWallBucket(westUpperWallRenderers, -transform.right, toCameraXZ);
        }

        private void ApplyWallBucket(Renderer[] bucket, Vector3 outwardNormal, Vector3 toCameraXZ)
        {
            outwardNormal.y = 0f;
            bool facingCamera = Vector3.Dot(outwardNormal.normalized, toCameraXZ) > wallCullDotThreshold;
            SetShadowCastingMode(bucket, facingCamera ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On);
        }

        public void RestoreAll()
        {
            SetShadowCastingMode(roofRenderers, ShadowCastingMode.On);
            SetShadowCastingMode(upperFloorRenderers, ShadowCastingMode.On);
            SetShadowCastingMode(upperFurnitureRenderers, ShadowCastingMode.On);
            SetShadowCastingMode(southUpperWallRenderers, ShadowCastingMode.On);
            SetShadowCastingMode(northUpperWallRenderers, ShadowCastingMode.On);
            SetShadowCastingMode(eastUpperWallRenderers, ShadowCastingMode.On);
            SetShadowCastingMode(westUpperWallRenderers, ShadowCastingMode.On);
        }

        private static void SetShadowCastingMode(Renderer[] renderers, ShadowCastingMode mode)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && renderers[i].shadowCastingMode != mode)
                {
                    renderers[i].shadowCastingMode = mode;
                }
            }
        }
    }
}
