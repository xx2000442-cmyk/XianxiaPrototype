using UnityEngine;
using UnityEngine.Rendering;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Keeps the 2D paper-sprite Quad shadowless while enabling the 3D capsule proxy as ShadowsOnly.
    /// Drives lightweight breathing squash-and-stretch and camera-relative horizontal flip.
    /// </summary>
    public sealed class PixelBillboardVisual : MonoBehaviour
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public CultivatorController controller;
        public XianxiaCameraRig cameraRig;
        public Renderer spriteRenderer;
        public Renderer shadowProxyRenderer;
        public Renderer[] whiteboxBodyRenderers = new Renderer[0];
        public Transform backSwordRoot;
        public Transform mountSwordRoot;
        public Renderer[] mountSwordRenderers = new Renderer[0];
        public TrailRenderer swordTrail;
        public Renderer swordAuraRenderer;
        public float breathAmplitude = 0.035f;
        public float breathSpeed = 2.6f;

        private Vector3 _baseLocalScale, _mountBaseLocalPos;
        private Camera _mainCam;
        private float _flightVisualBlend, _prevYaw, _bankRoll, _flightPitch;
        private MaterialPropertyBlock _auraMpb;

        private void Awake()
        {
            _baseLocalScale = transform.localScale;
            if (mountSwordRoot != null) _mountBaseLocalPos = mountSwordRoot.localPosition;
            _prevYaw = transform.eulerAngles.y;
            _mainCam = Camera.main;
            EnforceShadowProxySetup();
        }

        public void EnforceShadowProxySetup()
        {
            if (spriteRenderer != null)
            {
                spriteRenderer.shadowCastingMode = ShadowCastingMode.Off;
                spriteRenderer.receiveShadows = true;
            }

            if (shadowProxyRenderer != null)
            {
                shadowProxyRenderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                shadowProxyRenderer.receiveShadows = false;
            }
        }

        private void LateUpdate()
        {
            if (_mainCam == null)
            {
                _mainCam = Camera.main;
            }

            bool hideInFirstPerson = cameraRig != null && cameraRig.IsFirstPersonVisualActive;
            if (spriteRenderer != null)
            {
                spriteRenderer.enabled = !hideInFirstPerson;
            }
            if (whiteboxBodyRenderers != null && whiteboxBodyRenderers.Length > 0)
            {
                ShadowCastingMode mode = hideInFirstPerson ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                for (int i = 0; i < whiteboxBodyRenderers.Length; i++)
                {
                    if (whiteboxBodyRenderers[i] != null && whiteboxBodyRenderers[i].shadowCastingMode != mode)
                        whiteboxBodyRenderers[i].shadowCastingMode = mode;
                }
            }

            float freq = (controller != null && controller.IsMoving) ? breathSpeed * 2.5f : breathSpeed;
            float wave = Mathf.Sin(Time.time * freq);
            float scaleY = 1f + wave * breathAmplitude;
            float scaleX = 1f - wave * (breathAmplitude * 0.45f);

            bool isWhitebox = whiteboxBodyRenderers != null && whiteboxBodyRenderers.Length > 0;
            if (isWhitebox)
            {
                float dt = Time.deltaTime;
                bool isFlying = controller != null && controller.IsFlying;
                bool isBoost = isFlying && controller.IsFlightBoosting;
                float spdRatio = isFlying ? controller.FlightSpeedRatio : 0f;

                if (mountSwordRenderers != null && mountSwordRenderers.Length > 0)
                {
                    ShadowCastingMode mm = hideInFirstPerson ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
                    for (int i = 0; i < mountSwordRenderers.Length; i++)
                        if (mountSwordRenderers[i] != null && mountSwordRenderers[i].shadowCastingMode != mm)
                            mountSwordRenderers[i].shadowCastingMode = mm;
                }

                float curYaw = transform.eulerAngles.y;
                if (controller != null && controller.FacingDirection.sqrMagnitude > 0.01f)
                {
                    Vector3 facing = new Vector3(controller.FacingDirection.x, 0f, controller.FacingDirection.y).normalized;
                    Quaternion lookRot = Quaternion.LookRotation(facing, Vector3.up);
                    curYaw = Mathf.LerpAngle(curYaw, lookRot.eulerAngles.y, 1f - Mathf.Exp(-14f * dt));
                }
                float yawRate = dt > 1e-4f ? Mathf.DeltaAngle(_prevYaw, curYaw) / dt : 0f;
                _prevYaw = curYaw;
                float targetRoll = isFlying ? Mathf.Clamp(-yawRate * 0.14f, -18f, 18f) : 0f;
                float targetPitch = isFlying ? (spdRatio * (isBoost ? 16f : 9f) - controller.FlightVerticalInput * 10f) : 0f;
                _bankRoll = Mathf.Lerp(_bankRoll, targetRoll, 1f - Mathf.Exp(-8f * dt));
                _flightPitch = Mathf.Lerp(_flightPitch, targetPitch, 1f - Mathf.Exp(-8f * dt));
                transform.rotation = Quaternion.Euler(_flightPitch, curYaw, _bankRoll);

                _flightVisualBlend = Mathf.MoveTowards(_flightVisualBlend, isFlying ? 1f : 0f, dt * 6.5f);
                if (backSwordRoot != null)
                {
                    float bs = Mathf.Clamp01(1f - _flightVisualBlend * 1.4f);
                    backSwordRoot.gameObject.SetActive(bs > 0.02f);
                    backSwordRoot.localScale = Vector3.one * bs;
                }
                if (mountSwordRoot != null)
                {
                    mountSwordRoot.gameObject.SetActive(_flightVisualBlend > 0.02f);
                    mountSwordRoot.localScale = Vector3.one * _flightVisualBlend;
                    mountSwordRoot.localPosition = _mountBaseLocalPos + Vector3.up * (isFlying ? Mathf.Sin(Time.time * 4.2f) * 0.025f : 0f);
                }
                if (swordTrail != null)
                {
                    swordTrail.emitting = isFlying && !hideInFirstPerson;
                    swordTrail.widthMultiplier = Mathf.Lerp(swordTrail.widthMultiplier, isBoost ? 0.42f : 0.22f, dt * 8f);
                    swordTrail.time = Mathf.Lerp(swordTrail.time, isBoost ? 0.56f : 0.38f, dt * 6f);
                }
                if (swordAuraRenderer != null)
                {
                    if (_auraMpb == null) _auraMpb = new MaterialPropertyBlock();
                    float glow = isBoost ? 2.8f : (isFlying ? 1.55f : 0.6f);
                    _auraMpb.SetColor(EmissionColorId, new Color(0.32f, 0.90f, 1.0f, 1f) * glow);
                    swordAuraRenderer.SetPropertyBlock(_auraMpb);
                }

                transform.localScale = new Vector3(
                    Mathf.Abs(_baseLocalScale.x) * scaleX,
                    Mathf.Abs(_baseLocalScale.y) * scaleY,
                    Mathf.Abs(_baseLocalScale.z));
                return;
            }

            float flipSign = 1f;
            if (controller != null && _mainCam != null)
            {
                Vector3 facing = new Vector3(controller.FacingDirection.x, 0f, controller.FacingDirection.y);
                float sideDot = Vector3.Dot(facing, _mainCam.transform.right);
                if (Mathf.Abs(sideDot) > 0.1f)
                {
                    flipSign = sideDot >= 0f ? 1f : -1f;
                }
            }

            transform.localScale = new Vector3(
                Mathf.Abs(_baseLocalScale.x) * scaleX * flipSign,
                _baseLocalScale.y * scaleY,
                _baseLocalScale.z);
        }
    }
}
