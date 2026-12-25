using UnityEngine;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Dynamic sword-flight wind-rush audio layer &amp; boost ignition feedback.
    /// Volume and pitch scale with speed, boost state, and low-altitude ground skim.
    /// </summary>
    public sealed class FlightAudioFeedback : MonoBehaviour
    {
        public CultivatorController cultivator;
        public XianxiaCameraRig cameraRig;
        public AudioClip windRushClip;
        [Range(0f, 1f)] public float maxVolume = 0.72f;

        private AudioSource _source;
        private bool _wasBoosting;
        private float _curVol;
        private float _curPitch = 0.9f;

        private void Awake()
        {
            if (cultivator == null) cultivator = GetComponent<CultivatorController>();
            if (cameraRig == null) cameraRig = Object.FindAnyObjectByType<XianxiaCameraRig>();
            _source = gameObject.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.loop = true;
            _source.spatialBlend = 0f;
            _source.dopplerLevel = 0f;
            _source.volume = 0f;
            if (windRushClip != null) _source.clip = windRushClip;
        }

        private void Update()
        {
            if (cultivator == null) return;
            bool flying = cultivator.IsFlying;
            bool boosting = flying && cultivator.IsFlightBoosting;

            if (boosting && !_wasBoosting)
            {
                XianxiaProceduralSfx.PlayBoostIgnition();
                if (cameraRig != null)
                {
                    cameraRig.AddFovImpulse(4.0f);
                    cameraRig.AddShake(0.22f);
                }
            }
            _wasBoosting = boosting;

            float dt = Time.deltaTime;
            float spd = cultivator.FlightSpeedRatio;
            bool lowSkim = flying && cultivator.FlightAltitudeAboveGround < 4.5f;
            float targetVol = flying ? Mathf.Clamp01((Mathf.Lerp(0.18f, 0.68f, spd) + (lowSkim || boosting ? 0.18f : 0f)) * maxVolume) : 0f;
            float targetPitch = flying ? Mathf.Lerp(0.82f, 1.42f, boosting ? 1f : spd) : 0.82f;

            _curVol = Mathf.MoveTowards(_curVol, targetVol, dt * 1.6f);
            _curPitch = Mathf.Lerp(_curPitch, targetPitch, 1f - Mathf.Exp(-6f * dt));

            if (windRushClip == null) return;
            if (_source.clip != windRushClip) _source.clip = windRushClip;
            if (_curVol > 0.002f)
            {
                if (!_source.isPlaying) _source.Play();
                _source.volume = _curVol;
                _source.pitch = _curPitch;
            }
            else if (_source.isPlaying)
            {
                _source.Stop();
                _source.volume = 0f;
            }
        }

        private void OnDisable()
        {
            if (_source != null) _source.Stop();
            _curVol = 0f;
            _wasBoosting = false;
        }
    }
}
