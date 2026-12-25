using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Xianxia.Runtime
{
    /// <summary>
    /// GPU 2D Stable-Fluids wind simulation scrolling around the player, producing natural gust fronts,
    /// swirling eddies, player/flying-sword wakes, and damped spring reed bending via _FluidWindTex.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(55)]
    public sealed class FluidWindFieldController : MonoBehaviour
    {
        private const int MaxSplats = 8;
        private const int MaxWaves = 4;
        private const int MaxExternalSplats = 6;
        private struct GustWave { public Vector2 origin, dir; public float age, duration, speed, strength, radius; }
        private struct ExternalSplat { public Vector2 pos, vel; public float radius, swirl, radialPush; }

        private static readonly int IdGridSize = Shader.PropertyToID("_GridSize");
        private static readonly int IdGridShift = Shader.PropertyToID("_GridShift");
        private static readonly int IdGridBounds = Shader.PropertyToID("_GridBounds");
        private static readonly int IdDt = Shader.PropertyToID("_Dt");
        private static readonly int IdTimeSec = Shader.PropertyToID("_TimeSec");
        private static readonly int IdAmbientWind = Shader.PropertyToID("_AmbientWind");
        private static readonly int IdSpringParams = Shader.PropertyToID("_SpringParams");
        private static readonly int IdObstacleBox = Shader.PropertyToID("_ObstacleBox");
        private static readonly int IdSplatCount = Shader.PropertyToID("_SplatCount");
        private static readonly int IdSplatPosRad = Shader.PropertyToID("_SplatPosRad");
        private static readonly int IdSplatVel = Shader.PropertyToID("_SplatVel");
        private static readonly int IdFluidWindTex = Shader.PropertyToID("_FluidWindTex");
        private static readonly int IdFluidWindPrevTex = Shader.PropertyToID("_FluidWindPrevTex");
        private static readonly int IdFluidWindBounds = Shader.PropertyToID("_FluidWindBounds");
        private static readonly int IdFluidWindActive = Shader.PropertyToID("_FluidWindActive");

        [Header("Core References (Inspector Swappable)")]
        public ComputeShader fluidCompute;
        public Transform followTarget;
        public CultivatorController cultivator;
        public ParticleSystem chaffParticles;

        [Header("Grid & Obstacle")]
        public int gridResolution = 128;
        public float worldCoverage = 64f;
        public Vector4 pavilionObstacle = new Vector4(0f, 0f, 7.2f, 4.9f);

        [Header("Natural Wind & Gusts")]
        public float baseWindAngleDeg = 22f;
        public float windSpeed = 2.6f;
        public float gustStrength = 4.2f;
        public float turbulenceStrength = 2.4f;
        public float vorticityStrength = 5.5f;

        [Header("Reed Spring Response")]
        public float windToBendGain = 1.45f;
        public float springStiffness = 11.5f;
        public float springDamping = 3.2f;

        [Header("Preview & Debug")]
        public bool animateInEditMode = true;
        public bool showDebugOverlay;
        public bool allowStandaloneGustHotkey = false;

        [Header("Weather Coupling (Driven by XianxiaWeatherSystem)")]
        public float weatherWindMultiplier = 1f;
        public float weatherGustBonus;
        public float weatherTurbulenceBonus;
        public float weatherRainIntensity;

        public Vector2 CurrentAmbientWind { get; private set; }
        public float CurrentWindAngleDeg { get; private set; }
        public int ActiveGustWaveCount { get; private set; }

        private RenderTexture _velA, _velB, _curl, _div, _pressA, _pressB, _bendA, _bendB;
        private int _kAdvect, _kCurl, _kVort, _kDiv, _kJacobi, _kProject;
        private bool _kernelsReady, _originInit;
        private int _originCellX, _originCellZ;
        private float _simTime, _lastEditorTick, _squallTimer;
        private Vector3 _lastTargetPos;
        private readonly Vector4[] _splatPosRad = new Vector4[MaxSplats];
        private readonly Vector4[] _splatVel = new Vector4[MaxSplats];
        private readonly GustWave[] _waves = new GustWave[MaxWaves];
        private readonly ExternalSplat[] _extSplats = new ExternalSplat[MaxExternalSplats];
        private int _extSplatCount;
        private ParticleSystem.Particle[] _chaffBuf;

        public void AddTransientSplat(Vector2 worldXZ, float radius, float swirl, Vector2 velXZ, float radialPush)
        {
            if (_extSplatCount >= MaxExternalSplats) return;
            _extSplats[_extSplatCount++] = new ExternalSplat
            {
                pos = worldXZ, vel = velXZ, radius = radius, swirl = swirl, radialPush = radialPush
            };
        }

        public void TriggerGustWave(Vector3 origin, Vector3 dir, float strength = 11f, float radius = 4.6f)
        {
            Vector2 d = new Vector2(dir.x, dir.z);
            if (d.sqrMagnitude < 1e-4f) d = new Vector2(Mathf.Cos(baseWindAngleDeg * Mathf.Deg2Rad), Mathf.Sin(baseWindAngleDeg * Mathf.Deg2Rad));
            d.Normalize();
            int slot = 0;
            float oldest = -1f;
            for (int i = 0; i < MaxWaves; i++)
            {
                if (_waves[i].duration <= 0f) { slot = i; break; }
                if (_waves[i].age > oldest) { oldest = _waves[i].age; slot = i; }
            }
            _waves[slot] = new GustWave { origin = new Vector2(origin.x, origin.z), dir = d, age = 0f, duration = 2.4f, speed = 14f, strength = strength, radius = radius };
        }

        private void OnEnable()
        {
            EnsureResources();
#if UNITY_EDITOR
            EditorApplication.update -= OnEditorUpdate;
            EditorApplication.update += OnEditorUpdate;
            _lastEditorTick = (float)EditorApplication.timeSinceStartup;
#endif
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            EditorApplication.update -= OnEditorUpdate;
#endif
            Shader.SetGlobalFloat(IdFluidWindActive, 0f);
            ReleaseResources();
        }

        private void OnDestroy() => ReleaseResources();

        private void Update()
        {
            if (!Application.isPlaying) return;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.lKey.wasPressedThisFrame) showDebugOverlay = !showDebugOverlay;
                if (allowStandaloneGustHotkey && kb.kKey.wasPressedThisFrame)
                {
                    Vector3 center = GetTargetPosition();
                    Vector3 fwd = followTarget != null ? followTarget.forward : Vector3.forward;
                    Vector3 dir = new Vector3(fwd.x, 0f, fwd.z).normalized;
                    if (dir.sqrMagnitude < 1e-4f) dir = new Vector3(0.92f, 0f, 0.39f);
                    TriggerGustWave(center - dir * 10f - Vector3.Cross(Vector3.up, dir) * 2.5f, dir, 12.5f, 5.0f);
                }
            }
            StepSimulation(Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f));
        }

