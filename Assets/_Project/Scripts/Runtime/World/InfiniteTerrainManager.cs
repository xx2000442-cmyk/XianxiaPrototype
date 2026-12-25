using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Minecraft-style infinite procedural multi-biome chunk streamer with async IJob mesh building,
    /// 4-tier seamless LOD (edge snapping + skirts), pooled chunks, and chunk-aligned Floating Origin.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(40)]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class InfiniteTerrainManager : MonoBehaviour
    {
        private readonly struct ChunkCoord : IEquatable<ChunkCoord>
        {
            public readonly int x, z;
            public ChunkCoord(int x, int z) { this.x = x; this.z = z; }
            public bool Equals(ChunkCoord other) => x == other.x && z == other.z;
            public override bool Equals(object obj) => obj is ChunkCoord c && Equals(c);
            public override int GetHashCode() => HashCode.Combine(x, z);
        }

        private sealed class ChunkEntry
        {
            public ChunkCoord coord;
            public GameObject go;
            public MeshFilter mf;
            public MeshRenderer mr;
            public MeshCollider mc;
            public Mesh mesh;
            public int lod = -1;
            public byte stitchMask;
            public bool hasCollider;
            public bool colliderBaked;
            public bool colliderBaking;
        }

        private struct PendingChunkJob
        {
            public ChunkCoord coord;
            public int lod;
            public byte stitchMask;
            public Mesh.MeshDataArray dataArray;
            public NativeArray<Bounds> outBounds;
            public JobHandle handle;
        }

        private struct PendingColliderJob
        {
            public ChunkCoord coord;
            public Mesh mesh;
            public JobHandle handle;
        }

        private static readonly int IdWorldOriginOffset = Shader.PropertyToID("_WorldOriginOffset");
        private static readonly int[] LodRes = { 64, 32, 16, 8 };

        public static InfiniteTerrainManager Active { get; private set; }
        public static WorldCoord OriginOffset { get; private set; }
        public static Vector3 CurrentOriginOffsetVector => new Vector3((float)OriginOffset.X, 0f, (float)OriginOffset.Z);

        public static WorldSample SampleRenderPoint(float renderX, float renderZ)
        {
            var mgr = Active;
            var cfg = mgr != null ? mgr.config : WorldGenConfig.Default;
            double lx = renderX + OriginOffset.X;
            double lz = renderZ + OriginOffset.Z;
            return XianxiaWorldGen.Evaluate(lx, lz, in cfg);
        }

        public static float SampleRenderHeight(float renderX, float renderZ) => SampleRenderPoint(renderX, renderZ).height;

        [Header("World Generation")]
        public WorldGenConfig config = WorldGenConfig.Default;
        public Material terrainMaterial;
        public Transform worldRoot;
        public Transform followTarget;
        public XianxiaCameraRig cameraRig;
        public VelvetGrassFieldRenderer velvetGrass;
        public FluidWindFieldController fluidWind;

        [Header("Streaming & LOD")]
        public float chunkSize = 64f;
        public int viewRadiusChunks = 8;
        public int colliderRadiusChunks = 1;
        public float skirtDepth = 2.2f;
        public int maxJobsPerFrame = 4;
        public int maxAppliesPerFrame = 2;
        public float floatingOriginThreshold = 512f;

        public XianxiaBiomeId CurrentBiome { get; private set; } = XianxiaBiomeId.JadeMeadow;
        public string CurrentBiomeLabel => XianxiaWorldGen.GetBiomeChineseName(CurrentBiome);
        public Vector2Int CurrentLogicalChunk { get; private set; }
        public int LoadedChunkCount => _activeChunks.Count;
        public int ActiveColliderCount { get; private set; }
        public int PendingJobCount => _pendingJobs.Count;
        public int ChunkTopologyVersion { get; private set; }

        public bool IsChunkLoaded(int cx, int cz) => _activeChunks.ContainsKey(new ChunkCoord(cx, cz));

        public void GetNearSolidBox(out float minX, out float minZ, out float maxX, out float maxZ)
        {
            int cx = CurrentLogicalChunk.x, cz = CurrentLogicalChunk.y;
            if (!IsChunkLoaded(cx, cz)) { minX = maxX = minZ = maxZ = 0f; return; }
            int minCX = cx, maxCX = cx, minCZ = cz, maxCZ = cz;
            bool grew = true;
            int cap = viewRadiusChunks + 1;
            while (grew)
            {
                grew = false;
                if (cx - (minCX - 1) <= cap && AllLoadedZ(minCX - 1, minCZ, maxCZ)) { minCX--; grew = true; }
                if ((maxCX + 1) - cx <= cap && AllLoadedZ(maxCX + 1, minCZ, maxCZ)) { maxCX++; grew = true; }
                if (cz - (minCZ - 1) <= cap && AllLoadedX(minCZ - 1, minCX, maxCX)) { minCZ--; grew = true; }
                if ((maxCZ + 1) - cz <= cap && AllLoadedX(maxCZ + 1, minCX, maxCX)) { maxCZ++; grew = true; }
            }
            minX = minCX * chunkSize;
            minZ = minCZ * chunkSize;
            maxX = (maxCX + 1) * chunkSize;
            maxZ = (maxCZ + 1) * chunkSize;
        }

        private bool AllLoadedZ(int x, int z0, int z1)
        {
            for (int z = z0; z <= z1; z++)
                if (!IsChunkLoaded(x, z)) return false;
            return true;
        }

        private bool AllLoadedX(int z, int x0, int x1)
        {
            for (int x = x0; x <= x1; x++)
                if (!IsChunkLoaded(x, z)) return false;
            return true;
        }

        private readonly Dictionary<ChunkCoord, ChunkEntry> _activeChunks = new Dictionary<ChunkCoord, ChunkEntry>(512);
        private readonly HashSet<ChunkCoord> _inFlight = new HashSet<ChunkCoord>(64);
        private readonly List<PendingChunkJob> _pendingJobs = new List<PendingChunkJob>(64);
        private readonly List<PendingColliderJob> _pendingColliderJobs = new List<PendingColliderJob>(8);
        private readonly Stack<ChunkEntry> _pool = new Stack<ChunkEntry>(128);
        private readonly List<ChunkCoord> _removeList = new List<ChunkCoord>(128);
        private readonly List<(ChunkCoord coord, int missingPrio, int distSq, int lod, byte stitch)> _requestList = new List<(ChunkCoord, int, int, int, byte)>(512);
        private double _lastBiomeLogX = 1e9, _lastBiomeLogZ = 1e9;
        private Transform _chunksRoot;

        private void OnEnable()
        {
            Active = this;
            if (worldRoot == null) worldRoot = transform.parent != null ? transform.parent : transform;
            EnsureChunksRoot();
            Shader.SetGlobalVector(IdWorldOriginOffset, CurrentOriginOffsetVector);
            if (_activeChunks.Count == 0 && terrainMaterial != null && !Application.isPlaying)
                BuildImmediateAround(Vector3.zero, Mathf.Min(viewRadiusChunks, 9));
        }

        private void OnDisable()
        {
            CompleteAndDisposeAllJobs();
            ClearAllChunks();
            if (Active == this) Active = null;
        }

        private void OnDestroy()
        {
            CompleteAndDisposeAllJobs();
            ClearAllChunks();
            if (Active == this) Active = null;
        }

        private void EnsureChunksRoot()
        {
            if (_chunksRoot == null)
            {
                Transform existing = transform.Find("ChunksRoot");
                if (existing != null) _chunksRoot = existing;
                else
                {
                    var go = new GameObject("ChunksRoot");
                    go.transform.SetParent(transform, false);
                    _chunksRoot = go.transform;
                }
            }
            if (_activeChunks.Count == 0 && _pool.Count == 0 && _chunksRoot.childCount > 0)
            {
                for (int i = _chunksRoot.childCount - 1; i >= 0; i--)
                {
                    var child = _chunksRoot.GetChild(i).gameObject;
                    if (Application.isPlaying) Destroy(child); else DestroyImmediate(child);
                }
            }
        }

        private static int ComputeLod(int chebDist)
        {
            if (chebDist <= 2) return 0;
            if (chebDist <= 4) return 1;
            if (chebDist <= 7) return 2;
            return 3;
        }

        private static byte ComputeStitchMask(int cx, int cz, int centerX, int centerZ)
        {
            int selfLod = ComputeLod(Math.Max(Math.Abs(cx - centerX), Math.Abs(cz - centerZ)));
            byte mask = 0;
            if (ComputeLod(Math.Max(Math.Abs(cx - centerX), Math.Abs(cz + 1 - centerZ))) > selfLod) mask |= 1; // +Z
            if (ComputeLod(Math.Max(Math.Abs(cx - centerX), Math.Abs(cz - 1 - centerZ))) > selfLod) mask |= 2; // -Z
            if (ComputeLod(Math.Max(Math.Abs(cx + 1 - centerX), Math.Abs(cz - centerZ))) > selfLod) mask |= 4; // +X
            if (ComputeLod(Math.Max(Math.Abs(cx - 1 - centerX), Math.Abs(cz - centerZ))) > selfLod) mask |= 8; // -X
            return mask;
        }

        public void ResetOriginToZero()
        {
            if (worldRoot != null) worldRoot.position = Vector3.zero;
            OriginOffset = new WorldCoord(0, 0, 0);
            Shader.SetGlobalVector(IdWorldOriginOffset, Vector3.zero);
        }

        public int[] GetLodCounts()
        {
            int[] counts = new int[4];
            foreach (var kv in _activeChunks)
            {
                int l = Mathf.Clamp(kv.Value.lod, 0, 3);
                counts[l]++;
            }
            return counts;
        }

        private void Update()
        {
            Active = this;
            if (terrainMaterial == null) return;
            EnsureChunksRoot();

            Vector3 focus = followTarget != null ? followTarget.position : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
            if (Application.isPlaying)
                TryRebaseOrigin(focus);

            focus = followTarget != null ? followTarget.position : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
            double logX = focus.x + OriginOffset.X;
            double logZ = focus.z + OriginOffset.Z;
            int centerX = (int)Math.Floor(logX / chunkSize);
            int centerZ = (int)Math.Floor(logZ / chunkSize);
            CurrentLogicalChunk = new Vector2Int(centerX, centerZ);
            if ((logX - _lastBiomeLogX) * (logX - _lastBiomeLogX) + (logZ - _lastBiomeLogZ) * (logZ - _lastBiomeLogZ) > 16.0)
            {
                _lastBiomeLogX = logX;
                _lastBiomeLogZ = logZ;
                CurrentBiome = XianxiaWorldGen.Evaluate(logX, logZ, in config).dominantBiome;
            }

            if (!Application.isPlaying) return;

            CompleteFinishedJobs(maxAppliesPerFrame, centerX, centerZ);
            UnloadFarChunks(centerX, centerZ);
            ScheduleNeededChunks(centerX, centerZ, maxJobsPerFrame);
            UpdateCollidersAsync(centerX, centerZ);
        }

        public bool TryForceRebaseForTest()
        {
            if (followTarget == null) return false;
            return TryRebaseOrigin(followTarget.position);
        }

        private bool TryRebaseOrigin(Vector3 renderPos)
        {
            float thr = Mathf.Max(floatingOriginThreshold, chunkSize * 2f);
            if (Mathf.Abs(renderPos.x) < thr && Mathf.Abs(renderPos.z) < thr) return false;

            float shiftX = -Mathf.Floor(renderPos.x / chunkSize) * chunkSize;
            float shiftZ = -Mathf.Floor(renderPos.z / chunkSize) * chunkSize;
            if (Mathf.Abs(shiftX) < 1f && Mathf.Abs(shiftZ) < 1f) return false;

            Vector3 shift = new Vector3(shiftX, 0f, shiftZ);
            OriginOffset = OriginOffset + new WorldCoord(-shiftX, 0.0, -shiftZ);

            if (worldRoot != null) worldRoot.position += shift;
            if (followTarget != null)
            {
                var cc = followTarget.GetComponent<CharacterController>();
                bool ccWas = cc != null && cc.enabled;
                if (ccWas) cc.enabled = false;
                followTarget.position += shift;
                if (ccWas) cc.enabled = true;
            }
            if (cameraRig != null) cameraRig.OnFloatingOriginShift(shift);
            if (fluidWind != null) fluidWind.pavilionObstacle += new Vector4(shiftX, shiftZ, 0f, 0f);
            Shader.SetGlobalVector(IdWorldOriginOffset, CurrentOriginOffsetVector);
            if (velvetGrass != null) velvetGrass.ForceInvalidateMask();
            return true;
        }

        private void CompleteFinishedJobs(int limit, int centerX, int centerZ)
        {
            int applied = 0;
            for (int i = _pendingJobs.Count - 1; i >= 0 && applied < limit; i--)
            {
                var pj = _pendingJobs[i];
                if (!pj.handle.IsCompleted) continue;
                pj.handle.Complete();
                Bounds b = pj.outBounds[0];
                pj.outBounds.Dispose();
                ApplyChunkMesh(pj.coord, pj.lod, pj.stitchMask, pj.dataArray, b, centerX, centerZ, false);
                _inFlight.Remove(pj.coord);
                _pendingJobs.RemoveAt(i);
                applied++;
            }
        }

        private void UnloadFarChunks(int centerX, int centerZ, int maxKeepRadius = -1)
        {
            int keep = maxKeepRadius >= 0 ? maxKeepRadius : (viewRadiusChunks + 1);
            _removeList.Clear();
            foreach (var kv in _activeChunks)
            {
                var c = kv.Key;
                if (Math.Max(Math.Abs(c.x - centerX), Math.Abs(c.z - centerZ)) > keep)
                    _removeList.Add(c);
            }
            for (int i = 0; i < _removeList.Count; i++)
            {
                var c = _removeList[i];
                var entry = _activeChunks[c];
                _activeChunks.Remove(c);
                entry.go.SetActive(false);
                if (entry.mc != null) { entry.mc.enabled = false; entry.hasCollider = false; }
                entry.colliderBaked = false;
                entry.colliderBaking = false;
                _pool.Push(entry);
            }
            if (_removeList.Count > 0) ChunkTopologyVersion++;
        }

        private void ScheduleNeededChunks(int centerX, int centerZ, int maxDispatch)
        {
            if (_pendingJobs.Count >= 24) return;
            _requestList.Clear();
            for (int dz = -viewRadiusChunks; dz <= viewRadiusChunks; dz++)
            {
                for (int dx = -viewRadiusChunks; dx <= viewRadiusChunks; dx++)
                {
                    int cx = centerX + dx, cz = centerZ + dz;
                    var coord = new ChunkCoord(cx, cz);
                    if (_inFlight.Contains(coord)) continue;
                    int cheb = Math.Max(Math.Abs(dx), Math.Abs(dz));
                    int lod = ComputeLod(cheb);
                    byte stitch = ComputeStitchMask(cx, cz, centerX, centerZ);
                    bool exists = _activeChunks.TryGetValue(coord, out var existing);
                    if (exists && existing.lod == lod && existing.stitchMask == stitch)
                        continue;
                    int missingPrio = exists ? 1 : 0; // Voxy priority: fill missing holes before refining stitch/LOD
                    _requestList.Add((coord, missingPrio, dx * dx + dz * dz, lod, stitch));
                }
            }
            if (_requestList.Count == 0) return;
            _requestList.Sort((a, b) =>
            {
                int cmp = a.missingPrio.CompareTo(b.missingPrio);
                return cmp != 0 ? cmp : a.distSq.CompareTo(b.distSq);
            });

            int dispatched = 0;
            for (int i = 0; i < _requestList.Count && dispatched < maxDispatch; i++)
            {
                var req = _requestList[i];
                var dataArray = Mesh.AllocateWritableMeshData(1);
                var outBounds = new NativeArray<Bounds>(1, Allocator.TempJob);
                var job = new ChunkMeshJob
                {
                    chunkOriginX = (double)req.coord.x * chunkSize,
                    chunkOriginZ = (double)req.coord.z * chunkSize,
                    chunkSize = chunkSize,
                    gridRes = LodRes[req.lod],
                    stitchMask = req.stitch,
                    skirtDepth = skirtDepth,
                    config = config,
                    meshData = dataArray[0],
                    outBounds = outBounds
                };
                JobHandle handle = job.Schedule();
                _inFlight.Add(req.coord);
                _pendingJobs.Add(new PendingChunkJob { coord = req.coord, lod = req.lod, stitchMask = req.stitch, dataArray = dataArray, outBounds = outBounds, handle = handle });
                dispatched++;
            }
        }

        public void BuildImmediateAround(Vector3 renderCenter, int maxRadius = -1)
        {
            if (terrainMaterial == null) return;
            Active = this;
            EnsureChunksRoot();
            CompleteAndDisposeAllJobs();
            int radius = maxRadius > 0 ? maxRadius : viewRadiusChunks;
            int centerX = (int)Math.Floor((renderCenter.x + OriginOffset.X) / chunkSize);
            int centerZ = (int)Math.Floor((renderCenter.z + OriginOffset.Z) / chunkSize);
            UnloadFarChunks(centerX, centerZ, radius);
            for (int dz = -radius; dz <= radius; dz++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    int cx = centerX + dx, cz = centerZ + dz;
                    var coord = new ChunkCoord(cx, cz);
                    int lod = ComputeLod(Math.Max(Math.Abs(dx), Math.Abs(dz)));
                    byte stitch = ComputeStitchMask(cx, cz, centerX, centerZ);
                    if (_activeChunks.TryGetValue(coord, out var existing) && existing.lod == lod && existing.stitchMask == stitch)
                        continue;
                    var dataArray = Mesh.AllocateWritableMeshData(1);
                    var outBounds = new NativeArray<Bounds>(1, Allocator.TempJob);
                    new ChunkMeshJob
                    {
                        chunkOriginX = (double)cx * chunkSize, chunkOriginZ = (double)cz * chunkSize,
                        chunkSize = chunkSize, gridRes = LodRes[lod], stitchMask = stitch,
                        skirtDepth = skirtDepth, config = config, meshData = dataArray[0], outBounds = outBounds
                    }.Run();
                    Bounds b = outBounds[0];
                    outBounds.Dispose();
                    ApplyChunkMesh(coord, lod, stitch, dataArray, b, centerX, centerZ, true);
                }
            }
            UpdateColliders(centerX, centerZ);
        }

        private void ApplyChunkMesh(ChunkCoord coord, int lod, byte stitch, Mesh.MeshDataArray dataArray, Bounds bounds, int centerX, int centerZ, bool syncCollider)
        {
            if (!_activeChunks.TryGetValue(coord, out var entry))
            {
                entry = _pool.Count > 0 ? _pool.Pop() : CreateChunkEntry();
                entry.coord = coord;
                _activeChunks[coord] = entry;
                ChunkTopologyVersion++;
            }
            if (entry.colliderBaking) FlushColliderJobFor(entry.mesh);
            entry.lod = lod;
            entry.stitchMask = stitch;
            if (!Application.isPlaying) entry.go.name = $"Chunk_{coord.x}_{coord.z}_L{lod}";
            entry.go.transform.localPosition = new Vector3((float)((double)coord.x * chunkSize), 0f, (float)((double)coord.z * chunkSize));
            entry.go.SetActive(true);
            entry.mr.sharedMaterial = terrainMaterial;
            entry.mr.lightProbeUsage = LightProbeUsage.Off;
            entry.mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            entry.mr.shadowCastingMode = lod <= 1 ? ShadowCastingMode.On : ShadowCastingMode.Off;
            Mesh.ApplyAndDisposeWritableMeshData(dataArray, entry.mesh, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            entry.mesh.bounds = bounds;
            entry.colliderBaked = false;
            entry.colliderBaking = false;
            bool wantCol = Math.Max(Math.Abs(coord.x - centerX), Math.Abs(coord.z - centerZ)) <= colliderRadiusChunks;
            if (syncCollider && wantCol && entry.mc != null)
            {
                entry.mc.sharedMesh = null;
                entry.mc.sharedMesh = entry.mesh;
                entry.mc.enabled = true;
                entry.hasCollider = true;
                entry.colliderBaked = true;
            }
            else if (entry.mc != null) { entry.mc.enabled = false; entry.hasCollider = false; }
        }

        private void FlushColliderJobFor(Mesh mesh)
        {
            for (int i = _pendingColliderJobs.Count - 1; i >= 0; i--)
            {
                if (_pendingColliderJobs[i].mesh != mesh) continue;
                _pendingColliderJobs[i].handle.Complete();
                _pendingColliderJobs.RemoveAt(i);
            }
        }

        private void UpdateCollidersAsync(int centerX, int centerZ)
        {
            int assigned = 0;
            for (int i = _pendingColliderJobs.Count - 1; i >= 0 && assigned < 1; i--)
            {
                var pc = _pendingColliderJobs[i];
                if (!pc.handle.IsCompleted) continue;
                pc.handle.Complete();
                _pendingColliderJobs.RemoveAt(i);
                if (_activeChunks.TryGetValue(pc.coord, out var e) && e.mesh == pc.mesh)
                {
                    e.colliderBaking = false;
                    e.colliderBaked = true;
                    if (Math.Max(Math.Abs(e.coord.x - centerX), Math.Abs(e.coord.z - centerZ)) <= colliderRadiusChunks && e.mc != null)
                    {
                        e.mc.sharedMesh = e.mesh;
                        e.mc.enabled = true;
                        e.hasCollider = true;
                        assigned++;
                    }
                }
            }
            int count = 0, scheduled = _pendingColliderJobs.Count;
            foreach (var kv in _activeChunks)
            {
                var e = kv.Value;
                bool want = Math.Max(Math.Abs(e.coord.x - centerX), Math.Abs(e.coord.z - centerZ)) <= colliderRadiusChunks;
                if (!want && e.hasCollider && e.mc != null) { e.mc.enabled = false; e.hasCollider = false; }
                else if (want && !e.hasCollider && e.colliderBaked && assigned < 1 && e.mc != null)
                {
                    e.mc.sharedMesh = e.mesh; e.mc.enabled = true; e.hasCollider = true; assigned++;
                }
                else if (want && !e.colliderBaked && !e.colliderBaking && scheduled < 2)
                {
                    var j = new BakeChunkColliderJob { meshEntityId = e.mesh.GetEntityId() };
                    _pendingColliderJobs.Add(new PendingColliderJob { coord = e.coord, mesh = e.mesh, handle = j.Schedule() });
                    e.colliderBaking = true;
                    scheduled++;
                }
                if (e.hasCollider) count++;
            }
            ActiveColliderCount = count;
        }

        private void UpdateColliders(int centerX, int centerZ)
        {
            int count = 0;
            foreach (var kv in _activeChunks)
            {
                var e = kv.Value;
                bool want = Math.Max(Math.Abs(e.coord.x - centerX), Math.Abs(e.coord.z - centerZ)) <= colliderRadiusChunks;
                if (want != e.hasCollider && e.mc != null)
                {
                    if (want) { e.mc.sharedMesh = null; e.mc.sharedMesh = e.mesh; e.mc.enabled = true; }
                    else e.mc.enabled = false;
                    e.hasCollider = want;
                }
                if (e.hasCollider) count++;
            }
            ActiveColliderCount = count;
        }

        private ChunkEntry CreateChunkEntry()
        {
            var go = new GameObject("Chunk");
            go.hideFlags = HideFlags.DontSave;
            go.transform.SetParent(_chunksRoot, false);
            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mr.sharedMaterial = terrainMaterial;
            var mc = go.AddComponent<MeshCollider>();
            mc.enabled = false;
            var mesh = new Mesh { name = "ChunkMesh", hideFlags = HideFlags.DontSave };
            mf.sharedMesh = mesh;
            return new ChunkEntry { go = go, mf = mf, mr = mr, mc = mc, mesh = mesh };
        }

        private void CompleteAndDisposeAllJobs()
        {
            for (int i = 0; i < _pendingJobs.Count; i++)
            {
                var pj = _pendingJobs[i];
                pj.handle.Complete();
                if (pj.outBounds.IsCreated) pj.outBounds.Dispose();
                pj.dataArray.Dispose();
            }
            _pendingJobs.Clear();
            _inFlight.Clear();
            for (int i = 0; i < _pendingColliderJobs.Count; i++)
                _pendingColliderJobs[i].handle.Complete();
            _pendingColliderJobs.Clear();
            foreach (var kv in _activeChunks) kv.Value.colliderBaking = false;
        }

        private void ClearAllChunks()
        {
            foreach (var kv in _activeChunks) DestroyEntry(kv.Value);
            _activeChunks.Clear();
            while (_pool.Count > 0) DestroyEntry(_pool.Pop());
            ActiveColliderCount = 0;
        }

        private static void DestroyEntry(ChunkEntry e)
        {
            if (e.mesh != null) { if (Application.isPlaying) Destroy(e.mesh); else DestroyImmediate(e.mesh); }
            if (e.go != null) { if (Application.isPlaying) Destroy(e.go); else DestroyImmediate(e.go); }
        }
    }
}
