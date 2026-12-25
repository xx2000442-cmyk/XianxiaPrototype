using UnityEngine;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Visual feedback controller for the sculpted bronze alchemy cauldron:
    /// lid rattle/pop, body tremor, spirit rune ring glow, rising embers, and pressure steam.
    /// </summary>
    public sealed class FurnaceVfxController : MonoBehaviour
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public Transform furnaceLid;
        public Transform cauldronBody;
        public Renderer spiritRingRenderer;
        public ParticleSystem emberParticles;
        public ParticleSystem steamParticles;

        private Vector3 _lidBaseLocalPos, _bodyBaseLocalPos;
        private Quaternion _lidBaseLocalRot = Quaternion.identity;
        private bool _cached;
        private MaterialPropertyBlock _ringMpb;
        private float _lidPopOffset, _lidPopVel;

        private void Awake() => EnsureCached();

        private void EnsureCached()
        {
            if (_cached) return;
            if (furnaceLid != null) { _lidBaseLocalPos = furnaceLid.localPosition; _lidBaseLocalRot = furnaceLid.localRotation; }
            if (cauldronBody != null) _bodyBaseLocalPos = cauldronBody.localPosition;
            _cached = true;
        }

        private void Update()
        {
            if (_lidPopOffset > 0.0005f || Mathf.Abs(_lidPopVel) > 0.0005f)
            {
                _lidPopOffset = Mathf.SmoothDamp(_lidPopOffset, 0f, ref _lidPopVel, 0.16f);
                if (furnaceLid != null && !Application.isEditor) return;
            }
        }

        public void ApplyAlchemyState(bool brewing, FireLevel fire, float tempNorm, float pressureNorm, bool inIdealRange, bool danger)
        {
            EnsureCached();
            if (emberParticles != null)
            {
                var em = emberParticles.emission;
                em.rateOverTime = !brewing ? 3f : (fire == FireLevel.High ? 34f : (fire == FireLevel.Medium ? 18f : (fire == FireLevel.Low ? 8f : 2f)));
                var main = emberParticles.main;
                main.startColor = danger ? new Color(1f, 0.24f, 0.10f) : (inIdealRange ? new Color(0.42f, 1f, 0.62f) : new Color(1f, 0.64f, 0.20f));
            }
            if (steamParticles != null)
            {
                var sm = steamParticles.emission;
                sm.rateOverTime = pressureNorm >= 0.62f ? Mathf.Lerp(4f, 24f, (pressureNorm - 0.62f) / 0.38f) : 0f;
            }
            if (furnaceLid != null)
            {
                float rattle = pressureNorm > 0.45f ? (pressureNorm - 0.45f) : 0f;
                float lift = rattle * 0.16f + _lidPopOffset;
                float tilt = Mathf.Sin(Time.time * 44f) * rattle * 14f;
                float roll = Mathf.Cos(Time.time * 39f) * rattle * 10f;
                furnaceLid.localPosition = _lidBaseLocalPos + Vector3.up * lift;
                furnaceLid.localRotation = _lidBaseLocalRot * Quaternion.Euler(tilt, 0f, roll);
            }
            if (cauldronBody != null)
            {
                float shake = pressureNorm > 0.72f ? (pressureNorm - 0.72f) * 0.08f : 0f;
                cauldronBody.localPosition = _bodyBaseLocalPos + new Vector3(
                    Mathf.Sin(Time.time * 57f) * shake, 0f, Mathf.Cos(Time.time * 63f) * shake);
            }
            if (spiritRingRenderer != null)
            {
                spiritRingRenderer.enabled = brewing;
                if (_ringMpb == null) _ringMpb = new MaterialPropertyBlock();
                Color emCol;
                if (!brewing) emCol = new Color(0.45f, 0.30f, 0.12f);
                else if (danger) emCol = new Color(3.2f, 0.25f, 0.12f) * (0.75f + 0.45f * Mathf.Sin(Time.time * 18f));
                else if (inIdealRange) emCol = new Color(0.45f, 2.4f, 1.15f) * (0.85f + 0.25f * Mathf.Sin(Time.time * 5f));
                else emCol = Color.Lerp(new Color(1.2f, 0.65f, 0.18f), new Color(2.1f, 1.05f, 0.28f), tempNorm);
                _ringMpb.SetColor(EmissionColorId, emCol);
                _ringMpb.SetColor(BaseColorId, new Color(Mathf.Clamp01(emCol.r * 0.6f), Mathf.Clamp01(emCol.g * 0.6f), Mathf.Clamp01(emCol.b * 0.6f), 1f));
                spiritRingRenderer.SetPropertyBlock(_ringMpb);
            }
        }

        public void PlayVentBurst()
        {
            _lidPopOffset = 0.08f;
            if (steamParticles != null)
            {
                var p = new ParticleSystem.EmitParams { startColor = new Color(0.68f, 0.94f, 1f, 0.85f) };
                steamParticles.Emit(p, 24);
            }
        }

        public void PlaySuccessBurst()
        {
            _lidPopOffset = 0.10f;
            if (emberParticles != null)
            {
                var p = new ParticleSystem.EmitParams { startColor = new Color(1f, 0.88f, 0.34f, 1f) };
                emberParticles.Emit(p, 45);
            }
        }

        public void PlayExplosionBurst()
        {
            _lidPopOffset = 0.28f;
            if (emberParticles != null)
            {
                var ep = new ParticleSystem.EmitParams { startColor = new Color(1f, 0.28f, 0.08f, 1f) };
                emberParticles.Emit(ep, 55);
            }
            if (steamParticles != null)
            {
                var sp = new ParticleSystem.EmitParams { startColor = new Color(0.45f, 0.12f, 0.10f, 0.9f) };
                steamParticles.Emit(sp, 35);
            }
        }

        public void ResetIdle()
        {
            EnsureCached();
            _lidPopOffset = 0f; _lidPopVel = 0f;
            if (furnaceLid != null) { furnaceLid.localPosition = _lidBaseLocalPos; furnaceLid.localRotation = _lidBaseLocalRot; }
            if (cauldronBody != null) cauldronBody.localPosition = _bodyBaseLocalPos;
            ApplyAlchemyState(false, FireLevel.Off, 0f, 0f, false, false);
        }
    }
}