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
        public float flightSpeed = 10.5f;
        public float flightHeight = 3.6f;
        public float gravity = -18f;
        public float benchInteractDistance = 3.0f;
        public bool externalInteractOverride;
        public XianxiaCameraRig cameraRig;
        public Transform furnaceTarget;

        private CharacterController _controller;
        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private bool _isFlying;
        private bool _isBenchFocused;
        private bool _preferFirstPersonOutdoors;

        public Vector2 FacingDirection { get; private set; } = new Vector2(0f, -1f);
        public Vector3 CurrentVelocity => _horizontalVelocity;
        public bool IsFlying => _isFlying;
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

                if (kb.tabKey.wasPressedThisFrame)
                {
                    _isFlying = !_isFlying;
                    if (_isFlying) _isBenchFocused = false;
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

            IsSprinting = IsMoving && !_isFlying && kb != null && kb.leftShiftKey.isPressed;
            float targetSpeed = _isFlying ? flightSpeed : (IsSprinting ? sprintSpeed : walkSpeed);
            Vector3 targetHoriz = _isBenchFocused ? Vector3.zero : moveDir * targetSpeed;
            float rate = targetHoriz.sqrMagnitude > 0.01f ? acceleration : deceleration;
            _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetHoriz, rate * Time.deltaTime);
            Vector3 velocity = _horizontalVelocity;

            if (_isFlying)
            {
                if (kb != null)
                {
                    if (kb.spaceKey.isPressed) flightHeight += 7.5f * Time.deltaTime;
                    if (kb.leftCtrlKey.isPressed || kb.cKey.isPressed) flightHeight -= 7.5f * Time.deltaTime;
                    flightHeight = Mathf.Clamp(flightHeight, 1.8f, 36f);
                }
                float groundY = 0f;
                if (Terrain.activeTerrain != null)
                {
                    groundY = Terrain.activeTerrain.SampleHeight(transform.position) + Terrain.activeTerrain.transform.position.y;
                }
                if (Mathf.Abs(transform.position.x) <= 9.2f && Mathf.Abs(transform.position.z) <= 9.2f)
                {
                    groundY = Mathf.Max(groundY, 0f);
                }
                float targetY = groundY + flightHeight + Mathf.Sin(Time.time * 2.2f) * 0.12f;
                velocity.y = (targetY - transform.position.y) * 5f;
                _verticalVelocity = 0f;
            }
            else
            {
                if (_controller.isGrounded && _verticalVelocity < 0f)
                {
                    _verticalVelocity = -2f;
                }
                _verticalVelocity += gravity * Time.deltaTime;
                velocity.y = _verticalVelocity;
            }

            _controller.Move(velocity * Time.deltaTime);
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
