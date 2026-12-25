using System.Collections.Generic;
using UnityEngine;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Broadcasts up to 8 foliage bending interactors (player, flying sword, sword qi)
    /// to Xianxia/URP/PixelFoliageLit every LateUpdate with zero per-frame allocations.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class FoliageWindGlobals : MonoBehaviour
    {
        private const int MaxInteractors = 8;
        private static readonly int InteractorsId = Shader.PropertyToID("_FoliageInteractors");
        private static readonly int InteractorCountId = Shader.PropertyToID("_FoliageInteractorCount");

        public Transform primaryTarget;
        public float primaryRadius = 1.45f;
        public float primaryYOffset = 0.55f;

        private static readonly List<(Transform tr, float radius)> ExtraInteractors = new List<(Transform, float)>(MaxInteractors);
        private readonly Vector4[] _buffer = new Vector4[MaxInteractors];

        public static void RegisterInteractor(Transform tr, float radius)
        {
            if (tr == null) return;
            for (int i = 0; i < ExtraInteractors.Count; i++)
                if (ExtraInteractors[i].tr == tr) return;
            if (ExtraInteractors.Count < MaxInteractors - 1)
                ExtraInteractors.Add((tr, radius));
        }

        public static void UnregisterInteractor(Transform tr)
        {
            for (int i = ExtraInteractors.Count - 1; i >= 0; i--)
                if (ExtraInteractors[i].tr == tr) ExtraInteractors.RemoveAt(i);
        }

        private void LateUpdate()
        {
            int count = 0;
            if (primaryTarget != null)
            {
                Vector3 p = primaryTarget.position;
                _buffer[count++] = new Vector4(p.x, p.y + primaryYOffset, p.z, primaryRadius);
            }

            for (int i = ExtraInteractors.Count - 1; i >= 0 && count < MaxInteractors; i--)
            {
                var entry = ExtraInteractors[i];
                if (entry.tr == null) { ExtraInteractors.RemoveAt(i); continue; }
                Vector3 p = entry.tr.position;
                _buffer[count++] = new Vector4(p.x, p.y, p.z, entry.radius);
            }

            Shader.SetGlobalInt(InteractorCountId, count);
            Shader.SetGlobalVectorArray(InteractorsId, _buffer);
        }

        private void OnDisable()
        {
            Shader.SetGlobalInt(InteractorCountId, 0);
        }
    }
}
