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
                        fov = 64f, pitchDegrees = 12f, minPitchDegrees = -20f, maxPitchDegrees = 55f,
                        frustumHeight = 9.5f, minFrustumHeight = 5.0f, maxFrustumHeight = 20.0f,
                        nearClipPlane = 0.35f, shoulderOffsetRight = 0f,
                        yawSnapEnabled = false, allowFreeOrbit = true,
                        targetYawDegrees = 0f, positionSmoothTime = 0.12f, fovSmoothTime = 0.32f,
                        focusOffset = new Vector3(0f, 1.1f, 0f)
                    };
                case SpatialCameraMode.Indoor:
                    return new CameraModeSettings
                    {
                        fov = 24f, pitchDegrees = 48f, minPitchDegrees = 30f, maxPitchDegrees = 65f,
                        frustumHeight = 7.4f, minFrustumHeight = 4.8f, maxFrustumHeight = 11.5f,
                        nearClipPlane = 1.2f, shoulderOffsetRight = 0f,
                        yawSnapEnabled = false, allowFreeOrbit = true,
                        targetYawDegrees = 0f, positionSmoothTime = 0.16f, fovSmoothTime = 0.28f,
                        focusOffset = new Vector3(0f, 0.65f, 0f)
                    };
                case SpatialCameraMode.BenchFocus:
                    return new CameraModeSettings
                    {
                        fov = 21f, pitchDegrees = 44f, minPitchDegrees = 25f, maxPitchDegrees = 62f,
                        frustumHeight = 3.8f, minFrustumHeight = 2.8f, maxFrustumHeight = 6.0f,
                        nearClipPlane = 0.5f, shoulderOffsetRight = 0f,
                        yawSnapEnabled = false, allowFreeOrbit = true,
                        targetYawDegrees = 0f, positionSmoothTime = 0.18f, fovSmoothTime = 0.26f,
                        focusOffset = new Vector3(0f, 0.85f, 0f)
                    };
                default:
                    return new CameraModeSettings
                    {
                        fov = 52f, pitchDegrees = 14f, minPitchDegrees = -12f, maxPitchDegrees = 52f,
                        frustumHeight = 4.4f, minFrustumHeight = 2.6f, maxFrustumHeight = 9.5f,
                        nearClipPlane = 0.2f, shoulderOffsetRight = 0.32f,
                        yawSnapEnabled = false, allowFreeOrbit = true,
                        targetYawDegrees = 0f, positionSmoothTime = 0.09f, fovSmoothTime = 0.24f,
                        focusOffset = new Vector3(0f, 1.38f, 0f)
                    };
            }
        }
    }
}
