using UnityEngine;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Broadcasts camera-to-player cutaway cone and floating-origin offset globals to URP shaders.
    /// </summary>
    public sealed class CutawayShaderGlobals : MonoBehaviour
    {
        private static readonly int TargetPosId = Shader.PropertyToID("_CutawayTargetPos");
        private static readonly int CamPosId = Shader.PropertyToID("_CutawayCamPos");
        private static readonly int ParamsId = Shader.PropertyToID("_CutawayParams");
        private static readonly int OriginOffsetId = Shader.PropertyToID("_WorldOriginOffset");

        public Camera targetCamera;
        public Transform playerTarget;
        public Vector3 targetOffset = new Vector3(0f, 1.0f, 0f);
        public float cutawayRadius = 1.6f;
        public float ditherBlockSizePx = 2.0f;
        public float fadeSoftness = 0.65f;
        public bool cutawayEnabled = true;

        private float _activeWeight = 1f;
        private Vector3 _worldOriginOffset;

        public void SetWorldOriginOffset(Vector3 offset)
        {
            _worldOriginOffset = offset;
            Shader.SetGlobalVector(OriginOffsetId, new Vector4(offset.x, offset.y, offset.z, 0f));
        }

        private void LateUpdate()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            if (targetCamera == null || playerTarget == null)
            {
                return;
            }

            float targetWeight = cutawayEnabled ? 1f : 0f;
            _activeWeight = Mathf.MoveTowards(_activeWeight, targetWeight, Time.deltaTime * 6f);

            Vector3 targetPos = playerTarget.position + targetOffset;
            Vector3 camPos = targetCamera.transform.position;

            Shader.SetGlobalVector(TargetPosId, new Vector4(targetPos.x, targetPos.y, targetPos.z, 1f));
            Shader.SetGlobalVector(CamPosId, new Vector4(camPos.x, camPos.y, camPos.z, 1f));
            Shader.SetGlobalVector(ParamsId, new Vector4(
                Mathf.Max(0.1f, cutawayRadius),
                _activeWeight,
                Mathf.Max(1f, ditherBlockSizePx),
                Mathf.Max(0.05f, fadeSoftness)));
            Shader.SetGlobalVector(OriginOffsetId, new Vector4(
                _worldOriginOffset.x, _worldOriginOffset.y, _worldOriginOffset.z, 0f));
        }
    }
}
