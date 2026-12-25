using UnityEngine;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Gentle warm firelight flicker for the alchemy furnace point light.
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
        private float _seed;

        private void Awake()
        {
            _light = GetComponent<Light>();
            _seed = Random.Range(0f, 100f);
        }

        private void Update()
        {
            float noise = Mathf.PerlinNoise(_seed, Time.time * flickerSpeed) * 2f - 1f;
            _light.intensity = Mathf.Max(0.5f, baseIntensity + noise * flickerAmplitude);
            _light.range = Mathf.Max(1f, baseRange + noise * rangeAmplitude);
        }
    }
}
