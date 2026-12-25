using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Full-perspective camera rig: intimate over-the-shoulder Outdoor 3P / 1P, dynamic Flight chase,
    /// and tight 360-degree rotatable Indoor diorama with dynamic lighting & volume blending.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class XianxiaCameraRig : MonoBehaviour
    {
        private static readonly int IndoorExteriorDimId = Shader.PropertyToID("_IndoorExteriorDim");

        [Header("Targets & Controllers")]
        public Transform followTarget;
        public Transform activeFocusTarget;
        public CultivatorController playerController;
        public SpatialLightingController lightingController;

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

        [Header("Third-Person Immersion")]
        public float sprintFovBoost = 6.5f;
        public float flightBoostFovBoost = 10.5f;
        public float lookAheadDistance = 0.35f;
        public float walkBobAmplitude = 0.032f;
        public float walkBobSpeed = 9.5f;
        public float collisionRadius = 0.26f;
        public float collisionBuffer = 0.18f;
        public float flightBankMaxDegrees = 8.5f;
        public ParticleSystem flightWindStreaks;

        [Header("URP Volume Blending")]
        public Volume outdoorVolume;
        public Volume indoorVolume;
        public Volume flightVolume;
        public float volumeBlendSpeed = 4.0f;
        public Color indoorVoidColor = new Color(0.010f, 0.011f, 0.016f);

        [Header("Orbit & Zoom Controls")]
        public float yawRotateSpeed = 95f;
        public float mouseYawSensitivity = 0.20f;
        public float mousePitchSensitivity = 0.16f;
        public float scrollZoomSpeed = 1.15f;
        public float indoorPanLimit = 2.2f;
        public float indoorPanSensitivity = 0.012f;

        public event Action<bool> OnScrollRequestFirstPerson;

        private Camera _camera;
        private SpatialCameraMode _currentMode = SpatialCameraMode.Outdoor;
        private Vector3 _smoothedFocusPos, _focusVelocity, _lookAheadOffset, _indoorPanOffset;
        private float _currentFov, _fovVelocity, _currentPitch, _pitchVelocity;
        private float _currentFrustumHeight, _heightVelocity, _currentYaw, _yawVelocity;
        private float _freeYaw, _prevYaw, _userPitch, _userFrustumHeight, _fpPitch, _currentNearClip;
        private float _currentShoulderOffset, _resolvedDistance, _currentRoll, _bobPhase;
        private float _firstPersonBlend, _firstPersonBlendVel, _indoorDimWeight, _shakeTrauma, _fovImpulse, _smoothedFocusDist = 6f;
        private bool _firstPersonRequested, _initialized;
        private Color _outdoorFogColor;
        private DepthOfField _outdoorDof;
        private DepthOfField _indoorDof;

        public SpatialCameraMode CurrentMode => _currentMode;
        public float IndoorDimWeight => _indoorDimWeight;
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
            _camera.farClipPlane = Mathf.Max(_camera.farClipPlane, 9500f);
            _outdoorFogColor = RenderSettings.fogColor;
            ApplyInstantPreset(GetPreset(_currentMode));
        }

        private void Start()
        {
            if (outdoorVolume != null && outdoorVolume.profile != null)
                outdoorVolume.profile.TryGet(out _outdoorDof);
            if (indoorVolume != null && indoorVolume.profile != null)
                indoorVolume.profile.TryGet(out _indoorDof);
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
                _indoorPanOffset = Vector3.zero;
                if (mode == SpatialCameraMode.Indoor || mode == SpatialCameraMode.BenchFocus)
                    UnlockCursor();
            }
            activeFocusTarget = (mode == SpatialCameraMode.BenchFocus) ? optionalFocusTarget : null;
        }

        public void SetFirstPerson(bool enabled)
        {
            if (_firstPersonRequested == enabled) return;
            _firstPersonRequested = enabled;
            if (!enabled) UnlockCursor();
        }

        public void AddShake(float trauma) => _shakeTrauma = Mathf.Clamp01(_shakeTrauma + Mathf.Max(0f, trauma));

        public void AddFovImpulse(float deltaDeg) => _fovImpulse = Mathf.Clamp(_fovImpulse + deltaDeg, -4f, 14f);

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

            float dt = Time.deltaTime;
            bool isIndoor = _currentMode == SpatialCameraMode.Indoor || _currentMode == SpatialCameraMode.BenchFocus;
            CameraModeSettings target = GetPreset(_currentMode);
            HandleInput(dt, target, isIndoor);

            Vector3 desiredLookAhead = Vector3.zero;
            float speedRatio = 0f;
            bool isSprinting = false;
            if (playerController != null && !isIndoor)
            {
                speedRatio = playerController.HorizontalSpeedRatio;
                isSprinting = playerController.IsSprinting;
                Vector3 vel = playerController.CurrentVelocity;
                if (vel.sqrMagnitude > 0.04f)
                    desiredLookAhead = vel.normalized * (lookAheadDistance * speedRatio);
            }
            _lookAheadOffset = Vector3.Lerp(_lookAheadOffset, desiredLookAhead, dt * 6f);

            float bobY = 0f;
            if (!isIndoor && speedRatio > 0.08f && _currentMode == SpatialCameraMode.Outdoor)
            {
                _bobPhase += dt * walkBobSpeed * Mathf.Lerp(0.75f, 1.35f, speedRatio);
                bobY = Mathf.Sin(_bobPhase) * walkBobAmplitude * speedRatio;
            }
            else
            {
                _bobPhase = 0f;
            }

            if (isIndoor && playerController != null && playerController.IsMoving)
            {
                _indoorPanOffset = Vector3.Lerp(_indoorPanOffset, Vector3.zero, dt * 4f);
            }
            Vector3 desiredFocus = anchor.position + target.focusOffset + _lookAheadOffset + (isIndoor ? _indoorPanOffset : Vector3.zero) + Vector3.up * bobY;
            if (!_initialized) { _smoothedFocusPos = desiredFocus; _initialized = true; }
            else _smoothedFocusPos = Vector3.SmoothDamp(_smoothedFocusPos, desiredFocus, ref _focusVelocity, target.positionSmoothTime);

            bool isFlightBoost = _currentMode == SpatialCameraMode.Flight && playerController != null && playerController.IsFlightBoosting;
            float flightSpdRatio = (_currentMode == SpatialCameraMode.Flight && playerController != null) ? playerController.FlightSpeedRatio : 0f;
            if (flightWindStreaks != null)
            {
                var wm = flightWindStreaks.emission;
                wm.rateOverTime = (_currentMode == SpatialCameraMode.Flight && playerController != null)
                    ? (isFlightBoost ? 68f : Mathf.Lerp(0f, 22f, flightSpdRatio))
                    : 0f;
                var wv = flightWindStreaks.velocityOverLifetime;
                if (wv.enabled) wv.z = Mathf.Lerp(-22f, -46f, isFlightBoost ? 1f : flightSpdRatio);
            }
            _fovImpulse = Mathf.MoveTowards(_fovImpulse, 0f, dt * 16f);
            float flightSpeedFov = (_currentMode == SpatialCameraMode.Flight && playerController != null)
                ? Mathf.Lerp(0f, 5.5f, flightSpdRatio) : 0f;
            float fovBoost = (!isIndoor && isSprinting) ? sprintFovBoost : (isFlightBoost ? flightBoostFovBoost : 0f);
            float desiredFov = target.fov + fovBoost + flightSpeedFov + _fovImpulse;
            _currentFov = Mathf.SmoothDamp(_currentFov, desiredFov, ref _fovVelocity, target.fovSmoothTime);
            _currentPitch = Mathf.SmoothDamp(_currentPitch, _userPitch, ref _pitchVelocity, 0.10f);
            _currentFrustumHeight = Mathf.SmoothDamp(_currentFrustumHeight, _userFrustumHeight, ref _heightVelocity, 0.14f);
            _currentNearClip = Mathf.Lerp(_currentNearClip, target.nearClipPlane, dt * 6f);
            _currentShoulderOffset = Mathf.Lerp(_currentShoulderOffset, target.shoulderOffsetRight, dt * 6f);

            float targetYaw = target.yawSnapEnabled ? target.targetYawDegrees : _freeYaw;
            _currentYaw = Mathf.SmoothDampAngle(_currentYaw, targetYaw, ref _yawVelocity, 0.08f);
            float yawRate = dt > 1e-4f ? Mathf.DeltaAngle(_prevYaw, _currentYaw) / dt : 0f;
            _prevYaw = _currentYaw;
            float targetRoll = (_currentMode == SpatialCameraMode.Flight)
                ? Mathf.Clamp(-yawRate * 0.08f, -flightBankMaxDegrees, flightBankMaxDegrees)
                : 0f;
            _currentRoll = Mathf.Lerp(_currentRoll, targetRoll, dt * 6f);

            float halfFovRad = Mathf.Max(5f, _currentFov) * 0.5f * Mathf.Deg2Rad;
            float rawDistance = _currentFrustumHeight / (2f * Mathf.Tan(halfFovRad));

            Quaternion rot3P = Quaternion.Euler(_currentPitch, _currentYaw, _currentRoll);
            Vector3 rightXZ = Quaternion.Euler(0f, _currentYaw, 0f) * Vector3.right;
            Vector3 pivotPos = _smoothedFocusPos + rightXZ * _currentShoulderOffset;
            Vector3 rayDir = rot3P * Vector3.back;

            float safeDist = rawDistance;
            if (!isIndoor && _firstPersonBlend < 0.5f)
            {
                if (Physics.SphereCast(pivotPos, collisionRadius, rayDir, out RaycastHit hit, rawDistance, ~0, QueryTriggerInteraction.Ignore))
                {
                    bool hitPlayer = followTarget != null && (hit.transform == followTarget || hit.transform.IsChildOf(followTarget));
                    if (!hitPlayer) safeDist = Mathf.Max(1.0f, hit.distance - collisionBuffer);
                }
            }
            _resolvedDistance = Mathf.Lerp(_resolvedDistance, safeDist, dt * (safeDist < _resolvedDistance ? 24f : 8f));
            Vector3 pos3P = pivotPos + rayDir * _resolvedDistance;

            _firstPersonBlend = Mathf.SmoothDamp(_firstPersonBlend, _firstPersonRequested ? 1f : 0f, ref _firstPersonBlendVel, 0.16f);
            float t = Mathf.Clamp01(_firstPersonBlend);

            Vector3 eyeTarget = followTarget != null ? followTarget.position : anchor.position;
            Vector3 pos1P = eyeTarget + Vector3.up * (firstPersonEyeHeight + bobY * 0.65f);
            Quaternion rot1P = Quaternion.Euler(_fpPitch, _freeYaw, 0f);

            transform.position = Vector3.Lerp(pos3P, pos1P, t);
            transform.rotation = Quaternion.Slerp(rot3P, rot1P, t);
            if (isFlightBoost) _shakeTrauma = Mathf.Max(_shakeTrauma, 0.08f);
            if (_currentMode == SpatialCameraMode.Flight && playerController != null
                && playerController.FlightSpeedRatio > 0.55f && playerController.FlightAltitudeAboveGround < 4.5f)
                _shakeTrauma = Mathf.Max(_shakeTrauma, 0.055f + (isFlightBoost ? 0.055f : 0f));
            _shakeTrauma = Mathf.MoveTowards(_shakeTrauma, 0f, dt * 1.85f);
            float sq = _shakeTrauma * _shakeTrauma;
            if (sq > 1e-4f)
            {
                float nt = Time.time * 28f;
                float nx = Mathf.PerlinNoise(nt, 1.3f) * 2f - 1f;
                float ny = Mathf.PerlinNoise(2.7f, nt) * 2f - 1f;
                float nz = Mathf.PerlinNoise(nt, 4.9f) * 2f - 1f;
                transform.position += new Vector3(nx, ny, 0f) * (0.09f * sq);
                transform.rotation *= Quaternion.Euler(ny * 1.6f * sq, nx * 1.6f * sq, nz * 1.4f * sq);
            }
            _camera.fieldOfView = Mathf.Lerp(_currentFov, firstPersonFov, t);
            _camera.nearClipPlane = Mathf.Max(0.05f, Mathf.Lerp(_currentNearClip, firstPersonNearClip, t));

            UpdateVolumes(dt, _resolvedDistance);
        }

        private void HandleInput(float dt, CameraModeSettings preset, bool isIndoor)
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (kb != null)
            {
                if (!isIndoor && preset.allowFreeOrbit)
                {
                    if (kb.qKey.isPressed) _freeYaw += yawRotateSpeed * dt;
                    if (kb.eKey.isPressed) _freeYaw -= yawRotateSpeed * dt;
                }
                if (kb.escapeKey.wasPressedThisFrame || kb.leftAltKey.wasPressedThisFrame) UnlockCursor();
            }
            if (mouse == null) return;

            if (isIndoor)
            {
                if (mouse.rightButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _indoorPanOffset.x = Mathf.Clamp(_indoorPanOffset.x - delta.x * indoorPanSensitivity, -indoorPanLimit, indoorPanLimit);
                    _indoorPanOffset.z = Mathf.Clamp(_indoorPanOffset.z - delta.y * indoorPanSensitivity, -indoorPanLimit, indoorPanLimit);
                }
            }
            else
            {
                if (mouse.leftButton.wasPressedThisFrame && Cursor.lockState != CursorLockMode.Locked)
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }

                bool rotateActive = (Cursor.lockState == CursorLockMode.Locked) || (preset.allowFreeOrbit && mouse.rightButton.isPressed);
                if (rotateActive)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _freeYaw += delta.x * mouseYawSensitivity;
                    if (_firstPersonRequested)
                        _fpPitch = Mathf.Clamp(_fpPitch - delta.y * mousePitchSensitivity, firstPersonMinPitch, firstPersonMaxPitch);
                    else
                        _userPitch = Mathf.Clamp(_userPitch - delta.y * mousePitchSensitivity, preset.minPitchDegrees, preset.maxPitchDegrees);
                }
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                if (_firstPersonRequested)
                {
                    if (scroll < -0.01f) OnScrollRequestFirstPerson?.Invoke(false);
                }
                else
                {
                    float nextHeight = _userFrustumHeight - Mathf.Sign(scroll) * scrollZoomSpeed;
                    bool canEnterFp = _currentMode == SpatialCameraMode.Outdoor || _currentMode == SpatialCameraMode.Flight;
                    if (canEnterFp && scroll > 0.01f && _userFrustumHeight <= preset.minFrustumHeight + 0.1f)
                        OnScrollRequestFirstPerson?.Invoke(true);
                    else
                        _userFrustumHeight = Mathf.Clamp(nextHeight, preset.minFrustumHeight, preset.maxFrustumHeight);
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
                _outdoorDof.active = (_currentMode == SpatialCameraMode.Outdoor);
                float targetFocus = Mathf.Max(2.0f, cameraDistance);
                if (_firstPersonBlend >= 0.5f)
                {
                    targetFocus = 120f;
                    if (Physics.Raycast(_camera.transform.position, _camera.transform.forward, out RaycastHit fHit, 120f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        bool hitPlayer = followTarget != null && (fHit.transform == followTarget || fHit.transform.IsChildOf(followTarget));
                        if (!hitPlayer) targetFocus = Mathf.Clamp(fHit.distance, 1.5f, 120f);
                    }
                }
                _smoothedFocusDist = Mathf.Lerp(_smoothedFocusDist, targetFocus, 1f - Mathf.Exp(-7f * dt));
                _outdoorDof.focusDistance.value = _smoothedFocusDist;
            }
            if (_indoorDof != null)
            {
                _indoorDof.gaussianStart.value = Mathf.Max(4f, cameraDistance + 4.0f);
                _indoorDof.gaussianEnd.value = Mathf.Max(12f, cameraDistance + 18.0f);
            }

            _indoorDimWeight = Mathf.MoveTowards(_indoorDimWeight, isIndoor ? 1f : 0f, step);
            Shader.SetGlobalFloat(IndoorExteriorDimId, _indoorDimWeight);
            if (lightingController != null)
            {
                lightingController.ApplyBlend(_indoorDimWeight);
            }
            else
            {
                RenderSettings.fogColor = Color.Lerp(_outdoorFogColor, indoorVoidColor, _indoorDimWeight);
            }

            // Always keep skybox visible so real courtyard, bamboo and distant mountains frame the indoor room.
            _camera.clearFlags = CameraClearFlags.Skybox;
        }

        private void ApplyInstantPreset(CameraModeSettings preset)
        {
            _currentFov = preset.fov;
            _currentPitch = _userPitch = preset.pitchDegrees;
            _currentFrustumHeight = _userFrustumHeight = preset.frustumHeight;
            _currentNearClip = preset.nearClipPlane;
            _currentShoulderOffset = preset.shoulderOffsetRight;
            _resolvedDistance = preset.ComputeDollyDistance();
            _currentYaw = _prevYaw = _freeYaw = preset.targetYawDegrees;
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