#if UNITY_EDITOR
        private void OnEditorUpdate()
        {
            if (this == null) { EditorApplication.update -= OnEditorUpdate; return; }
            if (Application.isPlaying || !animateInEditMode || !isActiveAndEnabled || EditorApplication.isCompiling) return;
            float now = (float)EditorApplication.timeSinceStartup;
            float dt = now - _lastEditorTick;
            if (dt < 0.05f) return;
            _lastEditorTick = now;
            StepSimulation(Mathf.Clamp(dt, 0.01f, 0.05f));
            SceneView.RepaintAll();
        }
#endif

        private Vector3 GetTargetPosition()
        {
            if (followTarget != null) return followTarget.position;
#if UNITY_EDITOR
            if (SceneView.lastActiveSceneView != null && SceneView.lastActiveSceneView.camera != null)
                return SceneView.lastActiveSceneView.camera.transform.position;
#endif
            return transform.position;
        }

        public void StepSimulation(float dt)
        {
            if (fluidCompute == null) return;
            if (!EnsureResources()) return;
            dt = Mathf.Clamp(dt, 0.001f, 0.05f);
            _simTime += dt;

            int res = Mathf.Max(32, gridResolution);
            float cellSize = worldCoverage / res;
            Vector3 target = GetTargetPosition();
            int cellX = Mathf.FloorToInt((target.x - worldCoverage * 0.5f) / cellSize);
            int cellZ = Mathf.FloorToInt((target.z - worldCoverage * 0.5f) / cellSize);
            int shiftX = _originInit ? (cellX - _originCellX) : 0;
            int shiftZ = _originInit ? (cellZ - _originCellZ) : 0;
            _originCellX = cellX; _originCellZ = cellZ; _originInit = true;
            float minX = cellX * cellSize, minZ = cellZ * cellSize;

            float t = _simTime;
            float gustWave = Mathf.SmoothStep(0.15f, 0.95f, Mathf.Sin(t * 0.72f) * 0.5f + 0.5f) * 0.65f
                           + Mathf.SmoothStep(0.55f, 0.98f, Mathf.Sin(t * 0.31f + 1.4f) * 0.5f + 0.5f) * 0.85f;
            float angle = baseWindAngleDeg + Mathf.Sin(t * 0.19f) * 26f;
            CurrentWindAngleDeg = angle;
            float rad = angle * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            float effSpeed = windSpeed * Mathf.Max(0.2f, weatherWindMultiplier);
            float effGust = gustStrength + weatherGustBonus;
            float effTurb = turbulenceStrength + weatherTurbulenceBonus;
            Vector2 baseWind = dir * (effSpeed + effGust * gustWave * 0.45f);
            CurrentAmbientWind = baseWind;
            Shader.SetGlobalVector("_WeatherWindVecXZ", new Vector4(baseWind.x, baseWind.y, baseWind.magnitude, gustWave));

            if (weatherRainIntensity > 0.65f)
            {
                _squallTimer -= dt;
                if (_squallTimer <= 0f)
                {
                    _squallTimer = 4.2f;
                    Vector3 upOrigin = target - new Vector3(dir.x, 0f, dir.y) * 18f;
                    TriggerGustWave(upOrigin, new Vector3(dir.x, 0f, dir.y), 11.5f + weatherRainIntensity * 4.5f, 6.8f);
                }
            }

            int splatCount = BuildSplats(target, dt);
            int groups = Mathf.CeilToInt(res / 8f);

            fluidCompute.SetInts(IdGridSize, res, res);
            fluidCompute.SetInts(IdGridShift, shiftX, shiftZ);
            fluidCompute.SetVector(IdGridBounds, new Vector4(minX, minZ, cellSize, 1f / worldCoverage));
            fluidCompute.SetFloat(IdDt, dt);
            fluidCompute.SetFloat(IdTimeSec, _simTime);
            fluidCompute.SetVector(IdAmbientWind, new Vector4(baseWind.x, baseWind.y, effGust * (0.4f + gustWave * 0.6f), effTurb));
            fluidCompute.SetVector(IdSpringParams, new Vector4(windToBendGain, springStiffness, springDamping, vorticityStrength));
            fluidCompute.SetVector(IdObstacleBox, pavilionObstacle);
            fluidCompute.SetInt(IdSplatCount, splatCount);
            fluidCompute.SetVectorArray(IdSplatPosRad, _splatPosRad);
            fluidCompute.SetVectorArray(IdSplatVel, _splatVel);

            // 1. Advect & Force
            fluidCompute.SetTexture(_kAdvect, "_VelSrc", _velA);
            fluidCompute.SetTexture(_kAdvect, "_VelDst", _velB);
            fluidCompute.Dispatch(_kAdvect, groups, groups, 1);
            Swap(ref _velA, ref _velB);

            // 2. Vorticity Confinement
            fluidCompute.SetTexture(_kCurl, "_VelSrc", _velA);
            fluidCompute.SetTexture(_kCurl, "_CurlDst", _curl);
            fluidCompute.Dispatch(_kCurl, groups, groups, 1);
            fluidCompute.SetTexture(_kVort, "_VelSrc", _velA);
            fluidCompute.SetTexture(_kVort, "_CurlSrc", _curl);
            fluidCompute.SetTexture(_kVort, "_VelDst", _velB);
            fluidCompute.Dispatch(_kVort, groups, groups, 1);
            Swap(ref _velA, ref _velB);

            // 3. Divergence + Jacobi Pressure Projection
            fluidCompute.SetTexture(_kDiv, "_VelSrc", _velA);
            fluidCompute.SetTexture(_kDiv, "_DivDst", _div);
            fluidCompute.SetTexture(_kDiv, "_PressDst", _pressA);
            fluidCompute.Dispatch(_kDiv, groups, groups, 1);
            for (int it = 0; it < 8; it++)
            {
                fluidCompute.SetTexture(_kJacobi, "_PressSrc", _pressA);
                fluidCompute.SetTexture(_kJacobi, "_DivSrc", _div);
                fluidCompute.SetTexture(_kJacobi, "_PressDst", _pressB);
                fluidCompute.Dispatch(_kJacobi, groups, groups, 1);
                Swap(ref _pressA, ref _pressB);
            }

            // 4. Project Velocity + Integrate Damped Spring Bend
            fluidCompute.SetTexture(_kProject, "_VelSrc", _velA);
            fluidCompute.SetTexture(_kProject, "_PressSrc", _pressA);
            fluidCompute.SetTexture(_kProject, "_BendSrc", _bendA);
            fluidCompute.SetTexture(_kProject, "_VelDst", _velB);
            fluidCompute.SetTexture(_kProject, "_BendDst", _bendB);
            fluidCompute.Dispatch(_kProject, groups, groups, 1);
            Swap(ref _velA, ref _velB);
            Swap(ref _bendA, ref _bendB);

            Shader.SetGlobalTexture(IdFluidWindTex, _bendA);
            Shader.SetGlobalTexture(IdFluidWindPrevTex, _bendB);
            Shader.SetGlobalVector(IdFluidWindBounds, new Vector4(minX, minZ, 1f / worldCoverage, 1f / worldCoverage));
            Shader.SetGlobalFloat(IdFluidWindActive, 1f);

            UpdateChaffParticles(target, baseWind, dir, gustWave, dt);
        }

        private int BuildSplats(Vector3 target, float dt)
        {
            int count = 0;
            Vector3 moveDelta = _originInit ? (target - _lastTargetPos) : Vector3.zero;
            _lastTargetPos = target;
            Vector2 moveVel = new Vector2(moveDelta.x, moveDelta.z) / Mathf.Max(dt, 0.005f);
            bool flying = cultivator != null && cultivator.IsFlying;
            bool boosting = flying && cultivator.IsFlightBoosting;
            if (cultivator != null)
            {
                Vector3 cv = cultivator.CurrentVelocity;
                if (cv.sqrMagnitude > 0.04f) moveVel = new Vector2(cv.x, cv.z);
            }

            float speed = moveVel.magnitude;
            if (speed > 0.35f || flying)
            {
                float altFactor = flying ? (1f - Mathf.SmoothStep(1.2f, 11.0f, cultivator.FlightAltitudeAboveGround)) : 0f;
                float ge = 1f + 1.35f * altFactor;
                float rad = flying ? (boosting ? 4.8f : 3.6f) * Mathf.Lerp(0.85f, 1.25f, altFactor) : 1.9f;
                float mult = flying ? (boosting ? 2.1f : 1.35f) * Mathf.Lerp(0.85f, 1.2f, altFactor) : 0.85f;
                Vector2 fwd = speed > 0.2f ? moveVel / speed : Vector2.right;
                Vector2 perp = new Vector2(-fwd.y, fwd.x);
                _splatPosRad[count] = new Vector4(target.x, target.z, rad, flying ? 0f : 1.2f);
                _splatVel[count] = new Vector4(moveVel.x * mult, moveVel.y * mult, flying ? (boosting ? 7.5f : 4.8f) * ge : 2.6f, 0f);
                count++;

                if (flying && count + 1 < MaxSplats)
                {
                    float vStr = (boosting ? 10.5f : 6.2f) * ge;
                    Vector2 left = new Vector2(target.x, target.z) + perp * 2.0f - fwd * 1.4f;
                    Vector2 right = new Vector2(target.x, target.z) - perp * 2.0f - fwd * 1.4f;
                    _splatPosRad[count] = new Vector4(left.x, left.y, 2.8f, vStr);
                    _splatVel[count] = new Vector4(moveVel.x * 0.65f, moveVel.y * 0.65f, 0f, 0f);
                    count++;
                    _splatPosRad[count] = new Vector4(right.x, right.y, 2.8f, -vStr);
                    _splatVel[count] = new Vector4(moveVel.x * 0.65f, moveVel.y * 0.65f, 0f, 0f);
                    count++;
                }
            }

            for (int i = 0; i < _extSplatCount && count < MaxSplats; i++)
            {
                ExternalSplat s = _extSplats[i];
                _splatPosRad[count] = new Vector4(s.pos.x, s.pos.y, s.radius, s.swirl);
                _splatVel[count] = new Vector4(s.vel.x, s.vel.y, s.radialPush, 0f);
                count++;
            }
            _extSplatCount = 0;

            int activeWaves = 0;
            for (int i = 0; i < MaxWaves && count < MaxSplats; i++)
            {
                if (_waves[i].duration <= 0f) continue;
                _waves[i].age += dt;
                if (_waves[i].age >= _waves[i].duration) { _waves[i].duration = 0f; continue; }
                activeWaves++;
                float k = _waves[i].age / _waves[i].duration;
                float fade = Mathf.Sin(k * Mathf.PI);
                Vector2 center = _waves[i].origin + _waves[i].dir * (_waves[i].speed * _waves[i].age);
                float swirl = Mathf.Sin(_waves[i].age * 4.5f) * 3.8f * fade;
                _splatPosRad[count] = new Vector4(center.x, center.y, _waves[i].radius, swirl);
                _splatVel[count] = new Vector4(_waves[i].dir.x * _waves[i].strength * fade, _waves[i].dir.y * _waves[i].strength * fade, 2.8f * fade, 0f);
                count++;
            }
            ActiveGustWaveCount = activeWaves;
            return count;
        }

        private void UpdateChaffParticles(Vector3 center, Vector2 baseWind, Vector2 windDir, float gustWave, float dt)
        {
            if (chaffParticles == null || !Application.isPlaying) return;
            int max = chaffParticles.main.maxParticles;
            if (_chaffBuf == null || _chaffBuf.Length < max) _chaffBuf = new ParticleSystem.Particle[max];
            int n = chaffParticles.GetParticles(_chaffBuf);
            float halfW = 18f;
            float speedScale = 1.25f + gustWave * 1.4f;
            for (int i = 0; i < n; i++)
            {
                Vector3 p = _chaffBuf[i].position;
                float turb = Mathf.Sin(p.x * 0.25f + _simTime * 2.1f + i) * 0.85f;
                float lift = Mathf.Cos(p.z * 0.30f + _simTime * 1.7f + i * 0.37f) * 0.45f;
                Vector3 targetV = new Vector3(baseWind.x * speedScale - windDir.y * turb, lift - 0.12f, baseWind.y * speedScale + windDir.x * turb);
                _chaffBuf[i].velocity = Vector3.Lerp(_chaffBuf[i].velocity, targetV, Mathf.Clamp01(dt * 3.5f));
                p += _chaffBuf[i].velocity * dt;
                if (p.x < center.x - halfW) p.x += halfW * 2f;
                else if (p.x > center.x + halfW) p.x -= halfW * 2f;
                if (p.z < center.z - halfW) p.z += halfW * 2f;
                else if (p.z > center.z + halfW) p.z -= halfW * 2f;
                if (p.y < center.y + 0.35f) p.y = center.y + 4.2f;
                else if (p.y > center.y + 4.8f) p.y = center.y + 0.5f;
                _chaffBuf[i].position = p;
            }
            if (n > 0) chaffParticles.SetParticles(_chaffBuf, n);
        }

        private bool EnsureResources()
        {
            if (fluidCompute == null) return false;
            int res = Mathf.Max(32, gridResolution);
            if (!_kernelsReady)
            {
                _kAdvect = fluidCompute.FindKernel("AdvectAndForce");
                _kCurl = fluidCompute.FindKernel("ComputeVorticity");
                _kVort = fluidCompute.FindKernel("ApplyVorticity");
                _kDiv = fluidCompute.FindKernel("ComputeDivergence");
                _kJacobi = fluidCompute.FindKernel("JacobiPressure");
                _kProject = fluidCompute.FindKernel("ProjectAndIntegrateBend");
                _kernelsReady = true;
            }
            if (_velA != null && _velA.width == res) return true;
            ReleaseResources();
            _velA = MakeRT("FluidVelA", res, RenderTextureFormat.RGHalf);
            _velB = MakeRT("FluidVelB", res, RenderTextureFormat.RGHalf);
            _curl = MakeRT("FluidCurl", res, RenderTextureFormat.RHalf);
            _div = MakeRT("FluidDiv", res, RenderTextureFormat.RHalf);
            _pressA = MakeRT("FluidPressA", res, RenderTextureFormat.RHalf);
            _pressB = MakeRT("FluidPressB", res, RenderTextureFormat.RHalf);
            _bendA = MakeRT("FluidBendA", res, RenderTextureFormat.ARGBHalf);
            _bendB = MakeRT("FluidBendB", res, RenderTextureFormat.ARGBHalf);
            _originInit = false;
            return true;
        }

        private static RenderTexture MakeRT(string nm, int res, RenderTextureFormat fmt)
        {
            var rt = new RenderTexture(res, res, 0, fmt, RenderTextureReadWrite.Linear)
            {
                name = nm,
                enableRandomWrite = true,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            rt.Create();
            return rt;
        }

        private static void Swap(ref RenderTexture a, ref RenderTexture b)
        {
            var tmp = a; a = b; b = tmp;
        }

        private void ReleaseResources()
        {
            ReleaseRT(ref _velA); ReleaseRT(ref _velB);
            ReleaseRT(ref _curl); ReleaseRT(ref _div);
            ReleaseRT(ref _pressA); ReleaseRT(ref _pressB);
            ReleaseRT(ref _bendA); ReleaseRT(ref _bendB);
            _originInit = false;
        }

        private static void ReleaseRT(ref RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            if (Application.isPlaying) Destroy(rt); else DestroyImmediate(rt);
            rt = null;
        }

        private void OnGUI()
        {
            if (!showDebugOverlay || _bendA == null) return;
            Rect box = new Rect(18f, Screen.height - 232f, 196f, 214f);
            GUI.Box(box, "");
            GUI.DrawTexture(new Rect(box.x + 8f, box.y + 8f, 180f, 168f), _bendA, ScaleMode.StretchToFill, false);
            float spd = CurrentAmbientWind.magnitude;
            GUI.Label(new Rect(box.x + 8f, box.y + 180f, 180f, 28f), $"风向 {CurrentWindAngleDeg:0}° | {spd:0.0}m/s | 浪:{ActiveGustWaveCount}");
        }
    }
}
