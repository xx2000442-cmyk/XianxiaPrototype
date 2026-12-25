using UnityEngine;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Area-gated 2D wind ambience. Audible while outdoors or in flight, faded out
    /// once the player enters the pavilion interior (driven by XianxiaCameraRig.CurrentMode).
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public sealed class AmbientWindController : MonoBehaviour
    {
        [Header("Clip")]
        public AudioClip windClip;
        [Range(0f, 1f)] public float targetVolume = 0.6f;

        [Header("Area Gate")]
        public bool muteIndoors = true;
        public XianxiaCameraRig cameraRig;

        [Header("Fades")]
        public float fadeInSeconds = 2.0f;
        public float fadeOutSeconds = 1.2f;

        [Header("Gust")]
        [Range(0f, 0.3f)] public float gustDepth = 0.08f;
        public float gustPeriodSeconds = 11f;

        private AudioSource _source;
        private float _volume;
        private bool _isInside;

        public bool IsInside => _isInside;
        public float CurrentVolume => _volume;

        private void Awake()
        {
            _source = GetComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = true;
            _source.spatialBlend = 0f;
            _source.volume = 0f;
            if (windClip != null)
                _source.clip = windClip;

            if (cameraRig == null)
                cameraRig = Object.FindAnyObjectByType<XianxiaCameraRig>();
        }

        private void Update()
        {
            if (windClip == null) return;

            _isInside = muteIndoors && cameraRig != null &&
                        (cameraRig.CurrentMode == SpatialCameraMode.Indoor ||
                         cameraRig.CurrentMode == SpatialCameraMode.BenchFocus);

            float desired = _isInside ? 0f : targetVolume;
            float fade = _isInside ? fadeOutSeconds : fadeInSeconds;
            float step = Mathf.Max(0.01f, targetVolume) / Mathf.Max(0.01f, fade) * Time.deltaTime;
            _volume = Mathf.MoveTowards(_volume, desired, step);

            if (_volume > 0.001f && !_source.isPlaying)
                _source.Play();
            else if (_volume <= 0.001f && _source.isPlaying && _isInside)
                _source.Stop();

            float gust = 1f + gustDepth * Mathf.Sin(Time.time * (2f * Mathf.PI / Mathf.Max(0.5f, gustPeriodSeconds)));
            _source.volume = Mathf.Clamp01(_volume * gust);
        }

        private void OnDisable()
        {
            if (_source != null)
                _source.Stop();
        }
    }
}