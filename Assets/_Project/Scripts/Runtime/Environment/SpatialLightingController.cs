using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Xianxia.Runtime
{
    public enum TimeOfDayPreset
    {
        Noon = 0,
        Dusk = 1,
        Night = 2
    }

    /// <summary>
    /// Midday/Dusk/Night lighting switcher (T key) blending gently with indoor cutaway rooms.
    /// Clones skybox material at runtime in Play Mode so disk assets stay untouched.
    /// </summary>
    public sealed class SpatialLightingController : MonoBehaviour
    {
        private struct LightingMood
        {
            public Vector3 sunEuler;
            public Color sunColor;
            public float outdoorSun, indoorSun;
            public Color outSky, outEq, outGnd, inSky, inEq, inGnd;
            public Color outFog, inFog;
            public float outFogDensity, inFogDensity;
            public Color skyTint, skyGround;
            public float skyExposure, skyAtmosphere;
            public float scenicLantern;
        }

        [Header("Scene Lights")]
        public Light directionalSun;
        public Light windowSpotLight;
        public Light upperWindowSpotLight;
        public Light cornerLanternLight;
        public Light exteriorDoorwayLantern;
        public Light upperFloorLanternLight;
        public Light[] exteriorScenicLights;
        public FurnaceLightFlicker furnaceFlicker;

        [Header("Time of Day")]
        public TimeOfDayPreset currentTimeOfDay = TimeOfDayPreset.Noon;
        public float transitionSpeed = 2.4f;

        [Header("Local Light Intensities (Outdoor / Indoor)")]
        public Vector2 windowSpotRange = new Vector2(2.2f, 13.5f);
        public Vector2 upperWindowSpotRange = new Vector2(1.5f, 11.5f);
        public Vector2 cornerLanternRange = new Vector2(0.5f, 2.8f);
        public Vector2 doorwayLanternRange = new Vector2(1.2f, 0.6f);
        public Vector2 upperLanternRange = new Vector2(0.5f, 3.4f);
        public Vector2 furnaceIntensityRange = new Vector2(2.6f, 5.2f);

        private Material _originalSkybox;
        private Material _runtimeSkybox;
        private LightingMood _activeMood;
        private float _lastIndoorWeight;
        private bool _moodInitialized;

        private static LightingMood GetMood(TimeOfDayPreset preset)
        {
            if (preset == TimeOfDayPreset.Dusk)
            {
                return new LightingMood
                {
                    sunEuler = new Vector3(15f, -52f, 0f), sunColor = new Color(1.0f, 0.66f, 0.36f),
                    outdoorSun = 1.55f, indoorSun = 1.05f,
                    outSky = new Color(0.54f, 0.42f, 0.48f), outEq = new Color(0.68f, 0.48f, 0.39f), outGnd = new Color(0.32f, 0.25f, 0.22f),
                    inSky = new Color(0.38f, 0.30f, 0.36f), inEq = new Color(0.46f, 0.36f, 0.32f), inGnd = new Color(0.24f, 0.19f, 0.17f),
                    outFog = new Color(0.80f, 0.56f, 0.44f), inFog = new Color(0.56f, 0.42f, 0.36f),
                    outFogDensity = 0.0017f, inFogDensity = 0.0046f,
                    skyTint = new Color(0.52f, 0.49f, 0.47f), skyGround = new Color(0.42f, 0.30f, 0.26f),
                    skyExposure = 1.10f, skyAtmosphere = 1.15f, scenicLantern = 4.0f
                };
            }
            if (preset == TimeOfDayPreset.Night)
            {
                return new LightingMood
                {
                    sunEuler = new Vector3(42f, 132f, 0f), sunColor = new Color(0.56f, 0.72f, 1.0f),
                    outdoorSun = 0.55f, indoorSun = 0.32f,
                    outSky = new Color(0.14f, 0.20f, 0.34f), outEq = new Color(0.12f, 0.17f, 0.26f), outGnd = new Color(0.08f, 0.10f, 0.15f),
                    inSky = new Color(0.12f, 0.16f, 0.26f), inEq = new Color(0.11f, 0.14f, 0.21f), inGnd = new Color(0.09f, 0.08f, 0.10f),
                    outFog = new Color(0.11f, 0.17f, 0.29f), inFog = new Color(0.10f, 0.14f, 0.22f),
                    outFogDensity = 0.0020f, inFogDensity = 0.0052f,
                    skyTint = new Color(0.35f, 0.40f, 0.52f), skyGround = new Color(0.06f, 0.08f, 0.14f),
                    skyExposure = 0.55f, skyAtmosphere = 0.40f, scenicLantern = 5.6f
                };
            }
            return new LightingMood
            {
                sunEuler = new Vector3(54f, -38f, 0f), sunColor = new Color(1.0f, 0.975f, 0.925f),
                outdoorSun = 1.95f, indoorSun = 1.55f,
                outSky = new Color(0.50f, 0.68f, 0.92f), outEq = new Color(0.66f, 0.70f, 0.75f), outGnd = new Color(0.44f, 0.40f, 0.35f),
                inSky = new Color(0.29f, 0.39f, 0.55f), inEq = new Color(0.37f, 0.39f, 0.43f), inGnd = new Color(0.25f, 0.21f, 0.17f),
                outFog = new Color(0.75f, 0.86f, 0.96f), inFog = new Color(0.64f, 0.73f, 0.82f),
                outFogDensity = 0.0014f, inFogDensity = 0.0038f,
                skyTint = new Color(0.50f, 0.52f, 0.55f), skyGround = new Color(0.58f, 0.66f, 0.76f),
                skyExposure = 1.28f, skyAtmosphere = 0.72f, scenicLantern = 0.6f
            };
        }

        private void OnEnable()
        {
            _activeMood = GetMood(currentTimeOfDay);
            _moodInitialized = true;
            ApplyCurrentLighting();
        }

        private void Start()
        {
            if (Application.isPlaying && RenderSettings.skybox != null)
            {
                _originalSkybox = RenderSettings.skybox;
                _runtimeSkybox = new Material(_originalSkybox);
                RenderSettings.skybox = _runtimeSkybox;
            }
            ApplyCurrentLighting();
        }

        private void OnDestroy()
        {
            if (_runtimeSkybox != null)
            {
                if (_originalSkybox != null) RenderSettings.skybox = _originalSkybox;
                Destroy(_runtimeSkybox);
                _runtimeSkybox = null;
            }
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.tKey.wasPressedThisFrame)
                currentTimeOfDay = (TimeOfDayPreset)(((int)currentTimeOfDay + 1) % 3);

            LightingMood target = GetMood(currentTimeOfDay);
            if (!_moodInitialized) { _activeMood = target; _moodInitialized = true; }
            _activeMood = LerpMood(_activeMood, target, 1f - Mathf.Exp(-transitionSpeed * Time.deltaTime));
            ApplyCurrentLighting();
        }

        public void ApplyBlend(float indoorWeight)
        {
            _lastIndoorWeight = Mathf.Clamp01(indoorWeight);
            if (!_moodInitialized) { _activeMood = GetMood(currentTimeOfDay); _moodInitialized = true; }
            ApplyCurrentLighting();
        }

        public void SetTimeOfDayImmediate(TimeOfDayPreset preset)
        {
            currentTimeOfDay = preset;
            _activeMood = GetMood(preset);
            _moodInitialized = true;
            ApplyCurrentLighting();
        }

        private void ApplyCurrentLighting()
        {
            float w = _lastIndoorWeight;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Color.Lerp(_activeMood.outSky, _activeMood.inSky, w);
            RenderSettings.ambientEquatorColor = Color.Lerp(_activeMood.outEq, _activeMood.inEq, w);
            RenderSettings.ambientGroundColor = Color.Lerp(_activeMood.outGnd, _activeMood.inGnd, w);
            RenderSettings.fogColor = Color.Lerp(_activeMood.outFog, _activeMood.inFog, w);
            RenderSettings.fogDensity = Mathf.Lerp(_activeMood.outFogDensity, _activeMood.inFogDensity, w);

            if (directionalSun != null)
            {
                directionalSun.transform.rotation = Quaternion.Euler(_activeMood.sunEuler);
                directionalSun.color = _activeMood.sunColor;
                directionalSun.intensity = Mathf.Lerp(_activeMood.outdoorSun, _activeMood.indoorSun, w);
            }

            // Only update cloned skybox at runtime so Edit-mode asset stays clean Noon.
            if (Application.isPlaying && _runtimeSkybox != null)
            {
                _runtimeSkybox.SetColor("_SkyTint", _activeMood.skyTint);
                _runtimeSkybox.SetColor("_GroundColor", _activeMood.skyGround);
                _runtimeSkybox.SetFloat("_Exposure", _activeMood.skyExposure);
                _runtimeSkybox.SetFloat("_AtmosphereThickness", _activeMood.skyAtmosphere);
            }

            if (windowSpotLight != null)
            {
                windowSpotLight.intensity = Mathf.Lerp(windowSpotRange.x, windowSpotRange.y, w);
                windowSpotLight.color = _activeMood.sunColor;
            }
            if (upperWindowSpotLight != null)
            {
                upperWindowSpotLight.intensity = Mathf.Lerp(upperWindowSpotRange.x, upperWindowSpotRange.y, w);
                upperWindowSpotLight.color = _activeMood.sunColor;
            }
            if (cornerLanternLight != null) cornerLanternLight.intensity = Mathf.Lerp(cornerLanternRange.x, cornerLanternRange.y, w);
            if (exteriorDoorwayLantern != null) exteriorDoorwayLantern.intensity = Mathf.Lerp(doorwayLanternRange.x, doorwayLanternRange.y, w);
            if (upperFloorLanternLight != null) upperFloorLanternLight.intensity = Mathf.Lerp(upperLanternRange.x, upperLanternRange.y, w);
            if (furnaceFlicker != null) furnaceFlicker.baseIntensity = Mathf.Lerp(furnaceIntensityRange.x, furnaceIntensityRange.y, w);
            if (exteriorScenicLights != null)
                for (int i = 0; i < exteriorScenicLights.Length; i++)
                    if (exteriorScenicLights[i] != null) exteriorScenicLights[i].intensity = _activeMood.scenicLantern;
        }

        private static LightingMood LerpMood(LightingMood a, LightingMood b, float t) => new LightingMood
        {
            sunEuler = new Vector3(Mathf.LerpAngle(a.sunEuler.x, b.sunEuler.x, t), Mathf.LerpAngle(a.sunEuler.y, b.sunEuler.y, t), 0f),
            sunColor = Color.Lerp(a.sunColor, b.sunColor, t),
            outdoorSun = Mathf.Lerp(a.outdoorSun, b.outdoorSun, t), indoorSun = Mathf.Lerp(a.indoorSun, b.indoorSun, t),
            outSky = Color.Lerp(a.outSky, b.outSky, t), outEq = Color.Lerp(a.outEq, b.outEq, t), outGnd = Color.Lerp(a.outGnd, b.outGnd, t),
            inSky = Color.Lerp(a.inSky, b.inSky, t), inEq = Color.Lerp(a.inEq, b.inEq, t), inGnd = Color.Lerp(a.inGnd, b.inGnd, t),
            outFog = Color.Lerp(a.outFog, b.outFog, t), inFog = Color.Lerp(a.inFog, b.inFog, t),
            outFogDensity = Mathf.Lerp(a.outFogDensity, b.outFogDensity, t), inFogDensity = Mathf.Lerp(a.inFogDensity, b.inFogDensity, t),
            skyTint = Color.Lerp(a.skyTint, b.skyTint, t), skyGround = Color.Lerp(a.skyGround, b.skyGround, t),
            skyExposure = Mathf.Lerp(a.skyExposure, b.skyExposure, t), skyAtmosphere = Mathf.Lerp(a.skyAtmosphere, b.skyAtmosphere, t),
            scenicLantern = Mathf.Lerp(a.scenicLantern, b.scenicLantern, t)
        };

        public string CurrentTimeLabel =>
            currentTimeOfDay == TimeOfDayPreset.Dusk ? "黄昏" :
            (currentTimeOfDay == TimeOfDayPreset.Night ? "星夜" : "正午");
    }
}
