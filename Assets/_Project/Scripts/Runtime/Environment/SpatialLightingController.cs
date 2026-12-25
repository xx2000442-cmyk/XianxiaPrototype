using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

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

        [Header("Dynamic Shadow Distance (Indoor / Outdoor / Flight)")]
        public bool adjustShadowDistance = true;
        public float indoorShadowDistance = 35f;
        public float outdoorShadowDistance = 75f;
        public float flightShadowDistance = 160f;
        public float flightAltitudeStart = 12f;
        public float flightAltitudeFull = 45f;

        private Material _originalSkybox;
        private Material _runtimeSkybox;
        private LightingMood _activeMood;
        private float _lastIndoorWeight;
        private float _lastFlightWeight;
        private float _savedShadowDistance = -1f;
        private bool _moodInitialized;

        private float _weatherSunMult = 1f, _weatherSkyDim = 1f, _weatherFogAdd, _weatherFogTintW, _weatherLanternAdd, _weatherLightning;
        private float _weatherShadowStrength = 1f;
        private Color _weatherFogTint = new Color(0.32f, 0.38f, 0.46f);

        public void SetWeatherModulation(float sunMult, float skyDim, float fogAdd, Color fogTint, float fogTintWeight, float lanternAdd, float lightning, float shadowStrength = 1f)
        {
            _weatherSunMult = sunMult; _weatherSkyDim = skyDim; _weatherFogAdd = fogAdd;
            _weatherFogTint = fogTint; _weatherFogTintW = Mathf.Clamp01(fogTintWeight);
            _weatherLanternAdd = lanternAdd; _weatherLightning = Mathf.Clamp01(lightning);
            _weatherShadowStrength = Mathf.Clamp01(shadowStrength);
            ApplyCurrentLighting();
        }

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
                    outFogDensity = 0.00092f, inFogDensity = 0.0046f,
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
                    outFogDensity = 0.00110f, inFogDensity = 0.0052f,
                    skyTint = new Color(0.35f, 0.40f, 0.52f), skyGround = new Color(0.06f, 0.08f, 0.14f),
                    skyExposure = 0.55f, skyAtmosphere = 0.40f, scenicLantern = 5.6f
                };
            }
            return new LightingMood
            {
                sunEuler = new Vector3(54f, -38f, 0f), sunColor = new Color(1.0f, 0.975f, 0.925f),
                outdoorSun = 1.95f, indoorSun = 1.55f,
                outSky = new Color(0.50f, 0.68f, 0.92f), outEq = new Color(0.66f, 0.70f, 0.75f), outGnd = new Color(0.44f, 0.40f, 0.35f),
                inSky = new Color(0.46f, 0.54f, 0.66f), inEq = new Color(0.58f, 0.54f, 0.48f), inGnd = new Color(0.40f, 0.33f, 0.25f),
                outFog = new Color(0.75f, 0.86f, 0.96f), inFog = new Color(0.64f, 0.73f, 0.82f),
                outFogDensity = 0.00075f, inFogDensity = 0.0038f,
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
            if (_savedShadowDistance > 0f && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                urp.shadowDistance = _savedShadowDistance;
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

        public void ApplyBlend(float indoorWeight, float flightWeight = -1f)
        {
            _lastIndoorWeight = Mathf.Clamp01(indoorWeight);
            if (flightWeight >= 0f)
                _lastFlightWeight = Mathf.Clamp01(flightWeight);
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
            RenderSettings.ambientSkyColor = Color.Lerp(_activeMood.outSky, _activeMood.inSky, w) * Mathf.Lerp(_weatherSkyDim, 1f, w);
            RenderSettings.ambientEquatorColor = Color.Lerp(_activeMood.outEq, _activeMood.inEq, w) * Mathf.Lerp(_weatherSkyDim, 1f, w);
            RenderSettings.ambientGroundColor = Color.Lerp(_activeMood.outGnd, _activeMood.inGnd, w);
            Color baseFog = Color.Lerp(_activeMood.outFog, _activeMood.inFog, w);
            RenderSettings.fogColor = Color.Lerp(baseFog, _weatherFogTint, _weatherFogTintW * (1f - w * 0.65f));
            RenderSettings.fogDensity = Mathf.Lerp(_activeMood.outFogDensity, _activeMood.inFogDensity, w) + _weatherFogAdd * (1f - w * 0.65f);

            if (directionalSun != null)
            {
                directionalSun.transform.rotation = Quaternion.Euler(_activeMood.sunEuler);
                directionalSun.color = Color.Lerp(_activeMood.sunColor, new Color(0.84f, 0.90f, 1.0f), _weatherLightning * 0.7f);
                float outSun = _activeMood.outdoorSun * _weatherSunMult + _weatherLightning * 1.6f;
                directionalSun.intensity = Mathf.Lerp(outSun, _activeMood.indoorSun, w);
                float outShadow = Mathf.Lerp(_weatherShadowStrength, 0.88f, _weatherLightning);
                directionalSun.shadowStrength = Mathf.Lerp(outShadow, 0.96f, w);
            }

            // Only update cloned skybox at runtime so Edit-mode asset stays clean Noon.
            if (Application.isPlaying && _runtimeSkybox != null)
            {
                _runtimeSkybox.SetColor("_SkyTint", Color.Lerp(_activeMood.skyTint, new Color(0.28f, 0.34f, 0.42f), _weatherFogTintW));
                _runtimeSkybox.SetColor("_GroundColor", _activeMood.skyGround);
                _runtimeSkybox.SetFloat("_Exposure", _activeMood.skyExposure * Mathf.Lerp(_weatherSkyDim, 1.2f, _weatherLightning));
                _runtimeSkybox.SetFloat("_AtmosphereThickness", _activeMood.skyAtmosphere + _weatherFogTintW * 0.35f);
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
                    if (exteriorScenicLights[i] != null) exteriorScenicLights[i].intensity = _activeMood.scenicLantern + _weatherLanternAdd;

            if (Application.isPlaying && adjustShadowDistance && GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                if (_savedShadowDistance < 0f) _savedShadowDistance = urp.shadowDistance;
                float flightW = _lastFlightWeight;
                if (flightW <= 0.001f && w < 0.1f && Camera.main != null)
                    flightW = Mathf.InverseLerp(flightAltitudeStart, flightAltitudeFull, Camera.main.transform.position.y);

                float targetDist = Mathf.Lerp(outdoorShadowDistance, indoorShadowDistance, w);
                targetDist = Mathf.Lerp(targetDist, flightShadowDistance, flightW * (1f - w));
                float nextDist = Mathf.Lerp(urp.shadowDistance, targetDist, 1f - Mathf.Exp(-6f * Time.deltaTime));
                if (Mathf.Abs(urp.shadowDistance - nextDist) > 0.25f)
                    urp.shadowDistance = nextDist;
            }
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
