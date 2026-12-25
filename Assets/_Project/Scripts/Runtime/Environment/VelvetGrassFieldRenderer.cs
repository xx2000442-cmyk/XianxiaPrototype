using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Xianxia.Runtime
{
    /// <summary>
    /// GPU-driven indirect renderer scattering ~100k+ curved velvet 3D grass blades
    /// matching the seamless painterly 《林剑行》 meadow sea in a single draw call.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(65)]
    public sealed class VelvetGrassFieldRenderer : MonoBehaviour
    {
        private const int InstanceStride = 24;
        private const int HeightMaskRes = 256;

        [Header("Swappable Assets")]
        public ComputeShader scatterCompute;
        public Mesh patchMesh;
        public Material grassMaterial;
        public Terrain terrain;

        [Header("Density & Range")]
        public int gridRes = 152;
        public float cellSize = 0.88f;
        public float maxDistance = 68f;
        public float fadeStart = 38f;

        private GraphicsBuffer _visibleBuffer;
        private GraphicsBuffer _argsBuffer;
        private Texture2D _heightMaskTex;
        private MaterialPropertyBlock _mpb;
        private int _kernel;
        private readonly Plane[] _planes = new Plane[6];
        private readonly Vector4[] _planeVecs = new Vector4[6];
        private readonly uint[] _argsInit = new uint[5];
        private Vector2 _maskCenterXZ;
        private Vector4 _maskBounds; // xy = originXZ, zw = invSizeXZ
        private bool _maskValid;
        private const float RollingMaskSize = 160f;

        public void ForceInvalidateMask() => _maskValid = false;

        private void OnEnable()
        {
            if (terrain == null) terrain = Terrain.activeTerrain;
            EnsureBuffers();
            BakeHeightMask();
        }

        private void OnDisable() => ReleaseAll();
        private void OnDestroy() => ReleaseAll();

        private void Update()
        {
            Camera cam = Application.isPlaying ? Camera.main : null;
#if UNITY_EDITOR
            if (cam == null && SceneView.lastActiveSceneView != null)
                cam = SceneView.lastActiveSceneView.camera;
#endif
            if (cam != null) RenderForCamera(cam);
        }

        public void RenderForCamera(Camera cam)
        {
            if (cam == null || scatterCompute == null || patchMesh == null || grassMaterial == null) return;
            if (terrain == null && InfiniteTerrainManager.Active == null) return;
            if (!EnsureBuffers()) return;

            Vector3 camPos = cam.transform.position;
            if (terrain == null)
            {
                Vector2 cXZ = new Vector2(camPos.x, camPos.z);
                if (!_maskValid || _heightMaskTex == null || (cXZ - _maskCenterXZ).sqrMagnitude > 28f * 28f)
                    BakeRollingProceduralMask(cXZ);
            }
            else if (!_maskValid || _heightMaskTex == null)
            {
                BakeHeightMask();
            }

            Vector3 tPos = terrain != null ? terrain.transform.position : Vector3.zero;
            Vector3 tSize = terrain != null ? terrain.terrainData.size : new Vector3(RollingMaskSize, 120f, RollingMaskSize);
            Vector4 boundsVec = terrain != null ? new Vector4(tPos.x, tPos.z, 1f / tSize.x, 1f / tSize.z) : _maskBounds;

            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            for (int i = 0; i < 6; i++)
                _planeVecs[i] = new Vector4(_planes[i].normal.x, _planes[i].normal.y, _planes[i].normal.z, _planes[i].distance);

            int half = gridRes / 2;
            int originX = Mathf.FloorToInt(camPos.x / cellSize) - half;
            int originZ = Mathf.FloorToInt(camPos.z / cellSize) - half;

            _visibleBuffer.SetCounterValue(0);
            scatterCompute.SetInt("_GridRes", gridRes);
            scatterCompute.SetInts("_OriginCell", originX, originZ);
            scatterCompute.SetFloat("_CellSize", cellSize);
            scatterCompute.SetVector("_TerrainBounds", boundsVec);
            scatterCompute.SetVector("_CameraPos", camPos);
            scatterCompute.SetVectorArray("_FrustumPlanes", _planeVecs);
            scatterCompute.SetFloat("_MaxDist", maxDistance);
            scatterCompute.SetFloat("_FadeStart", fadeStart);
            scatterCompute.SetTexture(_kernel, "_MeadowHeightMaskTex", _heightMaskTex);
            scatterCompute.SetBuffer(_kernel, "_VisibleInstances", _visibleBuffer);

            int groups = Mathf.CeilToInt(gridRes / 8f);
            scatterCompute.Dispatch(_kernel, groups, groups, 1);

            _argsInit[0] = patchMesh.GetIndexCount(0);
            _argsInit[1] = 0u;
            _argsInit[2] = patchMesh.GetIndexStart(0);
            _argsInit[3] = patchMesh.GetBaseVertex(0);
            _argsInit[4] = 0u;
            _argsBuffer.SetData(_argsInit);
            GraphicsBuffer.CopyCount(_visibleBuffer, _argsBuffer, 4);

            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.SetBuffer("_VelvetGrassInstances", _visibleBuffer);

            var rp = new RenderParams(grassMaterial)
            {
                worldBounds = new Bounds(new Vector3(camPos.x, tPos.y + tSize.y * 0.5f, camPos.z), new Vector3(maxDistance * 2.4f, tSize.y + 20f, maxDistance * 2.4f)),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                matProps = _mpb,
                layer = gameObject.layer
            };
            Graphics.RenderMeshIndirect(rp, patchMesh, _argsBuffer, 1);
        }

        private bool EnsureBuffers()
        {
            if (scatterCompute == null) return false;
            _kernel = scatterCompute.FindKernel("ScatterGrass");
            int cap = Mathf.Max(64, gridRes * gridRes);
            if (_visibleBuffer == null || _visibleBuffer.count != cap)
            {
                _visibleBuffer?.Release();
                _visibleBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Append, cap, InstanceStride);
            }
            if (_argsBuffer == null)
            {
                _argsBuffer = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 1, 20);
            }
            return true;
        }

        private void BakeHeightMask()
        {
            if (terrain == null || terrain.terrainData == null) return;
            TerrainData td = terrain.terrainData;
            Vector3 tPos = terrain.transform.position;
            Vector3 tSize = td.size;
            int amRes = td.alphamapResolution;
            float[,,] am = td.GetAlphamaps(0, 0, amRes, amRes);

            if (_heightMaskTex != null)
            {
                if (Application.isPlaying) Destroy(_heightMaskTex); else DestroyImmediate(_heightMaskTex);
            }
            _heightMaskTex = new Texture2D(HeightMaskRes, HeightMaskRes, TextureFormat.RGHalf, false, true)
            {
                name = "MeadowHeightMaskTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color[HeightMaskRes * HeightMaskRes];
            float inv = 1f / (HeightMaskRes - 1);
            for (int iz = 0; iz < HeightMaskRes; iz++)
            {
                float vz = iz * inv;
                float wz = tPos.z + vz * tSize.z;
                int az = Mathf.Clamp(Mathf.RoundToInt(vz * (amRes - 1)), 0, amRes - 1);
                for (int ix = 0; ix < HeightMaskRes; ix++)
                {
                    float ux = ix * inv;
                    float wx = tPos.x + ux * tSize.x;
                    int ax = Mathf.Clamp(Mathf.RoundToInt(ux * (amRes - 1)), 0, amRes - 1);

                    float wy = terrain.SampleHeight(new Vector3(wx, 0f, wz)) + tPos.y;
                    float grassW = am[az, ax, 0];
                    // Strictly exclude courtyard & Alchemy Hall plateau (30.8m x 24.8m)
                    if (Mathf.Abs(wx) < 15.6f && Mathf.Abs(wz) < 12.6f) grassW = 0f;
                    pixels[iz * HeightMaskRes + ix] = new Color(wy, grassW, 0f, 1f);
                }
            }
            _heightMaskTex.SetPixels(pixels);
            _heightMaskTex.Apply(false, false);
            _maskValid = true;
        }

        private void BakeRollingProceduralMask(Vector2 centerXZ)
        {
            var mgr = InfiniteTerrainManager.Active;
            if (mgr == null) return;
            if (_heightMaskTex == null)
            {
                _heightMaskTex = new Texture2D(HeightMaskRes, HeightMaskRes, TextureFormat.RGHalf, false, true)
                {
                    name = "MeadowHeightMaskTex",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };
            }
            float half = RollingMaskSize * 0.5f;
            float ox = centerXZ.x - half, oz = centerXZ.y - half;
            _maskCenterXZ = centerXZ;
            _maskBounds = new Vector4(ox, oz, 1f / RollingMaskSize, 1f / RollingMaskSize);

            var cfg = mgr.config;
            Vector3 logOff = InfiniteTerrainManager.CurrentOriginOffsetVector;
            var pixels = new Color[HeightMaskRes * HeightMaskRes];
            float inv = 1f / (HeightMaskRes - 1);
            for (int iz = 0; iz < HeightMaskRes; iz++)
            {
                float rz = oz + iz * inv * RollingMaskSize;
                double lz = rz + logOff.z;
                for (int ix = 0; ix < HeightMaskRes; ix++)
                {
                    float rx = ox + ix * inv * RollingMaskSize;
                    double lx = rx + logOff.x;
                    var s = Xianxia.Core.XianxiaWorldGen.Evaluate(lx, lz, in cfg);
                    Xianxia.Core.XianxiaWorldGen.EvaluateNormal(lx, lz, in cfg, 1.2f, out _, out float ny, out _);
                    float mask = Mathf.Clamp01(s.wMeadow + s.wBamboo * 0.65f);
                    if (ny < 0.78f || s.pathMask > 0.25f) mask = 0f;
                    else mask *= Mathf.SmoothStep(0.78f, 0.90f, ny) * (1f - Mathf.SmoothStep(0.10f, 0.28f, s.pathMask));
                    if (System.Math.Abs(lx) < 15.6 && System.Math.Abs(lz) < 12.6) mask = 0f;
                    pixels[iz * HeightMaskRes + ix] = new Color(s.height, mask, 0f, 1f);
                }
            }
            _heightMaskTex.SetPixels(pixels);
            _heightMaskTex.Apply(false, false);
            _maskValid = true;
        }

        private void ReleaseAll()
        {
            _visibleBuffer?.Release(); _visibleBuffer = null;
            _argsBuffer?.Release(); _argsBuffer = null;
            _maskValid = false;
            if (_heightMaskTex != null)
            {
                if (Application.isPlaying) Destroy(_heightMaskTex); else DestroyImmediate(_heightMaskTex);
                _heightMaskTex = null;
            }
        }
    }
}
