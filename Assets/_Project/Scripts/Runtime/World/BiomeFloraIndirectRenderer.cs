using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Xianxia.Runtime
{
    /// <summary>
    /// GPU-driven infinite per-biome flora renderer (broadleaf, pine, snow-pine, willow, bamboo, reeds).
    /// Dispatches 2 compute kernels into 5 AppendStructuredBuffers and renders via 9 indirect calls
    /// with zero per-frame CPU allocations and full Floating Origin invariance.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(50)]
    public sealed class BiomeFloraIndirectRenderer : MonoBehaviour
    {
        private const int InstanceStride = 32;
        private const int TreeBufCap = 4096;
        private const int ReedBufCap = 4096;

        private static readonly int IdWorldSeed = Shader.PropertyToID("_WorldSeed");
        private static readonly int IdWorldScales = Shader.PropertyToID("_WorldScales");
        private static readonly int IdWorldSpawnBlend = Shader.PropertyToID("_WorldSpawnBlendRadius");
        private static readonly int IdGridRes = Shader.PropertyToID("_GridRes");
        private static readonly int IdOriginCell = Shader.PropertyToID("_OriginCell");
        private static readonly int IdCellSize = Shader.PropertyToID("_CellSize");
        private static readonly int IdOriginOffsetXZ = Shader.PropertyToID("_OriginOffsetXZ");
        private static readonly int IdCameraPos = Shader.PropertyToID("_CameraPos");
        private static readonly int IdFrustumPlanes = Shader.PropertyToID("_FrustumPlanes");
        private static readonly int IdMaxDist = Shader.PropertyToID("_MaxDist");
        private static readonly int IdFadeStart = Shader.PropertyToID("_FadeStart");
        private static readonly int IdFloraInstances = Shader.PropertyToID("_FloraInstances");
        private static readonly int IdAmbSky = Shader.PropertyToID("_FloraAmbientSky");
        private static readonly int IdAmbEq = Shader.PropertyToID("_FloraAmbientEq");
        private static readonly int IdAmbGnd = Shader.PropertyToID("_FloraAmbientGnd");

        [Header("Swappable Assets")]
        public ComputeShader scatterCompute;
        public InfiniteTerrainManager infiniteTerrain;
        public Mesh trunkMesh, broadleafCanopyMesh, pineCanopyMesh, willowCanopyMesh, bambooCulmMesh, bambooCrownMesh, reedMesh;
        public Material barkMat, broadleafMat, pineMat, willowMat, bambooCulmMat, bambooCrownMat, reedMat;

        [Header("Range & Density")]
        public int treeGridRes = 72;
        public float treeCellSize = 7.5f;
        public float treeMaxDist = 260f;
        public float treeFadeStart = 205f;
        public int reedGridRes = 56;
        public float reedCellSize = 4.2f;
        public float reedMaxDist = 115f;
        public float reedFadeStart = 88f;

        private GraphicsBuffer _bufBroad, _bufPine, _bufWillow, _bufBamboo, _bufReeds;
        private GraphicsBuffer[] _args = new GraphicsBuffer[9];
        private MaterialPropertyBlock[] _mpbs = new MaterialPropertyBlock[5];
        private int _kTrees = -1, _kReeds = -1;
        private readonly Plane[] _planes = new Plane[6];
        private readonly Vector4[] _planeVecs = new Vector4[6];
        private readonly uint[] _argsInit = new uint[5];

        private void OnEnable() => EnsureBuffers();
        private void OnDisable() => ReleaseBuffers();
        private void OnDestroy() => ReleaseBuffers();

        private void Update()
        {
            Camera cam = Application.isPlaying ? Camera.main : null;
#if UNITY_EDITOR
            if (cam == null && SceneView.lastActiveSceneView != null)
                cam = SceneView.lastActiveSceneView.camera;
#endif
            if (cam != null) RenderForCamera(cam);
        }

        public int[] ReadbackCountsForTest()
        {
            var counts = new int[5];
            int[] argIndices = { 0, 2, 4, 6, 8 };
            uint[] tmp = new uint[5];
            for (int i = 0; i < 5; i++)
            {
                var ab = _args[argIndices[i]];
                if (ab != null) { ab.GetData(tmp); counts[i] = (int)tmp[1]; }
            }
            return counts;
        }

        public void RenderForCamera(Camera cam)
        {
            if (cam == null || scatterCompute == null || infiniteTerrain == null) return;
            if (!EnsureBuffers()) return;

            Vector3 camPos = cam.transform.position;
            float groundY = InfiniteTerrainManager.SampleRenderHeight(camPos.x, camPos.z);
            if (camPos.y - groundY > treeMaxDist + 40f) return;

            var cfg = infiniteTerrain.config;
            Vector3 logOff = InfiniteTerrainManager.CurrentOriginOffsetVector;
            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            for (int i = 0; i < 6; i++)
                _planeVecs[i] = new Vector4(_planes[i].normal.x, _planes[i].normal.y, _planes[i].normal.z, _planes[i].distance);

            _bufBroad.SetCounterValue(0);
            _bufPine.SetCounterValue(0);
            _bufWillow.SetCounterValue(0);
            _bufBamboo.SetCounterValue(0);
            _bufReeds.SetCounterValue(0);

            scatterCompute.SetInt(IdWorldSeed, cfg.seed);
            scatterCompute.SetVector(IdWorldScales, new Vector4(cfg.biomeScale, cfg.continentScale, cfg.erosionScale, cfg.ridgeScale));
            scatterCompute.SetFloat(IdWorldSpawnBlend, cfg.spawnBlendRadius);
            scatterCompute.SetVector(IdOriginOffsetXZ, new Vector2(logOff.x, logOff.z));
            scatterCompute.SetVector(IdCameraPos, camPos);
            scatterCompute.SetVectorArray(IdFrustumPlanes, _planeVecs);

            double camLogX = camPos.x + logOff.x;
            double camLogZ = camPos.z + logOff.z;
            int tHalf = treeGridRes / 2;
            scatterCompute.SetInt(IdGridRes, treeGridRes);
            scatterCompute.SetInts(IdOriginCell, Mathf.FloorToInt((float)(camLogX / treeCellSize)) - tHalf, Mathf.FloorToInt((float)(camLogZ / treeCellSize)) - tHalf);
            scatterCompute.SetFloat(IdCellSize, treeCellSize);
            scatterCompute.SetFloat(IdMaxDist, treeMaxDist);
            scatterCompute.SetFloat(IdFadeStart, treeFadeStart);
            scatterCompute.SetBuffer(_kTrees, "_BufBroadleaf", _bufBroad);
            scatterCompute.SetBuffer(_kTrees, "_BufPine", _bufPine);
            scatterCompute.SetBuffer(_kTrees, "_BufWillow", _bufWillow);
            scatterCompute.SetBuffer(_kTrees, "_BufBamboo", _bufBamboo);
            int tg = Mathf.CeilToInt(treeGridRes / 8f);
            scatterCompute.Dispatch(_kTrees, tg, tg, 1);

            int rHalf = reedGridRes / 2;
            scatterCompute.SetInt(IdGridRes, reedGridRes);
            scatterCompute.SetInts(IdOriginCell, Mathf.FloorToInt((float)(camLogX / reedCellSize)) - rHalf, Mathf.FloorToInt((float)(camLogZ / reedCellSize)) - rHalf);
            scatterCompute.SetFloat(IdCellSize, reedCellSize);
            scatterCompute.SetFloat(IdMaxDist, reedMaxDist);
            scatterCompute.SetFloat(IdFadeStart, reedFadeStart);
            scatterCompute.SetBuffer(_kReeds, "_BufReeds", _bufReeds);
            int rg = Mathf.CeilToInt(reedGridRes / 8f);
            scatterCompute.Dispatch(_kReeds, rg, rg, 1);

            Bounds wb = new Bounds(camPos, new Vector3(treeMaxDist * 2.4f, 260f, treeMaxDist * 2.4f));
            Color sky = RenderSettings.ambientSkyColor.linear;
            Color eq = RenderSettings.ambientEquatorColor.linear;
            Color gnd = RenderSettings.ambientGroundColor.linear;

            DrawPair(cam, wb, _bufBroad, 0, trunkMesh, barkMat, 0, broadleafCanopyMesh, broadleafMat, 1, sky, eq, gnd);
            DrawPair(cam, wb, _bufPine, 1, trunkMesh, barkMat, 2, pineCanopyMesh, pineMat, 3, sky, eq, gnd);
            DrawPair(cam, wb, _bufWillow, 2, trunkMesh, barkMat, 4, willowCanopyMesh, willowMat, 5, sky, eq, gnd);
            DrawPair(cam, wb, _bufBamboo, 3, bambooCulmMesh, bambooCulmMat, 6, bambooCrownMesh, bambooCrownMat, 7, sky, eq, gnd);
            DrawOne(cam, wb, _bufReeds, 4, reedMesh, reedMat, 8, sky, eq, gnd);
        }

        private void DrawPair(Camera cam, Bounds wb, GraphicsBuffer buf, int mpbIdx,
            Mesh mA, Material matA, int argA, Mesh mB, Material matB, int argB, Color sky, Color eq, Color gnd)
        {
            var mpb = _mpbs[mpbIdx];
            mpb.SetBuffer(IdFloraInstances, buf);
            mpb.SetColor(IdAmbSky, sky); mpb.SetColor(IdAmbEq, eq); mpb.SetColor(IdAmbGnd, gnd);
            DispatchDraw(cam, wb, buf, mpb, mA, matA, argA);
            DispatchDraw(cam, wb, buf, mpb, mB, matB, argB);
        }

        private void DrawOne(Camera cam, Bounds wb, GraphicsBuffer buf, int mpbIdx,
            Mesh m, Material mat, int argIdx, Color sky, Color eq, Color gnd)
        {
            var mpb = _mpbs[mpbIdx];
            mpb.SetBuffer(IdFloraInstances, buf);
            mpb.SetColor(IdAmbSky, sky); mpb.SetColor(IdAmbEq, eq); mpb.SetColor(IdAmbGnd, gnd);
            DispatchDraw(cam, wb, buf, mpb, m, mat, argIdx);
        }

        private void DispatchDraw(Camera cam, Bounds wb, GraphicsBuffer buf, MaterialPropertyBlock mpb, Mesh mesh, Material mat, int argIdx)
        {
            if (mesh == null || mat == null) return;
            var ab = _args[argIdx];
            _argsInit[0] = mesh.GetIndexCount(0);
            _argsInit[1] = 0u;
            _argsInit[2] = mesh.GetIndexStart(0);
            _argsInit[3] = mesh.GetBaseVertex(0);
            _argsInit[4] = 0u;
            ab.SetData(_argsInit);
            GraphicsBuffer.CopyCount(buf, ab, 4);
            var rp = new RenderParams(mat)
            {
                camera = cam,
                worldBounds = wb,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                matProps = mpb,
                layer = gameObject.layer
            };
            Graphics.RenderMeshIndirect(rp, mesh, ab, 1);
        }

        private bool EnsureBuffers()
        {
#if UNITY_EDITOR
            if (scatterCompute == null)
                scatterCompute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Project/Art/Shaders/BiomeFloraScatter.compute");
#endif
            if (scatterCompute == null) return false;
            if (_kTrees < 0) _kTrees = scatterCompute.FindKernel("ScatterTreesAndBamboo");
            if (_kReeds < 0) _kReeds = scatterCompute.FindKernel("ScatterReeds");
            if (_bufBroad == null) _bufBroad = new GraphicsBuffer(GraphicsBuffer.Target.Append, TreeBufCap, InstanceStride);
            if (_bufPine == null) _bufPine = new GraphicsBuffer(GraphicsBuffer.Target.Append, TreeBufCap, InstanceStride);
            if (_bufWillow == null) _bufWillow = new GraphicsBuffer(GraphicsBuffer.Target.Append, TreeBufCap, InstanceStride);
            if (_bufBamboo == null) _bufBamboo = new GraphicsBuffer(GraphicsBuffer.Target.Append, TreeBufCap, InstanceStride);
            if (_bufReeds == null) _bufReeds = new GraphicsBuffer(GraphicsBuffer.Target.Append, ReedBufCap, InstanceStride);
            for (int i = 0; i < _args.Length; i++)
                if (_args[i] == null) _args[i] = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 1, 20);
            for (int i = 0; i < _mpbs.Length; i++)
                if (_mpbs[i] == null) _mpbs[i] = new MaterialPropertyBlock();
            return true;
        }

        private void ReleaseBuffers()
        {
            _bufBroad?.Release(); _bufBroad = null;
            _bufPine?.Release(); _bufPine = null;
            _bufWillow?.Release(); _bufWillow = null;
            _bufBamboo?.Release(); _bufBamboo = null;
            _bufReeds?.Release(); _bufReeds = null;
            for (int i = 0; i < _args.Length; i++) { _args[i]?.Release(); _args[i] = null; }
        }
    }
}
