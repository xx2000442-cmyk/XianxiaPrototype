using UnityEngine;
using UnityEngine.InputSystem;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Minimal M0 movement controller: camera-relative WASD walk, Tab sword-flight hover, F bench focus near furnace.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class CultivatorController : MonoBehaviour
    {
        public float walkSpeed = 5.2f;
        public float sprintSpeed = 8.4f;
        public float acceleration = 14f;
        public float deceleration = 18f;
        public float flightSpeed = 12.5f;
        public float flightBoostSpeed = 22.0f;
        public float flightAcceleration = 18f;
        public float flightDrag = 3.2f;
        public float flightClimbSpeed = 9.5f;
        public float flightHeight = 3.6f;
        public float gravity = -18f;
        public float benchInteractDistance = 3.0f;
        public bool externalInteractOverride;
        public XianxiaCameraRig cameraRig;
        public Transform furnaceTarget;
        public PlayerInteractionController interaction;

        private CharacterController _controller;
        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private float _flightTargetY;
        private bool _isFlying;
        private bool _isBenchFocused;
        private bool _preferFirstPersonOutdoors;

        public Vector2 FacingDirection { get; private set; } = new Vector2(0f, -1f);
        public Vector3 CurrentVelocity => _horizontalVelocity;
        public bool IsFlying => _isFlying;
        public bool IsFlightBoosting { get; private set; }
        public float FlightVerticalInput { get; private set; }
        public float FlightSpeedRatio => Mathf.Clamp01(_horizontalVelocity.magnitude / Mathf.Max(0.1f, flightBoostSpeed));
        public float FlightAltitudeAboveGround { get; private set; }
        public bool IsBenchFocused => _isBenchFocused;
        public bool IsSprinting { get; private set; }
        public bool PreferFirstPersonOutdoors => _preferFirstPersonOutdoors;
        public bool IsMoving { get; private set; }
        public float HorizontalSpeedRatio => Mathf.Clamp01(_horizontalVelocity.magnitude / Mathf.Max(0.1f, sprintSpeed));

        public void SetFirstPersonPreference(bool enabled)
        {
            _preferFirstPersonOutdoors = enabled;
        }

        public void SetBenchFocus(bool focused)
        {
            _isBenchFocused = focused && !_isFlying;
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            if (interaction == null) interaction = GetComponent<PlayerInteractionController>();
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.vKey.wasPressedThisFrame)
                {
                    _preferFirstPersonOutdoors = !_preferFirstPersonOutdoors;
                }

                if (!_isBenchFocused && kb.tabKey.wasPressedThisFrame)
                {
                    _isFlying = !_isFlying;
                    if (_isFlying)
                    {
                        float gY = SampleGroundHeight(transform.position);
                        _flightTargetY = Mathf.Max(transform.position.y + 2.2f, gY + 2.2f);
                        XianxiaProceduralSfx.PlaySwordUnsheathe();
                    }
                    else
                    {
                        _verticalVelocity = -1.5f;
                        IsFlightBoosting = false;
                        FlightVerticalInput = 0f;
                        XianxiaProceduralSfx.PlaySwordLand();
                    }
                }

                if (!externalInteractOverride && kb.fKey.wasPressedThisFrame && furnaceTarget != null && !_isFlying)
                {
                    float dist = Vector3.Distance(transform.position, furnaceTarget.position);
                    if (_isBenchFocused || dist <= benchInteractDistance)
                    {
                        _isBenchFocused = !_isBenchFocused;
                    }
                }
            }

            Vector2 moveInput = ReadMoveInput(kb);
            IsMoving = !_isBenchFocused && moveInput.sqrMagnitude > 0.01f;

            Vector3 forwardXZ = cameraRig != null ? cameraRig.CameraForwardXZ : Vector3.forward;
            Vector3 rightXZ = Vector3.Cross(Vector3.up, forwardXZ).normalized;
            Vector3 moveDir = (rightXZ * moveInput.x + forwardXZ * moveInput.y);
            if (moveDir.sqrMagnitude > 1f) moveDir.Normalize();

            if (IsMoving)
            {
                FacingDirection = new Vector2(moveDir.x, moveDir.z).normalized;
            }

            var cult = interaction != null ? interaction.Cultivation : null;
            IsSprinting = IsMoving && !_isFlying && kb != null && kb.leftShiftKey.isPressed;
            IsFlightBoosting = _isFlying && IsMoving && kb != null && kb.leftShiftKey.isPressed && (cult == null || cult.HasBoostStamina);
            float dt = Time.deltaTime;
            float boostSpd = flightBoostSpeed + (cult != null ? cult.FlightSpeedBonus : 0f);
            float targetSpeed = _isFlying ? (IsFlightBoosting ? boostSpd : flightSpeed + (cult != null ? cult.FlightSpeedBonus * 0.4f : 0f)) : (IsSprinting ? sprintSpeed : walkSpeed);
            Vector3 targetHoriz = _isBenchFocused ? Vector3.zero : moveDir * targetSpeed;
            if (_isFlying)
            {
                if (IsMoving) _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetHoriz, flightAcceleration * dt);
                else _horizontalVelocity = Vector3.Lerp(_horizontalVelocity, Vector3.zero, 1f - Mathf.Exp(-flightDrag * dt));
            }
            else
            {
                float rate = targetHoriz.sqrMagnitude > 0.01f ? acceleration : deceleration;
                _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetHoriz, rate * dt);
            }
            Vector3 velocity = _horizontalVelocity;

            if (_isFlying)
            {
                float vIn = 0f;
                if (kb != null)
                {
                    if (kb.spaceKey.isPressed) vIn += 1f;
                    if (kb.leftCtrlKey.isPressed || kb.cKey.isPressed) vIn -= 1f;
                }
                FlightVerticalInput = Mathf.Lerp(FlightVerticalInput, vIn, 1f - Mathf.Exp(-10f * dt));
                _flightTargetY += vIn * flightClimbSpeed * dt;
                float groundY = SampleGroundHeight(transform.position);
                float minY = groundY + 1.4f;
                if (_flightTargetY < minY) _flightTargetY = Mathf.Lerp(_flightTargetY, minY, 1f - Mathf.Exp(-8f * dt));
                _flightTargetY = Mathf.Clamp(_flightTargetY, -24f, 180f);
                FlightAltitudeAboveGround = Mathf.Max(0f, transform.position.y - groundY);
                float targetY = _flightTargetY + Mathf.Sin(Time.time * 2.4f) * 0.10f;
                velocity.y = Mathf.Clamp((targetY - transform.position.y) * 6.0f, -18f, 18f);
                _verticalVelocity = 0f;
            }
            else
            {
                FlightAltitudeAboveGround = 0f;
                if (_controller.isGrounded && _verticalVelocity < 0f) _verticalVelocity = -2f;
                _verticalVelocity = Mathf.Max(_verticalVelocity + gravity * dt, -22f);
                velocity.y = _verticalVelocity;
            }

            _controller.Move(velocity * dt);
        }

        private static float SampleGroundHeight(Vector3 pos)
        {
            float groundY = 0f;
            Vector3 logOffset = InfiniteTerrainManager.CurrentOriginOffsetVector;
            if (InfiniteTerrainManager.Active != null)
                groundY = InfiniteTerrainManager.SampleRenderHeight(pos.x, pos.z);
            else if (Terrain.activeTerrain != null)
                groundY = Terrain.activeTerrain.SampleHeight(pos) + Terrain.activeTerrain.transform.position.y;
            float lx = pos.x + logOffset.x;
            float lz = pos.z + logOffset.z;
            if (Mathf.Abs(lx) <= 15.2f && Mathf.Abs(lz) <= 12.2f)
                groundY = Mathf.Max(groundY, 0f);
            return groundY;
        }

        private static Vector2 ReadMoveInput(Keyboard kb)
        {
            if (kb == null) return Vector2.zero;
            float x = 0f;
            float y = 0f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) x -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) x += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) y -= 1f;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) y += 1f;
            return new Vector2(x, y);
        }
    }
}
