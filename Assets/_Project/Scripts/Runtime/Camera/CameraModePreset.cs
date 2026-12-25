using System;
using UnityEngine;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    [Serializable]
    public struct CameraModeSettings
    {
        public float fov;
        public float pitchDegrees;
        public float minPitchDegrees;
        public float maxPitchDegrees;
        public float frustumHeight;
        public float minFrustumHeight;
        public float maxFrustumHeight;
        public float nearClipPlane;
        public float shoulderOffsetRight;
        public bool yawSnapEnabled;
        public bool allowFreeOrbit;
        public float targetYawDegrees;
        public float positionSmoothTime;
        public float fovSmoothTime;
        public Vector3 focusOffset;

        public float ComputeDollyDistance()
        {
            float halfFovRad = Mathf.Max(5f, fov) * 0.5f * Mathf.Deg2Rad;
            return frustumHeight / (2f * Mathf.Tan(halfFovRad));
        }

        public static CameraModeSettings CreateDefault(SpatialCameraMode mode)
        {
            switch (mode)
            {
                case SpatialCameraMode.Flight:
                    return new CameraModeSettings
                    {
                        fov = 62f, pitchDegrees = 14f, minPitchDegrees = -20f, maxPitchDegrees = 55f,
                        frustumHeight = 8.4f, minFrustumHeight = 5.0f, maxFrustumHeight = 20.0f,
                        nearClipPlane = 0.35f, shoulderOffsetRight = 0f,
                        yawSnapEnabled = false, allowFreeOrbit = true,
                        targetYawDegrees = 0f, positionSmoothTime = 0.12f, fovSmoothTime = 0.32f,
                        focusOffset = new Vector3(0f, 1.05f, 0f)
                    };
                case SpatialCameraMode.Indoor:
                    return new CameraModeSettings
                    {
                        fov = 16f, pitchDegrees = 58f, minPitchDegrees = 52f, maxPitchDegrees = 64f,
                        frustumHeight = 11.8f, minFrustumHeight = 6.5f, maxFrustumHeight = 18.0f,
                        nearClipPlane = 8.0f, shoulderOffsetRight = 0f,
                        yawSnapEnabled = true, allowFreeOrbit = false,
                        targetYawDegrees = 0f, positionSmoothTime = 0.16f, fovSmoothTime = 0.28f,
                        focusOffset = new Vector3(0f, 0.35f, 0.25f)
                    };
                case SpatialCameraMode.BenchFocus:
                    return new CameraModeSettings
                    {
                        fov = 16f, pitchDegrees = 55f, minPitchDegrees = 50f, maxPitchDegrees = 62f,
                        frustumHeight = 4.2f, minFrustumHeight = 3.0f, maxFrustumHeight = 6.5f,
                        nearClipPlane = 6.0f, shoulderOffsetRight = 0f,
                        yawSnapEnabled = true, allowFreeOrbit = false,
                        targetYawDegrees = 0f, positionSmoothTime = 0.18f, fovSmoothTime = 0.26f,
                        focusOffset = new Vector3(0f, 0.8f, 0f)
                    };
                default:
                    return new CameraModeSettings
                    {
                        fov = 52f, pitchDegrees = 18f, minPitchDegrees = -12f, maxPitchDegrees = 52f,
                        frustumHeight = 5.4f, minFrustumHeight = 2.6f, maxFrustumHeight = 9.5f,
                        nearClipPlane = 0.2f, shoulderOffsetRight = 0.32f,
                        yawSnapEnabled = false, allowFreeOrbit = true,
                        targetYawDegrees = 0f, positionSmoothTime = 0.09f, fovSmoothTime = 0.24f,
                        focusOffset = new Vector3(0f, 1.32f, 0f)
                    };
            }
        }
    }
}
