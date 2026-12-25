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
        public CultivatorController controller;
        public XianxiaCameraRig cameraRig;
        public Renderer spriteRenderer;
        public Renderer shadowProxyRenderer;
        public float breathAmplitude = 0.035f;
        public float breathSpeed = 2.6f;

        private Vector3 _baseLocalScale;
        private Camera _mainCam;

        private void Awake()
        {
            _baseLocalScale = transform.localScale;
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

            if (spriteRenderer != null)
            {
                bool hideInFirstPerson = cameraRig != null && cameraRig.IsFirstPersonVisualActive;
                spriteRenderer.enabled = !hideInFirstPerson;
            }

            float freq = (controller != null && controller.IsMoving) ? breathSpeed * 2.5f : breathSpeed;
            float wave = Mathf.Sin(Time.time * freq);
            float scaleY = 1f + wave * breathAmplitude;
            float scaleX = 1f - wave * (breathAmplitude * 0.45f);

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
