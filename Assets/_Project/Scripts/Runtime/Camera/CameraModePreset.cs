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
        public float frustumHeight;
        public float nearClipPlane;
        public bool yawSnapEnabled;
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
                        fov = 62f, pitchDegrees = 28f, frustumHeight = 20f, nearClipPlane = 0.5f,
                        yawSnapEnabled = false, targetYawDegrees = 0f,
                        positionSmoothTime = 0.16f, fovSmoothTime = 0.35f,
                        focusOffset = new Vector3(0f, 0.8f, 0f)
                    };
                case SpatialCameraMode.Indoor:
                    return new CameraModeSettings
                    {
                        fov = 25f, pitchDegrees = 52f, frustumHeight = 9.0f, nearClipPlane = 2.0f,
                        yawSnapEnabled = true, targetYawDegrees = 0f,
                        positionSmoothTime = 0.18f, fovSmoothTime = 0.30f,
                        focusOffset = new Vector3(0f, 0.7f, 0f)
                    };
                case SpatialCameraMode.BenchFocus:
                    return new CameraModeSettings
                    {
                        fov = 22f, pitchDegrees = 48f, frustumHeight = 4.2f, nearClipPlane = 0.5f,
                        yawSnapEnabled = true, targetYawDegrees = 0f,
                        positionSmoothTime = 0.20f, fovSmoothTime = 0.28f,
                        focusOffset = new Vector3(0f, 0.9f, 0f)
                    };
                default:
                    return new CameraModeSettings
                    {
                        fov = 55f, pitchDegrees = 38f, frustumHeight = 11.5f, nearClipPlane = 0.3f,
                        yawSnapEnabled = false, targetYawDegrees = 0f,
                        positionSmoothTime = 0.14f, fovSmoothTime = 0.28f,
                        focusOffset = new Vector3(0f, 1.0f, 0f)
                    };
            }
        }
    }
}
