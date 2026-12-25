using UnityEngine;
using UnityEngine.InputSystem;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Broadcasts outdoor sightline dither cone, indoor circular peek-hole aperture,
    /// and floating-origin offset globals to URP shaders.
    /// </summary>
    public sealed class CutawayShaderGlobals : MonoBehaviour
    {
        private static readonly int TargetPosId = Shader.PropertyToID("_CutawayTargetPos");
        private static readonly int CamPosId = Shader.PropertyToID("_CutawayCamPos");
        private static readonly int ParamsId = Shader.PropertyToID("_CutawayParams");
        private static readonly int IndoorCircleParamsId = Shader.PropertyToID("_IndoorCircleParams");
        private static readonly int IndoorCircleNoiseId = Shader.PropertyToID("_IndoorCircleNoise");
        private static readonly int OriginOffsetId = Shader.PropertyToID("_WorldOriginOffset");

        public Camera targetCamera;
        public Transform playerTarget;
        public Vector3 targetOffset = new Vector3(0f, 1.0f, 0f);
        public float cutawayRadius = 1.6f;
        public float ditherBlockSizePx = 2.0f;
        public float fadeSoftness = 0.65f;
        public bool cutawayEnabled = true;

        [Header("Indoor Circular Aperture")]
        public bool indoorCircleActive;
        public float indoorCircleRadius = 6.20f;
        public float indoorCircleFeather = 0.60f;
        public float indoorCircleRimStrength = 0.36f;
        public float indoorCircleNoiseAmp = 1.05f;
        public float indoorCircleNoiseScale = 0.52f;
        public float indoorCircleOffsetY = 2.15f;
        public float indoorIrisSpeed = 4.5f;

        private float _activeWeight = 1f;
        private float _indoorCircleWeight;
        private Vector3 _worldOriginOffset;

        public float IndoorCircleWeight => _indoorCircleWeight;

        public void SetWorldOriginOffset(Vector3 offset)
        {
            _worldOriginOffset = offset;
            Shader.SetGlobalVector(OriginOffsetId, new Vector4(offset.x, offset.y, offset.z, 0f));
        }

        private void OnDisable()
        {
            Shader.SetGlobalVector(IndoorCircleParamsId, Vector4.zero);
            Shader.SetGlobalVector(IndoorCircleNoiseId, Vector4.zero);
        }

        private void LateUpdate()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            if (targetCamera == null || playerTarget == null) return;

            if (Application.isPlaying && Keyboard.current != null)
            {
                if (Keyboard.current.leftBracketKey.isPressed) indoorCircleRadius -= 4.0f * Time.deltaTime;
                if (Keyboard.current.rightBracketKey.isPressed) indoorCircleRadius += 4.0f * Time.deltaTime;
                indoorCircleRadius = Mathf.Clamp(indoorCircleRadius, 2.5f, 12.0f);
            }

            float targetWeight = cutawayEnabled ? 1f : 0f;
            _activeWeight = Mathf.MoveTowards(_activeWeight, targetWeight, Time.deltaTime * 6f);
            _indoorCircleWeight = Mathf.MoveTowards(_indoorCircleWeight, indoorCircleActive ? 1f : 0f, Time.deltaTime * indoorIrisSpeed);
            float eased = _indoorCircleWeight * _indoorCircleWeight * (3f - 2f * _indoorCircleWeight);

            Vector3 targetPos = playerTarget.position + targetOffset;
            Vector3 camPos = targetCamera.transform.position;

            Shader.SetGlobalVector(TargetPosId, new Vector4(targetPos.x, targetPos.y, targetPos.z, 1f));
            Shader.SetGlobalVector(CamPosId, new Vector4(camPos.x, camPos.y, camPos.z, 1f));
            Shader.SetGlobalVector(ParamsId, new Vector4(
                Mathf.Max(0.1f, cutawayRadius), _activeWeight,
                Mathf.Max(1f, ditherBlockSizePx), Mathf.Max(0.05f, fadeSoftness)));
            Shader.SetGlobalVector(IndoorCircleParamsId, new Vector4(
                indoorCircleRadius * eased, eased,
                Mathf.Max(0.02f, indoorCircleFeather), indoorCircleRimStrength));
            Shader.SetGlobalVector(IndoorCircleNoiseId, new Vector4(
                indoorCircleNoiseAmp, indoorCircleNoiseScale, indoorCircleOffsetY, 0f));
            Shader.SetGlobalVector(OriginOffsetId, new Vector4(
                _worldOriginOffset.x, _worldOriginOffset.y, _worldOriginOffset.z, 0f));
        }
    }
}
