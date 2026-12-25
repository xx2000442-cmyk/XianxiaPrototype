using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Zero-allocation GPU-instanced renderer for the ink-wash meadow grass sea,
    /// wildflowers, lakeside reeds, and root shrubs (swappable assets in Inspector).
    /// </summary>
    [ExecuteAlways]
    public sealed class InkGrassSeaRenderer : MonoBehaviour
    {
        private const int BatchLimit = 1023;

        [Header("Swappable Data & Meshes")]
        public InkGrassSeaData data;
        public Mesh grassMesh;
        public Mesh reedMesh;

        [Header("Swappable Materials")]
        public Material grassMat;
        public Material flowerMat;
        public Material reedMat;
        public Material shrubMat;

        [Header("Rendering")]
        public ShadowCastingMode castShadows = ShadowCastingMode.Off;
        public bool receiveShadows = true;

        private readonly Matrix4x4[] _chunk = new Matrix4x4[BatchLimit];

        private void Update()
        {
            if (data == null) return;
            Vector3 offset = transform.position;
            if (offset.sqrMagnitude > 240f * 240f) return;
            DrawGroup(data.grassMatrices, grassMesh, grassMat, offset);
            DrawGroup(data.flowerMatrices, grassMesh, flowerMat, offset);
            DrawGroup(data.reedMatrices, reedMesh != null ? reedMesh : grassMesh, reedMat, offset);
            DrawGroup(data.shrubMatrices, grassMesh, shrubMat, offset);
        }

        private void DrawGroup(Matrix4x4[] matrices, Mesh mesh, Material mat, Vector3 offset)
        {
            if (matrices == null || matrices.Length == 0 || mesh == null || mat == null) return;
            Bounds wb = data.worldBounds;
            wb.center += offset;
            var rp = new RenderParams(mat)
            {
                worldBounds = wb,
                shadowCastingMode = castShadows,
                receiveShadows = receiveShadows,
                layer = gameObject.layer
            };

            bool shifted = offset.sqrMagnitude > 1e-4f;
            int total = matrices.Length;
            for (int offsetIdx = 0; offsetIdx < total; offsetIdx += BatchLimit)
            {
                int count = Mathf.Min(BatchLimit, total - offsetIdx);
                Array.Copy(matrices, offsetIdx, _chunk, 0, count);
                if (shifted)
                {
                    for (int i = 0; i < count; i++)
                    {
                        _chunk[i].m03 += offset.x;
                        _chunk[i].m13 += offset.y;
                        _chunk[i].m23 += offset.z;
                    }
                }
                Graphics.RenderMeshInstanced(rp, mesh, 0, _chunk, count);
            }
        }
    }
}
