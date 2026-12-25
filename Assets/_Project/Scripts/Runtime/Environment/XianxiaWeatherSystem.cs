using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    public enum WeatherPreset
    {
        Clear = 0,   // 晴朗
        Cloudy = 1,  // 多云
        Drizzle = 2, // 细雨
        Storm = 3    // 暴雨
    }

    /// <summary>
    /// Master coupled weather system synchronizing Volumetric Clouds, ground cloud shadows,
    /// GPU 2D fluid wind, wind-slanted rain, roof occlusion, wetness, lightning/thunder,
    /// lighting mood, and muffled indoor/outdoor rain audio. Press [R] to cycle weather.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(48)]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class XianxiaWeatherSystem : MonoBehaviour
    {
        public static bool CloudsEnabled = true;
        public static float RainDarknessFallback = 0.1f;
        public static Vector4 LightningVector = new Vector4(0.35f, 0.72f, 0.58f, 0f);

        private static readonly int IdCloudScroll = Shader.PropertyToID("_WeatherCloudScrollXZ");
        private static readonly int IdRain = Shader.PropertyToID("_WeatherRainIntensity");
        private static readonly int IdWetness = Shader.PropertyToID("_WeatherWetness");
        private static readonly int IdFlash = Shader.PropertyToID("_WeatherLightningFlash");
        private static readonly int IdActive = Shader.PropertyToID("_WeatherActive");

        private struct WeatherParams
        {
            public float cloudCov, cloudDark, rain, windMult, gustBonus, turbBonus, sunMult, skyDim, fogAdd, fogTintW, lanternAdd, shadowStrength, volumeWeight;
            public Color fogTint;
        }

        [Header("Coupled Systems")]
        public FluidWindFieldController fluidWind;
        public SpatialLightingController lighting;
        public MeadowSeasonController meadowSeason;
        public XianxiaCameraRig cameraRig;
        public Volume weatherVolume;
        public ReflectionProbe courtyardReflectionProbe;
        public Transform followTarget;
        public ParticleSystem rainParticles;
        public ParticleSystem rainSplashParticles;

        [Header("Weather State")]
        public WeatherPreset currentWeather = WeatherPreset.Clear;
        public bool enableClouds = true;
        public bool autoWeatherCycle;
        public float transitionSpeed = 0.75f;
        public float cloudDriftFactor = 3.2f;
        public Vector2 roofDryHalfExtents = new Vector2(7.4f, 5.2f);

        public string CurrentWeatherLabel => currentWeather switch
        {
            WeatherPreset.Cloudy => "多云",
            WeatherPreset.Drizzle => "细雨",
            WeatherPreset.Storm => "暴雨",
            _ => "晴朗"
        };

        public float CurrentWetness => _wetness;
        public float CurrentRainIntensity => _cur.rain;

        private WeatherParams _cur;
        private bool _init, _refsResolved;
        private Vector2 _cloudScrollXZ;
        private float _wetness, _lightningFlash, _lightningTimer = 7f, _thunderDelay = -1f, _autoTimer = 45f;
        private float _probeRefreshCooldown, _lastProbeCloudDark = -1f;
        private TimeOfDayPreset _lastProbeTod = TimeOfDayPreset.Noon;
        private bool _probeInitialRendered;
        private string _toastText;
        private float _toastTimer;
        private AudioSource _rainAudio;
        private AudioLowPassFilter _rainFilter;
        private ParticleSystem.Particle[] _rainBuf;

        private static WeatherParams GetPreset(WeatherPreset p) => p switch
        {
            WeatherPreset.Cloudy => new WeatherParams { cloudCov = 0.66f, cloudDark = 0.35f, rain = 0f, windMult = 1.45f, gustBonus = 1.2f, turbBonus = 0.8f, sunMult = 0.72f, skyDim = 0.86f, fogAdd = 0.0005f, fogTintW = 0.35f, lanternAdd = 1.2f, shadowStrength = 0.62f, volumeWeight = 0.28f, fogTint = new Color(0.56f, 0.63f, 0.72f) },
            WeatherPreset.Drizzle => new WeatherParams { cloudCov = 0.80f, cloudDark = 0.58f, rain = 0.48f, windMult = 1.85f, gustBonus = 2.2f, turbBonus = 1.6f, sunMult = 0.52f, skyDim = 0.74f, fogAdd = 0.0014f, fogTintW = 0.58f, lanternAdd = 2.6f, shadowStrength = 0.44f, volumeWeight = 0.65f, fogTint = new Color(0.42f, 0.49f, 0.58f) },
            WeatherPreset.Storm => new WeatherParams { cloudCov = 0.93f, cloudDark = 0.82f, rain = 1.0f, windMult = 2.95f, gustBonus = 4.8f, turbBonus = 3.2f, sunMult = 0.34f, skyDim = 0.60f, fogAdd = 0.0026f, fogTintW = 0.78f, lanternAdd = 4.4f, shadowStrength = 0.26f, volumeWeight = 1.00f, fogTint = new Color(0.24f, 0.30f, 0.39f) },
            _ => new WeatherParams { cloudCov = 0.38f, cloudDark = 0.10f, rain = 0f, windMult = 1.0f, gustBonus = 0f, turbBonus = 0f, sunMult = 1.0f, skyDim = 1.0f, fogAdd = 0f, fogTintW = 0f, lanternAdd = 0f, shadowStrength = 1.00f, volumeWeight = 0.00f, fogTint = new Color(0.75f, 0.86f, 0.96f) }
        };

        public void SetWeatherImmediate(WeatherPreset preset)
        {
            currentWeather = preset;
            _cur = GetPreset(preset);
            _wetness = preset == WeatherPreset.Storm ? 0.92f : (preset == WeatherPreset.Drizzle ? 0.58f : 0f);
            _lightningFlash = 0f;
            _init = true;
            PushAll(0.02f);
            RefreshCourtyardProbe(true);
        }

        private void OnEnable()
        {
            ResolveRefs();
            EnsureAudio();
            if (!_init) SetWeatherImmediate(currentWeather);
        }

        private void OnDisable()
        {
            Shader.SetGlobalFloat(IdActive, 0f);
            Shader.SetGlobalFloat(IdRain, 0f);
            Shader.SetGlobalFloat(IdWetness, 0f);
            Shader.SetGlobalFloat(IdFlash, 0f);
            if (_rainAudio != null) _rainAudio.Stop();
        }

        private void ResolveRefs()
        {
            if (_refsResolved && fluidWind != null && lighting != null) return;
            if (fluidWind == null) fluidWind = Object.FindAnyObjectByType<FluidWindFieldController>();
            if (lighting == null) lighting = Object.FindAnyObjectByType<SpatialLightingController>();
            if (meadowSeason == null) meadowSeason = Object.FindAnyObjectByType<MeadowSeasonController>();
            if (cameraRig == null) cameraRig = Object.FindAnyObjectByType<XianxiaCameraRig>();
            if (weatherVolume == null) { var go = GameObject.Find("Vol_Weather"); if (go != null) weatherVolume = go.GetComponent<Volume>(); }
            if (courtyardReflectionProbe == null) { var go = GameObject.Find("Courtyard_ReflectionProbe"); if (go != null) courtyardReflectionProbe = go.GetComponent<ReflectionProbe>(); }
            _refsResolved = true;
        }

        private void EnsureAudio()
        {
            if (!Application.isPlaying || _rainAudio != null) return;
            _rainAudio = gameObject.GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();
            _rainAudio.playOnAwake = false; _rainAudio.loop = true; _rainAudio.spatialBlend = 0f; _rainAudio.volume = 0f;
            _rainAudio.clip = XianxiaProceduralSfx.GetRainLoopClip();
            _rainFilter = gameObject.GetComponent<AudioLowPassFilter>() ?? gameObject.AddComponent<AudioLowPassFilter>();
            _rainFilter.cutoffFrequency = 22000f;
        }

        private void Update()
        {
            ResolveRefs();
            CloudsEnabled = enableClouds;
            float dt = Application.isPlaying ? Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f) : 0.016f;
            if (Application.isPlaying)
            {
                _toastTimer = Mathf.Max(0f, _toastTimer - dt);
                if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                {
                    currentWeather = (WeatherPreset)(((int)currentWeather + 1) % 4);
                    _toastText = $"天气变化：{CurrentWeatherLabel}";
                    _toastTimer = 2.6f;
                    _autoTimer = 45f;
                }
                if (autoWeatherCycle)
                {
                    _autoTimer -= dt;
                    if (_autoTimer <= 0f) { _autoTimer = 45f; currentWeather = (WeatherPreset)(((int)currentWeather + 1) % 4); }
                }
            }
            if (!_init) SetWeatherImmediate(currentWeather);
            WeatherParams tgt = GetPreset(currentWeather);
            float k = Application.isPlaying ? (1f - Mathf.Exp(-transitionSpeed * dt)) : 1f;
            _cur.cloudCov = Mathf.Lerp(_cur.cloudCov, tgt.cloudCov, k);
            _cur.cloudDark = Mathf.Lerp(_cur.cloudDark, tgt.cloudDark, k);
            _cur.rain = Mathf.Lerp(_cur.rain, tgt.rain, k);
            _cur.windMult = Mathf.Lerp(_cur.windMult, tgt.windMult, k);
            _cur.gustBonus = Mathf.Lerp(_cur.gustBonus, tgt.gustBonus, k);
            _cur.turbBonus = Mathf.Lerp(_cur.turbBonus, tgt.turbBonus, k);
            _cur.sunMult = Mathf.Lerp(_cur.sunMult, tgt.sunMult, k);
            _cur.skyDim = Mathf.Lerp(_cur.skyDim, tgt.skyDim, k);
            _cur.fogAdd = Mathf.Lerp(_cur.fogAdd, tgt.fogAdd, k);
            _cur.fogTintW = Mathf.Lerp(_cur.fogTintW, tgt.fogTintW, k);
            _cur.lanternAdd = Mathf.Lerp(_cur.lanternAdd, tgt.lanternAdd, k);
            _cur.shadowStrength = Mathf.Lerp(_cur.shadowStrength, tgt.shadowStrength, k);
            _cur.volumeWeight = Mathf.Lerp(_cur.volumeWeight, tgt.volumeWeight, k);
            _cur.fogTint = Color.Lerp(_cur.fogTint, tgt.fogTint, k);

            if (Application.isPlaying)
            {
                if (_cur.rain > 0.05f) _wetness = Mathf.MoveTowards(_wetness, 1f, dt * 0.28f * _cur.rain);
                else _wetness = Mathf.MoveTowards(_wetness, 0f, dt * 0.08f);
                UpdateLightning(dt);
            }
            PushAll(dt);
        }

        private void UpdateLightning(float dt)
        {
            _lightningFlash = Mathf.MoveTowards(_lightningFlash, 0f, dt * 4.5f);
            if (_thunderDelay > 0f)
            {
                _thunderDelay -= dt;
                if (_thunderDelay <= 0f) { XianxiaProceduralSfx.PlayThunder(); _thunderDelay = -1f; }
            }
            if (_cur.rain < 0.72f) return;
            _lightningTimer -= dt;
            if (_lightningTimer <= 0f)
            {
                _lightningTimer = Random.Range(7.5f, 14.5f);
                _lightningFlash = 1.0f;
                float a = Random.Range(0f, Mathf.PI * 2f);
                LightningVector = new Vector4(Mathf.Cos(a) * 0.65f, 0.72f, Mathf.Sin(a) * 0.65f, 1f);
                _thunderDelay = Random.Range(0.35f, 1.05f);
            }
        }

        private void PushAll(float dt)
        {
            Vector2 windXZ = fluidWind != null ? fluidWind.CurrentAmbientWind : new Vector2(2.4f, 0.9f);
            _cloudScrollXZ += windXZ * (cloudDriftFactor * dt);
            RainDarknessFallback = _cur.cloudDark;
            LightningVector.w = _lightningFlash;

            Shader.SetGlobalVector(IdCloudScroll, new Vector4(_cloudScrollXZ.x, _cloudScrollXZ.y, _cur.cloudCov, _cur.cloudDark));
            Shader.SetGlobalFloat(IdRain, _cur.rain);
            Shader.SetGlobalFloat(IdWetness, _wetness);
            Shader.SetGlobalFloat(IdFlash, _lightningFlash);
            Shader.SetGlobalFloat(IdActive, 1f);

            if (fluidWind != null)
            {
                fluidWind.weatherWindMultiplier = _cur.windMult;
                fluidWind.weatherGustBonus = _cur.gustBonus;
                fluidWind.weatherTurbulenceBonus = _cur.turbBonus;
                fluidWind.weatherRainIntensity = _cur.rain;
            }
            if (lighting != null)
                lighting.SetWeatherModulation(_cur.sunMult, _cur.skyDim, _cur.fogAdd, _cur.fogTint, _cur.fogTintW, _cur.lanternAdd, _lightningFlash, _cur.shadowStrength);
            if (weatherVolume != null)
            {
                float indoorW = cameraRig != null ? cameraRig.IndoorDimWeight : 0f;
                weatherVolume.weight = Mathf.Clamp01(_cur.volumeWeight * (1f - indoorW));
            }
            if (meadowSeason != null)
                meadowSeason.cloudShadowStrength = Mathf.Lerp(0.78f, 0.42f, _cur.cloudDark);

            if (Application.isPlaying)
            {
                _probeRefreshCooldown = Mathf.Max(0f, _probeRefreshCooldown - dt);
                RefreshCourtyardProbe(!_probeInitialRendered);
            }
            UpdateRainSystems(windXZ);
            UpdateRainAudio(dt);
        }

        public void RefreshCourtyardProbe(bool force)
        {
            if (courtyardReflectionProbe == null || !courtyardReflectionProbe.enabled) return;
            TimeOfDayPreset tod = lighting != null ? lighting.currentTimeOfDay : TimeOfDayPreset.Noon;
            bool changed = Mathf.Abs(_cur.cloudDark - _lastProbeCloudDark) > 0.08f || tod != _lastProbeTod;
            if (!force && (_probeRefreshCooldown > 0f || _lightningFlash > 0.05f || !changed)) return;
            _lastProbeCloudDark = _cur.cloudDark;
            _lastProbeTod = tod;
            _probeInitialRendered = true;
            _probeRefreshCooldown = 1.25f;
            courtyardReflectionProbe.RenderProbe();
        }

        private void UpdateRainSystems(Vector2 windXZ)
        {
            Vector3 anchor = followTarget != null ? followTarget.position : (Camera.main != null ? Camera.main.transform.position : Vector3.zero);
            if (rainParticles != null)
            {
                rainParticles.transform.position = new Vector3(anchor.x, anchor.y + 11.5f, anchor.z);
                var em = rainParticles.emission;
                em.rateOverTime = _cur.rain > 0.02f ? Mathf.Lerp(180f, 1250f, _cur.rain) : 0f;
                var vel = rainParticles.velocityOverLifetime;
                if (vel.enabled)
                {
                    vel.x = windXZ.x * 1.45f;
                    vel.y = -20f - _cur.rain * 9f;
                    vel.z = windXZ.y * 1.45f;
                }
                if (Application.isPlaying && _cur.rain > 0.02f)
                {
                    int max = rainParticles.main.maxParticles;
                    if (_rainBuf == null || _rainBuf.Length < max) _rainBuf = new ParticleSystem.Particle[max];
                    int n = rainParticles.GetParticles(_rainBuf);
                    bool changed = false;
                    Vector3 logOff = InfiniteTerrainManager.CurrentOriginOffsetVector;
                    for (int i = 0; i < n; i++)
                    {
                        Vector3 p = _rainBuf[i].position;
                        if (Mathf.Abs(p.x + logOff.x) < roofDryHalfExtents.x && Mathf.Abs(p.z + logOff.z) < roofDryHalfExtents.y && p.y < 7.5f)
                        { _rainBuf[i].remainingLifetime = 0f; changed = true; }
                    }
                    if (changed) rainParticles.SetParticles(_rainBuf, n);
                }
            }
            if (rainSplashParticles != null)
            {
                rainSplashParticles.transform.position = new Vector3(anchor.x, 0.25f, anchor.z);
                var sem = rainSplashParticles.emission;
                sem.rateOverTime = _cur.rain > 0.05f ? Mathf.Lerp(18f, 140f, _cur.rain) : 0f;
            }
        }

        private void UpdateRainAudio(float dt)
        {
            if (!Application.isPlaying || _rainAudio == null) return;
            bool indoor = cameraRig != null && (cameraRig.CurrentMode == SpatialCameraMode.Indoor || cameraRig.CurrentMode == SpatialCameraMode.BenchFocus);
            float tgtVol = _cur.rain * (indoor ? 0.30f : 0.72f);
            float tgtCut = indoor ? 950f : 22000f;
            _rainAudio.volume = Mathf.MoveTowards(_rainAudio.volume, tgtVol, dt * 0.9f);
            if (_rainFilter != null) _rainFilter.cutoffFrequency = Mathf.Lerp(_rainFilter.cutoffFrequency, tgtCut, 1f - Mathf.Exp(-5f * dt));
            if (_rainAudio.volume > 0.005f) { if (!_rainAudio.isPlaying) _rainAudio.Play(); }
            else if (_rainAudio.isPlaying) _rainAudio.Stop();
        }

        private void OnGUI()
        {
            if (_toastTimer <= 0f || string.IsNullOrEmpty(_toastText)) return;
            GUI.Box(new Rect((Screen.width - 280f) * 0.5f, Screen.height - 208f, 280f, 34f), _toastText);
        }
    }
}
