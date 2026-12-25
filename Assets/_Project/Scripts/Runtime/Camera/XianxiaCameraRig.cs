using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Full-perspective Dolly-Zoom camera rig with Outdoor 1P/3P toggle and 360-degree free orbit in ALL modes.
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

        [Header("Outdoor First-Person")]
        public float firstPersonFov = 68f;
        public float firstPersonEyeHeight = 1.48f;
        public float firstPersonNearClip = 0.08f;
        public float firstPersonMinPitch = -75f;
        public float firstPersonMaxPitch = 80f;

        [Header("URP Volume Blending")]
        public Volume outdoorVolume;
        public Volume indoorVolume;
        public Volume flightVolume;
        public float volumeBlendSpeed = 4.0f;
        public Color indoorVoidColor = new Color(0.024f, 0.027f, 0.036f);

        [Header("Orbit & Zoom Controls")]
        public float yawRotateSpeed = 95f;
        public float mouseYawSensitivity = 0.22f;
        public float mousePitchSensitivity = 0.18f;
        public float scrollZoomSpeed = 1.6f;

        public event Action<bool> OnScrollRequestFirstPerson;

        private Camera _camera;
        private SpatialCameraMode _currentMode = SpatialCameraMode.Outdoor;
        private Vector3 _smoothedFocusPos, _focusVelocity;
        private float _currentFov, _fovVelocity, _currentPitch, _pitchVelocity;
        private float _currentFrustumHeight, _heightVelocity, _currentYaw, _yawVelocity;
        private float _freeYaw, _userPitch, _userFrustumHeight, _fpPitch, _currentNearClip;
        private float _firstPersonBlend, _firstPersonBlendVel, _indoorDimWeight;
        private bool _firstPersonRequested, _initialized;
        private Color _outdoorFogColor;
        private DepthOfField _outdoorDof;

        public SpatialCameraMode CurrentMode => _currentMode;
        public bool IsFirstPersonRequested => _firstPersonRequested;
        public bool IsFirstPersonVisualActive => _firstPersonBlend > 0.65f;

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
            _outdoorFogColor = RenderSettings.fogColor;
            ApplyInstantPreset(GetPreset(_currentMode));
        }

        private void Start()
        {
            if (outdoorVolume != null && outdoorVolume.profile != null)
            {
                outdoorVolume.profile.TryGet(out _outdoorDof);
            }
        }

        private void OnDisable()
        {
            UnlockCursor();
            if (_initialized) RenderSettings.fogColor = _outdoorFogColor;
        }

        public void SetMode(SpatialCameraMode mode, Transform optionalFocusTarget = null)
        {
            if (mode != _currentMode)
            {
                _currentMode = mode;
                CameraModeSettings next = GetPreset(mode);
                _userPitch = next.pitchDegrees;
                _userFrustumHeight = next.frustumHeight;
            }
            activeFocusTarget = (mode == SpatialCameraMode.BenchFocus) ? optionalFocusTarget : null;
        }

        public void SetFirstPerson(bool enabled)
        {
            if (_firstPersonRequested == enabled) return;
            _firstPersonRequested = enabled;
            if (!enabled) UnlockCursor();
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
            if (anchor == null) return;

            CameraModeSettings target = GetPreset(_currentMode);
            HandleInput(Time.deltaTime, target);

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
            _currentPitch = Mathf.SmoothDamp(_currentPitch, _userPitch, ref _pitchVelocity, 0.12f);
            _currentFrustumHeight = Mathf.SmoothDamp(
                _currentFrustumHeight, _userFrustumHeight, ref _heightVelocity, 0.16f);
            _currentNearClip = Mathf.Lerp(_currentNearClip, target.nearClipPlane, Time.deltaTime * 6f);

            float targetYaw = target.yawSnapEnabled ? target.targetYawDegrees : _freeYaw;
            _currentYaw = Mathf.SmoothDampAngle(_currentYaw, targetYaw, ref _yawVelocity, 0.10f);

            float halfFovRad = Mathf.Max(5f, _currentFov) * 0.5f * Mathf.Deg2Rad;
            float distance = _currentFrustumHeight / (2f * Mathf.Tan(halfFovRad));

            Quaternion rot3P = Quaternion.Euler(_currentPitch, _currentYaw, 0f);
            Vector3 pos3P = _smoothedFocusPos + rot3P * (Vector3.back * distance);

            _firstPersonBlend = Mathf.SmoothDamp(
                _firstPersonBlend, _firstPersonRequested ? 1f : 0f, ref _firstPersonBlendVel, 0.18f);
            float t = Mathf.Clamp01(_firstPersonBlend);

            Vector3 eyeTarget = followTarget != null ? followTarget.position : anchor.position;
            Vector3 pos1P = eyeTarget + Vector3.up * firstPersonEyeHeight;
            Quaternion rot1P = Quaternion.Euler(_fpPitch, _freeYaw, 0f);

            transform.position = Vector3.Lerp(pos3P, pos1P, t);
            transform.rotation = Quaternion.Slerp(rot3P, rot1P, t);
            _camera.fieldOfView = Mathf.Lerp(_currentFov, firstPersonFov, t);
            _camera.nearClipPlane = Mathf.Max(0.05f, Mathf.Lerp(_currentNearClip, firstPersonNearClip, t));

            UpdateVolumes(Time.deltaTime, distance);
        }

        private void HandleInput(float dt, CameraModeSettings preset)
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (kb != null)
            {
                if (kb.qKey.isPressed) _freeYaw += yawRotateSpeed * dt;
                if (kb.eKey.isPressed) _freeYaw -= yawRotateSpeed * dt;
                if (kb.escapeKey.wasPressedThisFrame) UnlockCursor();
            }

            if (_firstPersonRequested && mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }

                if (Cursor.lockState == CursorLockMode.Locked || mouse.rightButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _freeYaw += delta.x * mouseYawSensitivity;
                    _fpPitch = Mathf.Clamp(_fpPitch - delta.y * mousePitchSensitivity, firstPersonMinPitch, firstPersonMaxPitch);
                }

                float scrollFp = mouse.scroll.ReadValue().y;
                if (scrollFp < -0.01f) OnScrollRequestFirstPerson?.Invoke(false);
                return;
            }

            if (preset.allowFreeOrbit && mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _freeYaw += delta.x * mouseYawSensitivity;
                _userPitch = Mathf.Clamp(_userPitch - delta.y * mousePitchSensitivity, preset.minPitchDegrees, preset.maxPitchDegrees);
            }

            if (mouse != null)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    float nextHeight = _userFrustumHeight - Mathf.Sign(scroll) * scrollZoomSpeed;
                    bool canEnterFp = _currentMode == SpatialCameraMode.Outdoor || _currentMode == SpatialCameraMode.Flight;
                    if (canEnterFp && scroll > 0.01f && _userFrustumHeight <= preset.minFrustumHeight + 0.1f)
                    {
                        OnScrollRequestFirstPerson?.Invoke(true);
                    }
                    else
                    {
                        _userFrustumHeight = Mathf.Clamp(nextHeight, preset.minFrustumHeight, preset.maxFrustumHeight);
                    }
                }
            }
        }

        private void UpdateVolumes(float dt, float cameraDistance)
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

            if (_outdoorDof != null)
            {
                _outdoorDof.active = (_firstPersonBlend < 0.35f) && (_currentMode == SpatialCameraMode.Outdoor);
                _outdoorDof.focusDistance.value = Mathf.Max(1.5f, cameraDistance);
            }

            _indoorDimWeight = Mathf.MoveTowards(_indoorDimWeight, isIndoor ? 1f : 0f, step);
            Shader.SetGlobalFloat(IndoorExteriorDimId, _indoorDimWeight);
            RenderSettings.fogColor = Color.Lerp(_outdoorFogColor, indoorVoidColor, _indoorDimWeight);
            if (_indoorDimWeight > 0.85f)
            {
                _camera.clearFlags = CameraClearFlags.SolidColor;
                _camera.backgroundColor = indoorVoidColor;
            }
            else
            {
                _camera.clearFlags = CameraClearFlags.Skybox;
            }
        }

        private void ApplyInstantPreset(CameraModeSettings preset)
        {
            _currentFov = preset.fov;
            _currentPitch = _userPitch = preset.pitchDegrees;
            _currentFrustumHeight = _userFrustumHeight = preset.frustumHeight;
            _currentNearClip = preset.nearClipPlane;
            _currentYaw = _freeYaw = preset.targetYawDegrees;
            _fpPitch = 4f;
            _camera.fieldOfView = _currentFov;
            _camera.nearClipPlane = _currentNearClip;
        }

        private static void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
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
