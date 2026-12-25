using System.Collections.Generic;
using ProceduralControl;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Fires glowing horizontal crescent Sword-Qi slashes (K outdoors, or Right-Click while flying locked)
    /// that cleave through the ink-wash reed sea via triple fluid-wind vortices, dynamic light, trail, and sparks.
    /// </summary>
    public sealed class SwordQiSlashController : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private const int MaxActiveSlashes = 6;

        private sealed class ActiveSlash
        {
            public GameObject go;
            public Transform tf;
            public Renderer meshRenderer;
            public Light glowLight;
            public Vector3 dirXZ;
            public float age;
            public float duration;
            public float speed;
            public bool alertedDrake;
        }

        [Header("References")]
        public CultivatorController cultivator;
        public XianxiaCameraRig cameraRig;
        public FluidWindFieldController fluidWind;
        public ProceduralCreatureController drake;

        [Header("Visual Assets")]
        public Mesh crescentMesh;
        public Material slashMaterial;
        public Material sparkMaterial;

        [Header("Tuning")]
        public float cooldown = 0.42f;
        public float slashSpeed = 22f;
        public float slashDuration = 1.45f;

        private readonly List<ActiveSlash> _active = new List<ActiveSlash>(MaxActiveSlashes);
        private float _cooldownTimer;
        private MaterialPropertyBlock _mpb;

        private void Awake()
        {
            if (cultivator == null) cultivator = GetComponent<CultivatorController>();
            if (cameraRig == null) cameraRig = Object.FindAnyObjectByType<XianxiaCameraRig>();
            if (fluidWind == null) fluidWind = Object.FindAnyObjectByType<FluidWindFieldController>();
            if (drake == null) drake = Object.FindAnyObjectByType<ProceduralCreatureController>();
            _mpb = new MaterialPropertyBlock();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            _cooldownTimer = Mathf.Max(0f, _cooldownTimer - dt);

            bool indoor = cameraRig != null && (cameraRig.CurrentMode == SpatialCameraMode.Indoor || cameraRig.CurrentMode == SpatialCameraMode.BenchFocus);
            bool blocked = indoor || (cultivator != null && cultivator.IsBenchFocused);
            if (!blocked && _cooldownTimer <= 0f)
            {
                var kb = Keyboard.current;
                var mouse = Mouse.current;
                bool pressK = kb != null && kb.kKey.wasPressedThisFrame;
                bool pressFlightRmb = cultivator != null && cultivator.IsFlying
                    && Cursor.lockState == CursorLockMode.Locked
                    && mouse != null && mouse.rightButton.wasPressedThisFrame;
                if (pressK || pressFlightRmb)
                {
                    Vector3 fwd = cameraRig != null ? cameraRig.CameraForwardXZ : transform.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 1e-4f) fwd = transform.forward;
                    fwd.Normalize();
                    Vector3 origin = transform.position + Vector3.up * 1.15f + fwd * 1.45f;
                    FireSlash(origin, fwd);
                    _cooldownTimer = cooldown;
                }
            }
            UpdateActiveSlashes(dt);
        }

        public GameObject FireSlash(Vector3 origin, Vector3 forwardDir)
        {
            if (_active.Count >= MaxActiveSlashes) RemoveAt(0);
            Vector3 dirXZ = new Vector3(forwardDir.x, 0f, forwardDir.z);
            if (dirXZ.sqrMagnitude < 1e-4f) dirXZ = Vector3.forward;
            dirXZ.Normalize();

            XianxiaProceduralSfx.PlaySwordQiSlash();
            if (cameraRig != null) { cameraRig.AddShake(0.24f); cameraRig.AddFovImpulse(4.5f); }
            if (fluidWind != null) fluidWind.TriggerGustWave(origin, dirXZ, 13.5f, 5.4f);

            var go = new GameObject("SwordQiSlash");
            go.transform.position = origin;
            go.transform.rotation = Quaternion.LookRotation(dirXZ, Vector3.up);
            Renderer mr = null;
            if (crescentMesh != null)
            {
                go.AddComponent<MeshFilter>().sharedMesh = crescentMesh;
                var meshR = go.AddComponent<MeshRenderer>();
                meshR.sharedMaterial = slashMaterial;
                meshR.shadowCastingMode = ShadowCastingMode.Off;
                meshR.receiveShadows = false;
                mr = meshR;
            }

            var trail = go.AddComponent<TrailRenderer>();
            trail.time = 0.28f; trail.minVertexDistance = 0.15f;
            trail.startWidth = 0.52f; trail.endWidth = 0.04f;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            if (slashMaterial != null) trail.sharedMaterial = slashMaterial;

            var lGo = new GameObject("SlashLight"); lGo.transform.SetParent(go.transform, false);
            var light = lGo.AddComponent<Light>();
            light.type = LightType.Point; light.color = new Color(0.32f, 0.94f, 1.0f);
            light.range = 7.0f; light.intensity = 3.5f; light.shadows = LightShadows.None;

            if (sparkMaterial != null)
            {
                var pGo = new GameObject("SlashSparks"); pGo.transform.SetParent(go.transform, false);
                var ps = pGo.AddComponent<ParticleSystem>();
                var main = ps.main; main.loop = true; main.maxParticles = 48;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.8f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
                main.startColor = new Color(0.55f, 0.98f, 1.0f, 0.92f);
                var em = ps.emission; em.rateOverTime = 42f;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(2.6f, 0.25f, 0.5f);
                var pr = ps.GetComponent<ParticleSystemRenderer>();
                pr.sharedMaterial = sparkMaterial; pr.shadowCastingMode = ShadowCastingMode.Off;
            }

            FoliageWindGlobals.RegisterInteractor(go.transform, 2.8f);
            _active.Add(new ActiveSlash { go = go, tf = go.transform, meshRenderer = mr, glowLight = light, dirXZ = dirXZ, age = 0f, duration = slashDuration, speed = slashSpeed });
            return go;
        }

        private void UpdateActiveSlashes(float dt)
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var s = _active[i];
                s.age += dt;
                if (s.go == null || s.age >= s.duration) { RemoveAt(i); continue; }

                Vector3 pos = s.tf.position + s.dirXZ * (s.speed * dt);
                float gY = Terrain.activeTerrain != null
                    ? Terrain.activeTerrain.SampleHeight(pos) + Terrain.activeTerrain.transform.position.y
                    : 0f;
                pos.y = Mathf.Max(gY + 1.55f, Mathf.Lerp(pos.y, gY + 1.85f, Mathf.Clamp01(dt * 2.8f)));
                s.tf.position = pos;

                float k = s.age / s.duration;
                s.tf.localScale = Vector3.one * Mathf.Lerp(0.85f, 1.45f, k);
                float fade = s.duration - s.age < 0.35f ? Mathf.Clamp01((s.duration - s.age) / 0.35f) : 1f;
                if (s.glowLight != null) s.glowLight.intensity = 3.5f * fade;
                if (s.meshRenderer != null && _mpb != null)
                {
                    _mpb.SetColor(BaseColorId, new Color(0.08f, 0.92f, 1.18f, 0.98f * fade));
                    s.meshRenderer.SetPropertyBlock(_mpb);
                }

                if (fluidWind != null)
                {
                    Vector2 p = new Vector2(pos.x, pos.z);
                    Vector2 d = new Vector2(s.dirXZ.x, s.dirXZ.z);
                    Vector2 perp = new Vector2(-d.y, d.x);
                    fluidWind.AddTransientSplat(p, 3.2f, 0f, d * 16f, 8.0f * fade);
                    fluidWind.AddTransientSplat(p + perp * 1.55f, 2.4f, 9.5f * fade, d * 9f, 2.2f * fade);
                    fluidWind.AddTransientSplat(p - perp * 1.55f, 2.4f, -9.5f * fade, d * 9f, 2.2f * fade);
                }

                if (!s.alertedDrake && drake != null && Vector3.Distance(drake.transform.position, pos) < 11f)
                {
                    s.alertedDrake = true;
                    drake.NotifyIncomingThreat(pos);
                }
            }
        }

        private void RemoveAt(int i)
        {
            var s = _active[i];
            if (s.tf != null) FoliageWindGlobals.UnregisterInteractor(s.tf);
            if (s.go != null) Destroy(s.go);
            _active.RemoveAt(i);
        }

        private void OnDisable()
        {
            for (int i = _active.Count - 1; i >= 0; i--) RemoveAt(i);
        }
    }
}
