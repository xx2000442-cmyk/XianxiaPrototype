using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Xianxia.Core;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Xianxia.Runtime
{
    /// <summary>
    /// Voxy-inspired GPU-driven ultra-distant terrain clipmap (450m ~ 8.2km).
    /// Bakes a 4-slice Texture2DArray on GPU compute only when moving >= 256m, culls 208 tiles
    /// on GPU (near solid box + frustum planes), and draws all distant mountains in 1 Indirect Draw.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(45)]
    public sealed class DistantTerrainClipmapRenderer : MonoBehaviour
    {
        private const int ClipTexRes = 256;
        private const int ClipSlices = 4;
        private const int TileGridRes = 16;
        private const int NearMaskRes = 32;
        private const float AnchorSnapMeters = 256f;

        [StructLayout(LayoutKind.Sequential)]
        private struct TileSpec
        {
            public Vector2 relAnchorMinXZ;
            public float tileSize;
            public uint ringAndStitch;
        }

        private static readonly int IdOutHeightOnly = Shader.PropertyToID("_OutHeightOnly");
        private static readonly int IdOutBiomeWeights = Shader.PropertyToID("_OutBiomeWeights");
        private static readonly int IdInHeightOnly = Shader.PropertyToID("_InHeightOnly");
        private static readonly int IdOutHeightNormal = Shader.PropertyToID("_OutHeightNormal");
        private static readonly int IdClipAnchorLogXZ = Shader.PropertyToID("_ClipAnchorLogXZ");
        private static readonly int IdClipTexRes = Shader.PropertyToID("_ClipTexRes");
        private static readonly int IdWorldSeed = Shader.PropertyToID("_WorldSeed");
        private static readonly int IdWorldScales = Shader.PropertyToID("_WorldScales");
        private static readonly int IdWorldSpawnBlend = Shader.PropertyToID("_WorldSpawnBlendRadius");

        private static readonly int IdAllTiles = Shader.PropertyToID("_AllTiles");
        private static readonly int IdVisibleTiles = Shader.PropertyToID("_VisibleTiles");
        private static readonly int IdAnchorRenderPos = Shader.PropertyToID("_AnchorRenderPos");
        private static readonly int IdAnchorLogXZ = Shader.PropertyToID("_AnchorLogXZ");
        private static readonly int IdNearSolidBoxLog = Shader.PropertyToID("_NearSolidBoxLog");
        private static readonly int IdFrustumPlanes = Shader.PropertyToID("_FrustumPlanes");
        private static readonly int IdTileCount = Shader.PropertyToID("_TileCount");
        private static readonly int IdEnableFrustumCull = Shader.PropertyToID("_EnableFrustumCull");

        private static readonly int IdClipHeightNormalTex = Shader.PropertyToID("_ClipHeightNormalTex");
        private static readonly int IdClipBiomeTex = Shader.PropertyToID("_ClipBiomeTex");
        private static readonly int IdNearChunkMaskTex = Shader.PropertyToID("_NearChunkMaskTex");
        private static readonly int IdNearChunkMaskParams = Shader.PropertyToID("_NearChunkMaskParams");
        private static readonly int IdClipAmbientSky = Shader.PropertyToID("_ClipAmbientSky");
        private static readonly int IdClipAmbientEq = Shader.PropertyToID("_ClipAmbientEq");
        private static readonly int IdClipAmbientGnd = Shader.PropertyToID("_ClipAmbientGnd");

        [Header("Swappable GPU Assets")]
        public ComputeShader bakeCompute;
        public ComputeShader cullCompute;
        public Material distantMaterial;
        public InfiniteTerrainManager infiniteTerrain;

        public RenderTexture HeightOnlyRT => _heightOnlyRT;
        public Vector2 SnappedAnchorLogXZ => _anchorLogXZ;
        public int TileCount => _tileCount;
        public int BakeCount { get; private set; }
        public int LastMaskUpdateVersion => _lastMaskVersion;

        private Mesh _tileMesh;
        private GraphicsBuffer _allTilesBuf, _visibleTilesBuf, _argsBuf;
        private RenderTexture _heightOnlyRT, _heightNormalRT, _biomeWeightsRT;
        private Texture2D _nearMaskTex;
        private MaterialPropertyBlock _mpb;
        private int _kBakeH = -1, _kBakeN = -1, _kCull = -1, _tileCount;
        private int _lastMaskVersion = -1, _lastMaskCX = int.MinValue, _lastMaskCZ = int.MinValue;
        private int _lastSeed = int.MinValue;
        private Vector2 _anchorLogXZ;
        private bool _clipValid;
        private readonly Plane[] _planes = new Plane[6];
        private readonly Vector4[] _planeVecs = new Vector4[6];
        private readonly uint[] _argsInit = new uint[5];
        private readonly Color32[] _maskPixels = new Color32[NearMaskRes * NearMaskRes];

        private void OnEnable()
        {
            if (infiniteTerrain == null) infiniteTerrain = GetComponentInParent<InfiniteTerrainManager>() ?? FindAnyObjectByType<InfiniteTerrainManager>();
            EnsureResources();
        }

        private void OnDisable() => ReleaseResources();
        private void OnDestroy() => ReleaseResources();

        public void ForceRebakeImmediate()
        {
            _clipValid = false;
            _lastMaskVersion = -1;
        }

        private void Update()
        {
            Camera cam = Application.isPlaying ? Camera.main : null;
#if UNITY_EDITOR
            if (cam == null && SceneView.lastActiveSceneView != null)
                cam = SceneView.lastActiveSceneView.camera;
#endif
            if (cam != null) RenderForCamera(cam);
        }

        public void RenderForCamera(Camera cam, bool enableFrustumCull = true)
        {
            if (cam == null || distantMaterial == null || infiniteTerrain == null) return;
            if (!EnsureResources()) return;

            var cfg = infiniteTerrain.config;
            Vector3 logOff = InfiniteTerrainManager.CurrentOriginOffsetVector;
            Vector3 camPos = cam.transform.position;
            double camLogX = camPos.x + logOff.x;
            double camLogZ = camPos.z + logOff.z;
            Vector2 snap = new Vector2(
                (float)(Math.Round(camLogX / AnchorSnapMeters) * AnchorSnapMeters),
                (float)(Math.Round(camLogZ / AnchorSnapMeters) * AnchorSnapMeters));

            if (!_clipValid || cfg.seed != _lastSeed || (snap - _anchorLogXZ).sqrMagnitude > 1f)
            {
                _anchorLogXZ = snap;
                _lastSeed = cfg.seed;
                BakeClipmapGpu(in cfg);
            }

            Vector2Int centerChunk = infiniteTerrain.CurrentLogicalChunk;
            if (infiniteTerrain.ChunkTopologyVersion != _lastMaskVersion ||
                centerChunk.x != _lastMaskCX || centerChunk.y != _lastMaskCZ)
            {
                UpdateNearChunkMask(centerChunk.x, centerChunk.y);
            }

            Vector3 anchorRenderPos = new Vector3(_anchorLogXZ.x - logOff.x, 0f, _anchorLogXZ.y - logOff.z);
            infiniteTerrain.GetNearSolidBox(out float sMinX, out float sMinZ, out float sMaxX, out float sMaxZ);

            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            for (int i = 0; i < 6; i++)
                _planeVecs[i] = new Vector4(_planes[i].normal.x, _planes[i].normal.y, _planes[i].normal.z, _planes[i].distance);

            _visibleTilesBuf.SetCounterValue(0);
            cullCompute.SetBuffer(_kCull, IdAllTiles, _allTilesBuf);
            cullCompute.SetBuffer(_kCull, IdVisibleTiles, _visibleTilesBuf);
            cullCompute.SetVector(IdAnchorRenderPos, anchorRenderPos);
            cullCompute.SetVector(IdAnchorLogXZ, _anchorLogXZ);
            cullCompute.SetVector(IdNearSolidBoxLog, new Vector4(sMinX, sMinZ, sMaxX, sMaxZ));
            cullCompute.SetVectorArray(IdFrustumPlanes, _planeVecs);
            cullCompute.SetInt(IdTileCount, _tileCount);
            cullCompute.SetInt(IdEnableFrustumCull, enableFrustumCull ? 1 : 0);
            cullCompute.Dispatch(_kCull, Mathf.CeilToInt(_tileCount / 64f), 1, 1);

            _argsInit[0] = _tileMesh.GetIndexCount(0);
            _argsInit[1] = 0u;
            _argsInit[2] = _tileMesh.GetIndexStart(0);
            _argsInit[3] = _tileMesh.GetBaseVertex(0);
            _argsInit[4] = 0u;
            _argsBuf.SetData(_argsInit);
            GraphicsBuffer.CopyCount(_visibleTilesBuf, _argsBuf, 4);

            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            _mpb.SetBuffer(IdVisibleTiles, _visibleTilesBuf);
            _mpb.SetTexture(IdClipHeightNormalTex, _heightNormalRT);
            _mpb.SetTexture(IdClipBiomeTex, _biomeWeightsRT);
            _mpb.SetTexture(IdNearChunkMaskTex, _nearMaskTex);
            _mpb.SetVector(IdAnchorRenderPos, anchorRenderPos);
            _mpb.SetVector(IdNearSolidBoxLog, new Vector4(sMinX, sMinZ, sMaxX, sMaxZ));
            _mpb.SetColor(IdClipAmbientSky, RenderSettings.ambientSkyColor.linear);
            _mpb.SetColor(IdClipAmbientEq, RenderSettings.ambientEquatorColor.linear);
            _mpb.SetColor(IdClipAmbientGnd, RenderSettings.ambientGroundColor.linear);
            _mpb.SetVector(IdNearChunkMaskParams, new Vector4(centerChunk.x - NearMaskRes / 2, centerChunk.y - NearMaskRes / 2, NearMaskRes, infiniteTerrain.chunkSize));

            var rp = new RenderParams(distantMaterial)
            {
                camera = cam,
                worldBounds = new Bounds(anchorRenderPos + new Vector3(0f, 45f, 0f), new Vector3(17000f, 360f, 17000f)),
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                matProps = _mpb,
                layer = gameObject.layer
            };
            Graphics.RenderMeshIndirect(rp, _tileMesh, _argsBuf, 1);
        }

        private void BakeClipmapGpu(in WorldGenConfig cfg)
        {
            bakeCompute.SetInt(IdWorldSeed, cfg.seed);
            bakeCompute.SetVector(IdWorldScales, new Vector4(cfg.biomeScale, cfg.continentScale, cfg.erosionScale, cfg.ridgeScale));
            bakeCompute.SetFloat(IdWorldSpawnBlend, cfg.spawnBlendRadius);
            bakeCompute.SetVector(IdClipAnchorLogXZ, _anchorLogXZ);
            bakeCompute.SetInt(IdClipTexRes, ClipTexRes);

            int groups = Mathf.CeilToInt(ClipTexRes / 8f);
            bakeCompute.SetTexture(_kBakeH, IdOutHeightOnly, _heightOnlyRT);
            bakeCompute.SetTexture(_kBakeH, IdOutBiomeWeights, _biomeWeightsRT);
            bakeCompute.Dispatch(_kBakeH, groups, groups, ClipSlices);

            bakeCompute.SetTexture(_kBakeN, IdInHeightOnly, _heightOnlyRT);
            bakeCompute.SetTexture(_kBakeN, IdOutHeightNormal, _heightNormalRT);
            bakeCompute.Dispatch(_kBakeN, groups, groups, ClipSlices);

            _clipValid = true;
            BakeCount++;
        }

        private void UpdateNearChunkMask(int centerX, int centerZ)
        {
            int ox = centerX - NearMaskRes / 2;
            int oz = centerZ - NearMaskRes / 2;
            for (int iz = 0; iz < NearMaskRes; iz++)
            {
                int row = iz * NearMaskRes;
                int cz = oz + iz;
                for (int ix = 0; ix < NearMaskRes; ix++)
                {
                    bool loaded = infiniteTerrain.IsChunkLoaded(ox + ix, cz);
                    byte v = loaded ? (byte)255 : (byte)0;
                    _maskPixels[row + ix] = new Color32(v, v, v, 255);
                }
            }
            _nearMaskTex.SetPixels32(_maskPixels);
            _nearMaskTex.Apply(false, false);
            _lastMaskVersion = infiniteTerrain.ChunkTopologyVersion;
            _lastMaskCX = centerX;
            _lastMaskCZ = centerZ;
        }

        private bool EnsureResources()
        {
#if UNITY_EDITOR
            if (bakeCompute == null) bakeCompute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Project/Art/Shaders/DistantClipmapBake.compute");
            if (cullCompute == null) cullCompute = AssetDatabase.LoadAssetAtPath<ComputeShader>("Assets/_Project/Art/Shaders/DistantClipmapCull.compute");
#endif
            if (bakeCompute == null || cullCompute == null) return false;
            if (_kBakeH < 0) _kBakeH = bakeCompute.FindKernel("BakeClipmapHeight");
            if (_kBakeN < 0) _kBakeN = bakeCompute.FindKernel("BakeClipmapNormals");
            if (_kCull < 0) _kCull = cullCompute.FindKernel("CullClipmapTiles");

            if (_heightOnlyRT == null) _heightOnlyRT = CreateClipArray("ClipHeightOnlyRT", GraphicsFormat.R32_SFloat);
            if (_heightNormalRT == null) _heightNormalRT = CreateClipArray("ClipHeightNormalRT", GraphicsFormat.R16G16B16A16_SFloat);
            if (_biomeWeightsRT == null) _biomeWeightsRT = CreateClipArray("ClipBiomeWeightsRT", GraphicsFormat.R8G8B8A8_UNorm);
            if (_nearMaskTex == null)
            {
                _nearMaskTex = new Texture2D(NearMaskRes, NearMaskRes, TextureFormat.R8, false, true)
                {
                    name = "NearChunkMaskTex",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
            }
            if (_tileMesh == null) _tileMesh = BuildUnitTileMesh();
            if (_allTilesBuf == null) BuildTileListBuffer();
            if (_visibleTilesBuf == null) _visibleTilesBuf = new GraphicsBuffer(GraphicsBuffer.Target.Append, _tileCount, 16);
            if (_argsBuf == null) _argsBuf = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 1, 20);
            return true;
        }

        private static RenderTexture CreateClipArray(string name, GraphicsFormat fmt)
        {
            var rt = new RenderTexture(ClipTexRes, ClipTexRes, 0, fmt)
            {
                name = name,
                dimension = TextureDimension.Tex2DArray,
                volumeDepth = ClipSlices,
                enableRandomWrite = true,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
                autoGenerateMips = false,
                hideFlags = HideFlags.HideAndDontSave
            };
            rt.Create();
            return rt;
        }

        private static Mesh BuildUnitTileMesh()
        {
            const int res = TileGridRes;
            const int side = res + 1;
            var verts = new Vector3[side * side];
            var uvs = new Vector2[verts.Length];
            var tris = new int[res * res * 6];
            float inv = 1f / res;

            for (int iz = 0; iz <= res; iz++)
            {
                for (int ix = 0; ix <= res; ix++)
                {
                    int k = iz * side + ix;
                    verts[k] = new Vector3(ix * inv, 0f, iz * inv);
                    uvs[k] = new Vector2(ix, iz);
                }
            }
            int idx = 0;
            for (int iz = 0; iz < res; iz++)
            {
                int row = iz * side;
                for (int ix = 0; ix < res; ix++)
                {
                    int i00 = row + ix, i10 = i00 + 1, i01 = i00 + side, i11 = i01 + 1;
                    tris[idx++] = i00; tris[idx++] = i01; tris[idx++] = i11;
                    tris[idx++] = i00; tris[idx++] = i11; tris[idx++] = i10;
                }
            }
            var mesh = new Mesh { name = "DistantClipmapUnitTile", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(verts); mesh.SetUVs(0, uvs); mesh.SetTriangles(tris, 0);
            mesh.bounds = new Bounds(new Vector3(0.5f, 0f, 0.5f), new Vector3(1.5f, 200f, 1.5f));
            return mesh;
        }

        private void BuildTileListBuffer()
        {
            var list = new List<TileSpec>(208);
            for (uint ring = 0; ring < ClipSlices; ring++)
            {
                float tileSize = 256f * (1 << (int)ring);
                for (int tz = -4; tz < 4; tz++)
                {
                    for (int tx = -4; tx < 4; tx++)
                    {
                        if (ring > 0 && tx >= -2 && tx < 2 && tz >= -2 && tz < 2) continue;
                        uint stitch = 0u;
                        if (ring < ClipSlices - 1)
                        {
                            if (tz == 3) stitch |= 1u;
                            if (tz == -4) stitch |= 2u;
                            if (tx == 3) stitch |= 4u;
                            if (tx == -4) stitch |= 8u;
                        }
                        list.Add(new TileSpec
                        {
                            relAnchorMinXZ = new Vector2(tx * tileSize, tz * tileSize),
                            tileSize = tileSize,
                            ringAndStitch = ring | (stitch << 2)
                        });
                    }
                }
            }
            _tileCount = list.Count;
            _allTilesBuf = new GraphicsBuffer(GraphicsBuffer.Target.Structured, _tileCount, 16);
            _allTilesBuf.SetData(list);
        }

        private void ReleaseResources()
        {
            _allTilesBuf?.Release(); _allTilesBuf = null;
            _visibleTilesBuf?.Release(); _visibleTilesBuf = null;
            _argsBuf?.Release(); _argsBuf = null;
            _clipValid = false; _lastMaskVersion = -1;
            ReleaseRT(ref _heightOnlyRT); ReleaseRT(ref _heightNormalRT); ReleaseRT(ref _biomeWeightsRT);
            if (_nearMaskTex != null) { if (Application.isPlaying) Destroy(_nearMaskTex); else DestroyImmediate(_nearMaskTex); _nearMaskTex = null; }
            if (_tileMesh != null) { if (Application.isPlaying) Destroy(_tileMesh); else DestroyImmediate(_tileMesh); _tileMesh = null; }
        }

        private static void ReleaseRT(ref RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            if (Application.isPlaying) Destroy(rt); else DestroyImmediate(rt);
            rt = null;
        }
    }
}
