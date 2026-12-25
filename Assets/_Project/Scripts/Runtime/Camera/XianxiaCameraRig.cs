using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Full-perspective Dolly-Zoom camera rig transitioning seamlessly between Outdoor, Flight, Indoor and BenchFocus.
    /// Avoids perspective-to-orthographic matrix interpolation artifacts in URP.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class XianxiaCameraRig : MonoBehaviour
    {
        private static readonly int IndoorExteriorDimId = Shader.PropertyToID("_IndoorExteriorDim");

        [Header("Targets")]
        public Transform followTarget;
        public Transform activeFocusTarget;

        [Header("Mode Presets")]
        public CameraModeSettings outdoorPreset = CameraModeSettings.CreateDefault(SpatialCameraMode.Outdoor);
        public CameraModeSettings flightPreset = CameraModeSettings.CreateDefault(SpatialCameraMode.Flight);
        public CameraModeSettings indoorPreset = CameraModeSettings.CreateDefault(SpatialCameraMode.Indoor);
        public CameraModeSettings benchFocusPreset = CameraModeSettings.CreateDefault(SpatialCameraMode.BenchFocus);

        [Header("URP Volume Blending")]
        public Volume outdoorVolume;
        public Volume indoorVolume;
        public Volume flightVolume;
        public float volumeBlendSpeed = 4.0f;

        [Header("Orbit Controls (Outdoor / Flight)")]
        public float yawRotateSpeed = 95f;
        public float mouseYawSensitivity = 0.22f;

        private Camera _camera;
        private SpatialCameraMode _currentMode = SpatialCameraMode.Outdoor;
        private Vector3 _smoothedFocusPos;
        private Vector3 _focusVelocity;
        private float _currentFov;
        private float _fovVelocity;
        private float _currentPitch;
        private float _pitchVelocity;
        private float _currentFrustumHeight;
        private float _heightVelocity;
        private float _currentYaw;
        private float _freeYaw;
        private float _yawVelocity;
        private float _currentNearClip;
        private float _indoorDimWeight;
        private bool _initialized;

        public SpatialCameraMode CurrentMode => _currentMode;
        public Vector3 CameraForwardXZ
        {
            get
            {
                Vector3 fwd = transform.forward;
                fwd.y = 0f;
                return fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
            }
        }

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _camera.orthographic = false;
            ApplyInstantPreset(GetPreset(_currentMode));
        }

        public void SetMode(SpatialCameraMode mode, Transform optionalFocusTarget = null)
        {
            _currentMode = mode;
            if (mode == SpatialCameraMode.BenchFocus && optionalFocusTarget != null)
            {
                activeFocusTarget = optionalFocusTarget;
            }
            else if (mode != SpatialCameraMode.BenchFocus)
            {
                activeFocusTarget = null;
            }
        }

        public void OnFloatingOriginShift(Vector3 shiftDelta)
        {
            _smoothedFocusPos += shiftDelta;
            transform.position += shiftDelta;
        }
        private void LateUpdate()
        {
            Transform anchor = (_currentMode == SpatialCameraMode.BenchFocus && activeFocusTarget != null)
                ? activeFocusTarget
                : followTarget;
            if (anchor == null)
            {
                return;
            }

            CameraModeSettings target = GetPreset(_currentMode);
            if (!target.yawSnapEnabled)
            {
                HandleOrbitInput(Time.deltaTime);
            }

            Vector3 desiredFocus = anchor.position + target.focusOffset;
            if (!_initialized)
            {
                _smoothedFocusPos = desiredFocus;
                _initialized = true;
            }
            else
            {
                _smoothedFocusPos = Vector3.SmoothDamp(
                    _smoothedFocusPos, desiredFocus, ref _focusVelocity, target.positionSmoothTime);
            }

            _currentFov = Mathf.SmoothDamp(_currentFov, target.fov, ref _fovVelocity, target.fovSmoothTime);
            _currentPitch = Mathf.SmoothDamp(_currentPitch, target.pitchDegrees, ref _pitchVelocity, target.fovSmoothTime);
            _currentFrustumHeight = Mathf.SmoothDamp(
                _currentFrustumHeight, target.frustumHeight, ref _heightVelocity, target.fovSmoothTime);
            _currentNearClip = Mathf.Lerp(_currentNearClip, target.nearClipPlane, Time.deltaTime * 6f);

            float targetYaw = target.yawSnapEnabled ? target.targetYawDegrees : _freeYaw;
            _currentYaw = Mathf.SmoothDampAngle(_currentYaw, targetYaw, ref _yawVelocity, 0.28f);

            float halfFovRad = Mathf.Max(5f, _currentFov) * 0.5f * Mathf.Deg2Rad;
            float distance = _currentFrustumHeight / (2f * Mathf.Tan(halfFovRad));

            Quaternion rot = Quaternion.Euler(_currentPitch, _currentYaw, 0f);
            transform.position = _smoothedFocusPos + rot * (Vector3.back * distance);
            transform.rotation = rot;

            _camera.fieldOfView = _currentFov;
            _camera.nearClipPlane = Mathf.Max(0.1f, _currentNearClip);

            UpdateVolumes(Time.deltaTime);
        }

        private void HandleOrbitInput(float dt)
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.qKey.isPressed) _freeYaw += yawRotateSpeed * dt;
                if (kb.eKey.isPressed) _freeYaw -= yawRotateSpeed * dt;
            }

            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.isPressed)
            {
                _freeYaw += mouse.delta.ReadValue().x * mouseYawSensitivity;
            }
        }

        private void UpdateVolumes(float dt)
        {
            bool isIndoor = _currentMode == SpatialCameraMode.Indoor || _currentMode == SpatialCameraMode.BenchFocus;
            bool isFlight = _currentMode == SpatialCameraMode.Flight;
            float step = dt * volumeBlendSpeed;

            if (outdoorVolume != null)
                outdoorVolume.weight = Mathf.MoveTowards(outdoorVolume.weight, (!isIndoor && !isFlight) ? 1f : 0f, step);
            if (indoorVolume != null)
                indoorVolume.weight = Mathf.MoveTowards(indoorVolume.weight, isIndoor ? 1f : 0f, step);
            if (flightVolume != null)
                flightVolume.weight = Mathf.MoveTowards(flightVolume.weight, isFlight ? 1f : 0f, step);

            _indoorDimWeight = Mathf.MoveTowards(_indoorDimWeight, isIndoor ? 1f : 0f, step);
            Shader.SetGlobalFloat(IndoorExteriorDimId, _indoorDimWeight);
        }

        private void ApplyInstantPreset(CameraModeSettings preset)
        {
            _currentFov = preset.fov;
            _currentPitch = preset.pitchDegrees;
            _currentFrustumHeight = preset.frustumHeight;
            _currentNearClip = preset.nearClipPlane;
            _currentYaw = preset.targetYawDegrees;
            _freeYaw = preset.targetYawDegrees;
            _camera.fieldOfView = _currentFov;
            _camera.nearClipPlane = _currentNearClip;
        }

        private CameraModeSettings GetPreset(SpatialCameraMode mode)
        {
            switch (mode)
            {
                case SpatialCameraMode.Flight: return flightPreset;
                case SpatialCameraMode.Indoor: return indoorPreset;
                case SpatialCameraMode.BenchFocus: return benchFocusPreset;
                default: return outdoorPreset;
            }
        }
    }
}
