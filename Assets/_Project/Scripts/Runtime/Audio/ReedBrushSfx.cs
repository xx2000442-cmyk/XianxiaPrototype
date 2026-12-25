using System.Collections.Generic;
using UnityEngine;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Reed-brush SFX layer. The source takes are continuous 5s brush textures, so instead of
    /// firing one per footstep this plays a randomized window of a random take while the player
    /// is wading through ink-reed instances, crossfading takes at random offsets. Silent on
    /// stone ground, mid-air, or when standing still; volume rises with horizontal speed.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class ReedBrushSfx : MonoBehaviour
    {
        [Header("Clips")]
        public AudioClip[] brushClips;

        [Header("Volume")]
        [Range(0f, 1f)] public float baseVolume = 0.3f;
        [Range(0.2f, 1.5f)] public float minSpeedVolumeScale = 0.7f;
        [Range(0.2f, 1.5f)] public float maxSpeedVolumeScale = 1.2f;

        [Header("Fades")]
        public float fadeInSeconds = 0.18f;
        public float fadeOutSeconds = 0.3f;

        [Header("Take Windows")]
        [Range(0f, 0.9f)] public float maxStartOffset01 = 0.4f;
        public float crossfadeLeadSeconds = 0.25f;

        [Header("Reeds")]
        public InkGrassSeaRenderer grassSea;
        public float reedRadius = 1.6f;
        public float cellSize = 2f;

        private CultivatorController _player;
        private AudioSource _source;
        private readonly Dictionary<Vector2Int, List<Vector2>> _grid = new();
        private Vector3 _lastPosition;
        private float _volume;
        private int _segmentsPlayed;

        public bool InReeds { get; private set; }
        public float BrushVolume => _volume;
        public int SegmentsPlayed => _segmentsPlayed;

        private void Awake()
        {
            _player = GetComponent<CultivatorController>();

            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = false;
            _source.spatialBlend = 0f;
            _source.dopplerLevel = 0f;
            _source.volume = 0f;

            if (grassSea == null)
                grassSea = Object.FindAnyObjectByType<InkGrassSeaRenderer>();
            BuildGrid();
            _lastPosition = transform.position;
        }

        private void BuildGrid()
        {
            _grid.Clear();
            if (grassSea == null || grassSea.data == null || grassSea.data.reedMatrices == null)
                return;

            Vector3 offset = grassSea.transform.position;
            Matrix4x4[] reeds = grassSea.data.reedMatrices;
            for (int i = 0; i < reeds.Length; i++)
            {
                Vector4 column = reeds[i].GetColumn(3);
                var p = new Vector3(column.x, column.y, column.z) + offset;
                var key = new Vector2Int(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.z / cellSize));
                if (!_grid.TryGetValue(key, out List<Vector2> list))
                {
                    list = new List<Vector2>(4);
                    _grid[key] = list;
                }
                list.Add(new Vector2(p.x, p.z));
            }
        }

        private bool CheckReeds(Vector3 position)
        {
            if (_grid.Count == 0)
                return false;

            int cx = Mathf.FloorToInt(position.x / cellSize);
            int cz = Mathf.FloorToInt(position.z / cellSize);
            float sqrRadius = reedRadius * reedRadius;

            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (!_grid.TryGetValue(new Vector2Int(cx + dx, cz + dz), out List<Vector2> list))
                        continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        float ox = list[i].x - position.x;
                        float oz = list[i].y - position.z;
                        if (ox * ox + oz * oz <= sqrRadius)
                            return true;
                    }
                }
            }
            return false;
        }

        private void Update()
        {
            if (brushClips == null || brushClips.Length == 0)
                return;

            float dt = Time.deltaTime;
            Vector3 position = transform.position;
            Vector3 delta = position - _lastPosition;
            delta.y = 0f;
            float moved = delta.magnitude;
            _lastPosition = position;

            InReeds = CheckReeds(position);
            bool flying = _player != null && _player.IsFlying;
            bool lowSkim = flying && _player.FlightAltitudeAboveGround < 3.6f && moved > 0.01f;
            bool wading = InReeds && (!flying || lowSkim) && moved > 0.002f;

            float ratio = _player != null ? (lowSkim ? _player.FlightSpeedRatio : _player.HorizontalSpeedRatio) : 0.5f;
            float skimBoost = lowSkim ? 1.28f : 1.0f;
            float target = wading ? baseVolume * Mathf.Lerp(minSpeedVolumeScale, maxSpeedVolumeScale, ratio) * skimBoost : 0f;
            float fade = target > _volume ? fadeInSeconds : fadeOutSeconds;
            float rate = Mathf.Max(0.01f, baseVolume * maxSpeedVolumeScale) / Mathf.Max(0.01f, fade);
            _volume = Mathf.MoveTowards(_volume, target, rate * dt);

            if (_volume > 0.0005f)
            {
                if (!_source.isPlaying)
                    StartTake();
                else if (_source.clip != null && _source.time >= Mathf.Max(0.05f, _source.clip.length - crossfadeLeadSeconds))
                    StartTake();
                _source.volume = Mathf.Clamp01(_volume);
            }
            else if (_source.isPlaying)
            {
                _source.Stop();
                _source.volume = 0f;
            }
        }

        private void StartTake()
        {
            AudioClip clip = brushClips.Length == 1
                ? brushClips[0]
                : brushClips[Random.Range(0, brushClips.Length)];
            if (clip == null)
                return;

            _source.clip = clip;
            bool lowSkim = _player != null && _player.IsFlying && _player.FlightAltitudeAboveGround < 3.6f;
            _source.pitch = lowSkim ? Random.Range(1.12f, 1.24f) : Random.Range(0.96f, 1.04f);
            _source.Play();
            float maxOffset = Mathf.Max(0f, clip.length * maxStartOffset01);
            if (maxOffset > 0.01f)
                _source.time = Random.Range(0f, maxOffset);
            _segmentsPlayed++;
        }

        private void OnDisable()
        {
            if (_source != null)
                _source.Stop();
            _volume = 0f;
        }
    }
}