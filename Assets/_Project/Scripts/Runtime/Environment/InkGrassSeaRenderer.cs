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
            DrawGroup(data.grassMatrices, grassMesh, grassMat);
            DrawGroup(data.flowerMatrices, grassMesh, flowerMat);
            DrawGroup(data.reedMatrices, reedMesh != null ? reedMesh : grassMesh, reedMat);
            DrawGroup(data.shrubMatrices, grassMesh, shrubMat);
        }

        private void DrawGroup(Matrix4x4[] matrices, Mesh mesh, Material mat)
        {
            if (matrices == null || matrices.Length == 0 || mesh == null || mat == null) return;
            var rp = new RenderParams(mat)
            {
                worldBounds = data.worldBounds,
                shadowCastingMode = castShadows,
                receiveShadows = receiveShadows,
                layer = gameObject.layer
            };

            int total = matrices.Length;
            for (int offset = 0; offset < total; offset += BatchLimit)
            {
                int count = Mathf.Min(BatchLimit, total - offset);
                Array.Copy(matrices, offset, _chunk, 0, count);
                Graphics.RenderMeshInstanced(rp, mesh, 0, _chunk, count);
            }
        }
    }
}
