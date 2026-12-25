using System.Collections.Generic;
using UnityEngine;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Pools up to 16 collectible Five-Element spirit herb nodes around the player across infinite chunks.
    /// Parented under worldRoot so nodes rebase seamlessly with Floating Origin.
    /// </summary>
    [DefaultExecutionOrder(52)]
    public sealed class InfiniteBiomeHerbSpawner : MonoBehaviour
    {
        private const int MaxPool = 16;

        public InfiniteTerrainManager infiniteTerrain;
        public PlayerInteractionController interactor;
        public Material stoneMat;
        public Material lotusMat;
        public Material dewMat;
        public Material lingzhiMat;
        public Material ginsengMat;

        private readonly List<HerbSlot> _pool = new List<HerbSlot>(MaxPool);
        private Vector2Int _lastChunk = new Vector2Int(int.MinValue, int.MinValue);
        private Transform _root;

        private sealed class HerbSlot
        {
            public GameObject go;
            public GameObject vis;
            public SpiritHerbNode node;
            public Renderer[] colorRenderers;
        }

        public int ActiveHerbCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _pool.Count; i++)
                    if (_pool[i].go != null && _pool[i].go.activeSelf) n++;
                return n;
            }
        }

        public string GetActiveSummary()
        {
            int l = 0, d = 0, f = 0, g = 0;
            for (int i = 0; i < _pool.Count; i++)
            {
                if (_pool[i].go == null || !_pool[i].go.activeSelf) continue;
                switch (_pool[i].node.herbId)
                {
                    case "herb_water_dew": d++; break;
                    case "herb_fire_lingzhi": f++; break;
                    case "herb_earth_ginseng": g++; break;
                    default: l++; break;
                }
            }
            return $"ActiveHerbs={l + d + f + g} (莲={l} 露={d} 芝={f} 参={g})";
        }

        private void Start()
        {
            if (infiniteTerrain == null) infiniteTerrain = GetComponentInParent<InfiniteTerrainManager>() ?? FindAnyObjectByType<InfiniteTerrainManager>();
            if (interactor == null) interactor = FindAnyObjectByType<PlayerInteractionController>();
            EnsurePool();
            Vector3 p = infiniteTerrain != null && infiniteTerrain.followTarget != null ? infiniteTerrain.followTarget.position : Vector3.zero;
            RefreshAround(p);
        }

        private void Update()
        {
            if (!Application.isPlaying || infiniteTerrain == null) return;
            Vector2Int cc = infiniteTerrain.CurrentLogicalChunk;
            if (cc != _lastChunk)
            {
                Vector3 p = infiniteTerrain.followTarget != null ? infiniteTerrain.followTarget.position : Vector3.zero;
                RefreshAround(p);
            }
        }

        public void RefreshAround(Vector3 renderPos)
        {
            if (infiniteTerrain == null) infiniteTerrain = GetComponentInParent<InfiniteTerrainManager>() ?? FindAnyObjectByType<InfiniteTerrainManager>();
            if (interactor == null) interactor = FindAnyObjectByType<PlayerInteractionController>();
            if (infiniteTerrain == null) return;
            EnsurePool();

            Vector3 logOff = InfiniteTerrainManager.CurrentOriginOffsetVector;
            float cs = infiniteTerrain.chunkSize;
            int centerX = Mathf.FloorToInt((renderPos.x + logOff.x) / cs);
            int centerZ = Mathf.FloorToInt((renderPos.z + logOff.z) / cs);
            _lastChunk = new Vector2Int(centerX, centerZ);
            var cfg = infiniteTerrain.config;

            int used = 0;
            for (int dz = -2; dz <= 2 && used < MaxPool; dz++)
            {
                for (int dx = -2; dx <= 2 && used < MaxPool; dx++)
                {
                    int cx = centerX + dx, cz = centerZ + dz;
                    float h0 = Hash01(cx * 73856093 ^ cz * 19349663 ^ cfg.seed);
                    float h1 = Hash01(cx * 83492791 ^ cz * 297121507 ^ (cfg.seed + 17));
                    double lx = (cx + 0.18 + h0 * 0.64) * cs;
                    double lz = (cz + 0.18 + h1 * 0.64) * cs;
                    if (lx * lx + lz * lz < 42.0 * 42.0) continue;

                    WorldSample s = XianxiaWorldGen.Evaluate(lx, lz, in cfg);
                    if (s.height < -1.2f || s.pathMask >= 0.25f) continue;
                    XianxiaWorldGen.EvaluateNormal(lx, lz, in cfg, 1.2f, out _, out float ny, out _);
                    if (ny <= 0.84f) continue;

                    var (id, name, mat, col) = s.dominantBiome switch
                    {
                        XianxiaBiomeId.BambooValley => ("herb_water_dew", "凝露草", dewMat, new Color(0.32f, 0.78f, 1.0f)),
                        XianxiaBiomeId.CloudPeakCrags => ("herb_fire_lingzhi", "赤阳芝", lingzhiMat, new Color(1.0f, 0.42f, 0.24f)),
                        XianxiaBiomeId.FrostSnowfield => ("herb_earth_ginseng", "玄岩参", ginsengMat, new Color(0.95f, 0.82f, 0.36f)),
                        XianxiaBiomeId.SpiritMarsh => (h0 > 0.5f ? ("herb_water_dew", "凝露草", dewMat, new Color(0.32f, 0.78f, 1.0f)) : ("herb_wood_lotus", "青木莲", lotusMat, new Color(0.36f, 0.96f, 0.62f))),
                        _ => ("herb_wood_lotus", "青木莲", lotusMat, new Color(0.36f, 0.96f, 0.62f))
                    };

                    var slot = _pool[used++];
                    slot.go.transform.position = new Vector3((float)(lx - logOff.x), s.height, (float)(lz - logOff.z));
                    slot.node.herbId = id;
                    slot.node.displayName = name;
                    slot.node.highlightColor = col;
                    if (mat != null)
                        for (int r = 0; r < slot.colorRenderers.Length; r++)
                            slot.colorRenderers[r].sharedMaterial = mat;
                    slot.vis.SetActive(true);
                    slot.go.SetActive(true);
                }
            }
            for (int i = used; i < _pool.Count; i++)
                if (_pool[i].go != null) _pool[i].go.SetActive(false);
        }

        private void EnsurePool()
        {
            if (_pool.Count > 0) return;
            Transform parent = infiniteTerrain != null && infiniteTerrain.worldRoot != null ? infiniteTerrain.worldRoot : transform;
            var rootGo = new GameObject("DynamicBiomeHerbsRoot");
            rootGo.transform.SetParent(parent, false);
            _root = rootGo.transform;

            for (int i = 0; i < MaxPool; i++)
            {
                var go = new GameObject($"BiomeHerb_{i}");
                go.transform.SetParent(_root, false);
                var vis = new GameObject("Visual");
                vis.transform.SetParent(go.transform, false);

                var basePad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                basePad.transform.SetParent(vis.transform, false);
                basePad.transform.localPosition = new Vector3(0f, 0.045f, 0f);
                basePad.transform.localScale = new Vector3(0.56f, 0.045f, 0.56f);
                SafeDestroy(basePad.GetComponent<Collider>());
                if (stoneMat != null) basePad.GetComponent<Renderer>().sharedMaterial = stoneMat;

                var stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                stem.transform.SetParent(vis.transform, false);
                stem.transform.localPosition = new Vector3(0f, 0.22f, 0f);
                stem.transform.localScale = new Vector3(0.055f, 0.17f, 0.055f);
                SafeDestroy(stem.GetComponent<Collider>());
                if (stoneMat != null) stem.GetComponent<Renderer>().sharedMaterial = stoneMat;

                var hl = new Renderer[6];
                for (int p = 0; p < 5; p++)
                {
                    float ang = p * 72f, rad = ang * Mathf.Deg2Rad;
                    var petal = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    petal.transform.SetParent(vis.transform, false);
                    petal.transform.localPosition = new Vector3(Mathf.Cos(rad) * 0.21f, 0.36f, Mathf.Sin(rad) * 0.21f);
                    petal.transform.localRotation = Quaternion.Euler(0f, -ang, 28f);
                    petal.transform.localScale = new Vector3(0.30f, 0.042f, 0.14f);
                    SafeDestroy(petal.GetComponent<Collider>());
                    hl[p] = petal.GetComponent<Renderer>();
                }
                var stamen = GameObject.CreatePrimitive(PrimitiveType.Cube);
                stamen.transform.SetParent(vis.transform, false);
                stamen.transform.localPosition = new Vector3(0f, 0.45f, 0f);
                stamen.transform.localRotation = Quaternion.Euler(35f, 45f, 35f);
                stamen.transform.localScale = Vector3.one * 0.15f;
                SafeDestroy(stamen.GetComponent<Collider>());
                hl[5] = stamen.GetComponent<Renderer>();

                var node = go.AddComponent<SpiritHerbNode>();
                node.visualRoot = vis;
                node.highlightRenderers = hl;
                go.SetActive(false);
                if (interactor != null) interactor.RegisterInteractable(node);
                _pool.Add(new HerbSlot { go = go, vis = vis, node = node, colorRenderers = hl });
            }
        }

        private void OnDestroy()
        {
            if (interactor != null)
                for (int i = 0; i < _pool.Count; i++)
                    if (_pool[i].node != null) interactor.UnregisterInteractable(_pool[i].node);
            if (_root != null) { if (Application.isPlaying) Destroy(_root.gameObject); else DestroyImmediate(_root.gameObject); }
        }

        private static void SafeDestroy(Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj); else DestroyImmediate(obj);
        }

        private static float Hash01(int x)
        {
            unchecked { uint h = (uint)x; h = (h ^ (h >> 16)) * 0x45d9f3bu; h = (h ^ (h >> 16)) * 0x45d9f3bu; h ^= h >> 16; return (h & 0xFFFFFFu) / (float)0x1000000u; }
        }
    }
}
