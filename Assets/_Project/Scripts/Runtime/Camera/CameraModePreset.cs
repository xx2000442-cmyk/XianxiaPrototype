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
                        fov = 62f, pitchDegrees = 26f, minPitchDegrees = 5f, maxPitchDegrees = 65f,
                        frustumHeight = 19.0f, minFrustumHeight = 8.0f, maxFrustumHeight = 28.0f,
                        nearClipPlane = 0.5f, yawSnapEnabled = false, allowFreeOrbit = true,
                        targetYawDegrees = 0f, positionSmoothTime = 0.16f, fovSmoothTime = 0.35f,
                        focusOffset = new Vector3(0f, 0.8f, 0f)
                    };
                case SpatialCameraMode.Indoor:
                    return new CameraModeSettings
                    {
                        fov = 26f, pitchDegrees = 46f, minPitchDegrees = 26f, maxPitchDegrees = 66f,
                        frustumHeight = 9.0f, minFrustumHeight = 5.5f, maxFrustumHeight = 13.5f,
                        nearClipPlane = 1.4f, yawSnapEnabled = false, allowFreeOrbit = true,
                        targetYawDegrees = 0f, positionSmoothTime = 0.18f, fovSmoothTime = 0.28f,
                        focusOffset = new Vector3(0f, 0.7f, 0f)
                    };
                case SpatialCameraMode.BenchFocus:
                    return new CameraModeSettings
                    {
                        fov = 22f, pitchDegrees = 44f, minPitchDegrees = 25f, maxPitchDegrees = 62f,
                        frustumHeight = 4.2f, minFrustumHeight = 3.2f, maxFrustumHeight = 6.5f,
                        nearClipPlane = 0.5f, yawSnapEnabled = false, allowFreeOrbit = true,
                        targetYawDegrees = 0f, positionSmoothTime = 0.20f, fovSmoothTime = 0.26f,
                        focusOffset = new Vector3(0f, 0.9f, 0f)
                    };
                default:
                    return new CameraModeSettings
                    {
                        fov = 55f, pitchDegrees = 35f, minPitchDegrees = 14f, maxPitchDegrees = 68f,
                        frustumHeight = 11.0f, minFrustumHeight = 5.0f, maxFrustumHeight = 18.0f,
                        nearClipPlane = 0.3f, yawSnapEnabled = false, allowFreeOrbit = true,
                        targetYawDegrees = 0f, positionSmoothTime = 0.14f, fovSmoothTime = 0.26f,
                        focusOffset = new Vector3(0f, 1.0f, 0f)
                    };
            }
        }
    }
}
