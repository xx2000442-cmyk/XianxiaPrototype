using System;
using UnityEngine;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Serialized transform matrices for the GPU-instanced ink-wash meadow grass sea,
    /// wildflowers, reeds, and root shrubs. Regenerate via M3InkFoliageBuilder or swap freely.
    /// </summary>
    [CreateAssetMenu(menuName = "Xianxia/Environment/Ink Grass Sea Data", fileName = "InkGrassSeaData")]
    public sealed class InkGrassSeaData : ScriptableObject
    {
        public Matrix4x4[] grassMatrices = Array.Empty<Matrix4x4>();
        public Matrix4x4[] flowerMatrices = Array.Empty<Matrix4x4>();
        public Matrix4x4[] reedMatrices = Array.Empty<Matrix4x4>();
        public Matrix4x4[] shrubMatrices = Array.Empty<Matrix4x4>();
        public Bounds worldBounds = new Bounds(Vector3.zero, new Vector3(180f, 30f, 180f));
    }
}
