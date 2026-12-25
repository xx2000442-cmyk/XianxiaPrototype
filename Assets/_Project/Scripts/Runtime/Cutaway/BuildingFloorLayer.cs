using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Xianxia.Runtime
{
    public enum CutawayStyle
    {
        CircularAperture = 0,
        FullDiorama = 1
    }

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
    /// Default CircularAperture mode keeps building exterior intact outside the circular window
    /// while cleanly cutting roof/upper floors/front wall inside the player-centered circle.
    /// </summary>
    public sealed class BuildingFloorLayer : MonoBehaviour
    {
        private static readonly int BuildingCutMaskId = Shader.PropertyToID("_BuildingCutMask");

        public Renderer[] roofRenderers = new Renderer[0];
        public FloorLevelData[] floors = new FloorLevelData[0];

        public CutawayStyle cutawayStyle = CutawayStyle.CircularAperture;
        [Range(0f, 0.8f)]
        public float wallCullDotThreshold = 0.18f;
        public bool fixedSouthCutaway = true;

        private bool _wasInside;
        private int _lastCutFloor;
        private MaterialPropertyBlock _cutMpb;

        public void ApplyCutaway(bool isPlayerInside, int playerFloorLevel, Vector3 cameraForwardXZ, float keepMaskWeight = 0f)
        {
            if (cutawayStyle == CutawayStyle.CircularAperture)
            {
                if (!isPlayerInside && keepMaskWeight <= 0.001f)
                {
                    if (_wasInside) { RestoreAll(); _wasInside = false; }
                    return;
                }
                _wasInside = true;
                if (isPlayerInside) _lastCutFloor = playerFloorLevel;
                ApplyCircularMask(_lastCutFloor, cameraForwardXZ);
                return;
            }

            if (!isPlayerInside)
            {
                if (_wasInside) { RestoreAll(); _wasInside = false; }
                return;
            }

            _wasInside = true;
            SetShadowMode(roofRenderers, ShadowCastingMode.ShadowsOnly);
            Vector3 toCam = GetToCameraXZ(cameraForwardXZ);
            for (int f = 0; f < floors.Length; f++)
            {
                FloorLevelData d = floors[f];
                if (f > playerFloorLevel)
                {
                    SetAllFloorShadowModes(d, ShadowCastingMode.ShadowsOnly);
                    continue;
                }
                SetShadowMode(d.floorSlabRenderers, ShadowCastingMode.On);
                SetShadowMode(d.baseWallRenderers, ShadowCastingMode.On);
                SetShadowMode(d.furnitureRenderers, ShadowCastingMode.On);
                if (fixedSouthCutaway)
                {
                    SetShadowMode(d.southUpperWallRenderers, ShadowCastingMode.ShadowsOnly);
                    SetShadowMode(d.northUpperWallRenderers, ShadowCastingMode.On);
                    SetShadowMode(d.eastUpperWallRenderers, ShadowCastingMode.On);
                    SetShadowMode(d.westUpperWallRenderers, ShadowCastingMode.On);
                }
                else
                {
                    SetShadowMode(d.southUpperWallRenderers, IsFacing(-transform.forward, toCam) ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On);
                    SetShadowMode(d.northUpperWallRenderers, IsFacing(transform.forward, toCam) ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On);
                    SetShadowMode(d.eastUpperWallRenderers, IsFacing(transform.right, toCam) ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On);
                    SetShadowMode(d.westUpperWallRenderers, IsFacing(-transform.right, toCam) ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On);
                }
            }
        }

        private void ApplyCircularMask(int activeFloor, Vector3 cameraForwardXZ)
        {
            SetCutMask(roofRenderers, true);
            Vector3 toCam = GetToCameraXZ(cameraForwardXZ);

            for (int f = 0; f < floors.Length; f++)
            {
                FloorLevelData d = floors[f];
                if (f > activeFloor)
                {
                    SetCutMask(d.floorSlabRenderers, true);
                    SetCutMask(d.baseWallRenderers, true);
                    SetCutMask(d.furnitureRenderers, true);
                    SetCutMask(d.southUpperWallRenderers, true);
                    SetCutMask(d.northUpperWallRenderers, true);
                    SetCutMask(d.eastUpperWallRenderers, true);
                    SetCutMask(d.westUpperWallRenderers, true);
                    continue;
                }

                SetCutMask(d.floorSlabRenderers, false);
                SetCutMask(d.baseWallRenderers, false);
                SetCutMask(d.furnitureRenderers, false);

                if (fixedSouthCutaway)
                {
                    SetCutMask(d.southUpperWallRenderers, true);
                    SetCutMask(d.northUpperWallRenderers, false);
                    SetCutMask(d.eastUpperWallRenderers, false);
                    SetCutMask(d.westUpperWallRenderers, false);
                }
                else
                {
                    SetCutMask(d.southUpperWallRenderers, IsFacing(-transform.forward, toCam));
                    SetCutMask(d.northUpperWallRenderers, IsFacing(transform.forward, toCam));
                    SetCutMask(d.eastUpperWallRenderers, IsFacing(transform.right, toCam));
                    SetCutMask(d.westUpperWallRenderers, IsFacing(-transform.right, toCam));
                }
            }
        }

        public void RestoreAll()
        {
            SetCutMask(roofRenderers, false);
            for (int f = 0; f < floors.Length; f++)
            {
                FloorLevelData d = floors[f];
                SetCutMask(d.floorSlabRenderers, false);
                SetCutMask(d.baseWallRenderers, false);
                SetCutMask(d.furnitureRenderers, false);
                SetCutMask(d.southUpperWallRenderers, false);
                SetCutMask(d.northUpperWallRenderers, false);
                SetCutMask(d.eastUpperWallRenderers, false);
                SetCutMask(d.westUpperWallRenderers, false);
            }
        }

        private Vector3 GetToCameraXZ(Vector3 cameraForwardXZ)
        {
            Vector3 toCam = -cameraForwardXZ;
            toCam.y = 0f;
            return toCam.sqrMagnitude > 1e-4f ? toCam.normalized : -Vector3.forward;
        }

        private bool IsFacing(Vector3 outwardNormal, Vector3 toCameraXZ)
        {
            outwardNormal.y = 0f;
            return Vector3.Dot(outwardNormal.normalized, toCameraXZ) > wallCullDotThreshold;
        }

        private void SetCutMask(Renderer[] renderers, bool cuttable)
        {
            if (renderers == null) return;
            if (cuttable && _cutMpb == null) _cutMpb = new MaterialPropertyBlock();
            if (cuttable) _cutMpb.SetFloat(BuildingCutMaskId, 1f);

            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
                    r.shadowCastingMode = ShadowCastingMode.On;
                r.SetPropertyBlock(cuttable ? _cutMpb : null);
            }
        }

        private static void SetAllFloorShadowModes(FloorLevelData d, ShadowCastingMode mode)
        {
            SetShadowMode(d.floorSlabRenderers, mode);
            SetShadowMode(d.baseWallRenderers, mode);
            SetShadowMode(d.furnitureRenderers, mode);
            SetShadowMode(d.southUpperWallRenderers, mode);
            SetShadowMode(d.northUpperWallRenderers, mode);
            SetShadowMode(d.eastUpperWallRenderers, mode);
            SetShadowMode(d.westUpperWallRenderers, mode);
        }

        private static void SetShadowMode(Renderer[] renderers, ShadowCastingMode mode)
        {
            if (renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null && renderers[i].shadowCastingMode != mode)
                    renderers[i].shadowCastingMode = mode;
        }
    }
}
