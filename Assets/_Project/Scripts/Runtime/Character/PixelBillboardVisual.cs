using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    public enum CharacterVisualMode { AutoIndoorPixel = 0, AlwaysPixel = 1, Always3D = 2 }

    /// <summary>
    /// Dual-mode character visual: crisp 3D cultivator outdoors/flight, 4-direction 2.5D pixel sprite indoors
    /// (with P key live cycle). Casts accurate 3D shadow from ShadowsOnly proxy when pixel sprite is active.
    /// </summary>
    public sealed class PixelBillboardVisual : MonoBehaviour
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int SpriteUvRectId = Shader.PropertyToID("_SpriteUvRect");
        private static readonly int BankRadiansId = Shader.PropertyToID("_BankRadians");

        public CharacterVisualMode visualMode = CharacterVisualMode.AlwaysPixel;
        public string CurrentVisualModeLabel => visualMode == CharacterVisualMode.AlwaysPixel ? "全域像素" : (visualMode == CharacterVisualMode.Always3D ? "全域3D" : "室外3D/室内像素");

        [Header("External Sprite Sheet Layout")]
        public int spriteCols = 4;
        public int spriteRows = 3;
        public int rowFront = 2;
        public int rowBack = 1;
        public int rowSide = 0;
        public float walkFps = 7.2f;
        public float idleFps = 1.8f;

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
        public ParticleSystem swordSparkParticles;
        public float breathAmplitude = 0.035f;
        public float breathSpeed = 2.6f;

        private Vector3 _baseLocalScale, _mountBaseLocalPos, _spriteBaseLocalPos;
        private Camera _mainCam;
        private float _flightVisualBlend, _prevYaw, _bankRoll, _flightPitch, _walkAnimTimer;
        private MaterialPropertyBlock _auraMpb, _spriteMpb;

        private void Awake()
        {
            _baseLocalScale = transform.localScale;
            if (mountSwordRoot != null) _mountBaseLocalPos = mountSwordRoot.localPosition;
            if (spriteRenderer != null) _spriteBaseLocalPos = spriteRenderer.transform.localPosition;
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

            if (Keyboard.current != null && Keyboard.current.pKey.wasPressedThisFrame)
                visualMode = (CharacterVisualMode)(((int)visualMode + 1) % 3);

            bool hideInFirstPerson = cameraRig != null && cameraRig.IsFirstPersonVisualActive;
            bool isIndoor = cameraRig != null && (cameraRig.CurrentMode == SpatialCameraMode.Indoor || cameraRig.CurrentMode == SpatialCameraMode.BenchFocus);
            bool usePixelSprite = !hideInFirstPerson && spriteRenderer != null
                && (visualMode == CharacterVisualMode.AlwaysPixel || (visualMode == CharacterVisualMode.AutoIndoorPixel && isIndoor));

            if (spriteRenderer != null)
            {
                spriteRenderer.enabled = usePixelSprite;
            }
            if (whiteboxBodyRenderers != null && whiteboxBodyRenderers.Length > 0)
            {
                ShadowCastingMode mode = (hideInFirstPerson || usePixelSprite) ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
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

            if (usePixelSprite && _mainCam != null)
            {
                Vector3 camFwdXZ = _mainCam.transform.forward; camFwdXZ.y = 0f;
                camFwdXZ = camFwdXZ.sqrMagnitude > 1e-4f ? camFwdXZ.normalized : Vector3.forward;
                Vector3 camRightXZ = Vector3.Cross(Vector3.up, camFwdXZ).normalized;
                Vector3 facing = controller != null ? new Vector3(controller.FacingDirection.x, 0f, controller.FacingDirection.y) : Vector3.back;
                float dotFwd = Vector3.Dot(facing, camFwdXZ);
                float dotRight = Vector3.Dot(facing, camRightXZ);
                int row; bool flipX = false;
                if (Mathf.Abs(dotRight) > Mathf.Abs(dotFwd) * 1.08f) { row = rowSide; flipX = dotRight < 0f; }
                else if (dotFwd > 0f) row = rowBack;
                else row = rowFront;

                int cols = Mathf.Max(1, spriteCols), rows = Mathf.Max(1, spriteRows);
                int col;
                if (controller != null && controller.IsMoving && !controller.IsFlying)
                {
                    _walkAnimTimer += Time.deltaTime * walkFps;
                    int[] cycle = { 1, 0, 3, 2 };
                    col = cycle[((int)_walkAnimTimer) & 3] % cols;
                }
                else
                {
                    _walkAnimTimer += Time.deltaTime * idleFps;
                    col = ((((int)_walkAnimTimer) & 1) == 0 ? 0 : 2) % cols;
                }
                const float eps = 0.0005f;
                float uStep = 1f / cols, vStep = 1f / rows;
                float u0 = col * uStep + eps, uW = uStep - 2f * eps;
                float v0 = row * vStep + eps, vH = vStep - 2f * eps;
                bool flyingNow = controller != null && controller.IsFlying;
                float hoverY = flyingNow ? (0.09f + Mathf.Sin(Time.time * 4.2f) * 0.025f) : 0f;
                if (_spriteMpb == null) _spriteMpb = new MaterialPropertyBlock();
                _spriteMpb.SetVector(SpriteUvRectId, flipX ? new Vector4(u0 + uW, v0, -uW, vH) : new Vector4(u0, v0, uW, vH));
                _spriteMpb.SetFloat(BankRadiansId, flyingNow ? (_bankRoll * Mathf.Deg2Rad) : 0f);
                spriteRenderer.SetPropertyBlock(_spriteMpb);
                spriteRenderer.transform.localPosition = _spriteBaseLocalPos + Vector3.up * hoverY;
                spriteRenderer.transform.localScale = new Vector3(1f, scaleY, 1f);
            }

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
                    swordTrail.widthMultiplier = Mathf.Lerp(swordTrail.widthMultiplier, isBoost ? 0.50f : 0.26f, dt * 8f);
                    swordTrail.time = Mathf.Lerp(swordTrail.time, isBoost ? 0.68f : 0.44f, dt * 6f);
                }
                if (swordSparkParticles != null)
                {
                    var sem = swordSparkParticles.emission;
                    sem.rateOverTime = (isFlying && !hideInFirstPerson) ? (isBoost ? 55f : 18f) : 0f;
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
