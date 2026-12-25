using UnityEngine;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Warm firelight flicker for the alchemy furnace point light, with live alchemy heat &amp; burst feedback.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public sealed class FurnaceLightFlicker : MonoBehaviour
    {
        public float baseIntensity = 4.2f;
        public float flickerAmplitude = 0.65f;
        public float flickerSpeed = 5.5f;
        public float baseRange = 9.0f;
        public float rangeAmplitude = 0.45f;

        private Light _light;
        private Color _defaultColor;
        private float _seed;
        private float _alchemyIntensityBoost;
        private float _alchemyFlickerBoost;
        private Color _alchemyTint = Color.white;
        private float _alchemyTintWeight;
        private Color _burstColor = Color.white;
        private float _burstIntensity;
        private float _burstTimer;
        private float _burstDuration = 1f;

        private void Awake()
        {
            _light = GetComponent<Light>();
            _defaultColor = _light.color;
            _seed = Random.Range(0f, 100f);
        }

        public void SetAlchemyFeedback(float intensityBoost, Color tint, float tintWeight, float flickerBoost)
        {
            _alchemyIntensityBoost = intensityBoost;
            _alchemyTint = tint;
            _alchemyTintWeight = Mathf.Clamp01(tintWeight);
            _alchemyFlickerBoost = flickerBoost;
        }

        public void TriggerBurst(Color burstColor, float burstIntensity, float duration)
        {
            _burstColor = burstColor;
            _burstIntensity = burstIntensity;
            _burstDuration = Mathf.Max(0.1f, duration);
            _burstTimer = _burstDuration;
        }

        private void Update()
        {
            float noise = Mathf.PerlinNoise(_seed, Time.time * flickerSpeed) * 2f - 1f;
            float intensity = baseIntensity + _alchemyIntensityBoost + noise * (flickerAmplitude + _alchemyFlickerBoost);
            Color col = Color.Lerp(_defaultColor, _alchemyTint, _alchemyTintWeight);

            if (_burstTimer > 0f)
            {
                _burstTimer = Mathf.Max(0f, _burstTimer - Time.deltaTime);
                float t = _burstTimer / _burstDuration;
                t *= t;
                intensity += _burstIntensity * t;
                col = Color.Lerp(col, _burstColor, t);
            }

            _light.color = col;
            _light.intensity = Mathf.Max(0.4f, intensity);
            _light.range = Mathf.Max(1f, baseRange + _alchemyIntensityBoost * 0.45f + noise * rangeAmplitude);
        }
    }
}
