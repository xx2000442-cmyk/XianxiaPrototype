using UnityEngine;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Character aura VFX controller for pill consumption, meditation breaths, and realm breakthroughs.
    /// Reuses existing particle material slot for seamless external-asset replacement.
    /// </summary>
    public sealed class CultivatorVfxController : MonoBehaviour
    {
        public ParticleSystem auraParticles;
        public Light auraLight;
        public XianxiaCameraRig cameraRig;

        private float _flashTimer;
        private float _flashDuration = 0.6f;
        private float _flashPeak;
        private Color _flashColor = Color.white;

        private void Awake()
        {
            if (cameraRig == null) cameraRig = FindAnyObjectByType<XianxiaCameraRig>();
            if (auraLight != null) auraLight.intensity = 0f;
        }

        private void Update()
        {
            if (auraLight == null || _flashTimer <= 0f) return;
            _flashTimer = Mathf.Max(0f, _flashTimer - Time.deltaTime);
            float t = _flashTimer / Mathf.Max(0.05f, _flashDuration);
            auraLight.color = _flashColor;
            auraLight.intensity = _flashPeak * t * t;
        }

        public void PlayPillConsumeFx(Color tint)
        {
            EmitBurst(tint, 28);
            TriggerFlash(tint, 3.6f, 0.65f);
            XianxiaProceduralSfx.PlayHerbPickup();
        }

        public void PlayMeditationPulse(bool perfect)
        {
            Color col = perfect ? new Color(0.95f, 0.88f, 0.36f, 1f) : new Color(0.42f, 0.88f, 0.92f, 1f);
            EmitBurst(col, perfect ? 34 : 14);
            TriggerFlash(col, perfect ? 3.2f : 1.5f, perfect ? 0.55f : 0.35f);
            if (perfect) XianxiaProceduralSfx.PlayHerbPickup();
        }

        public void PlayBreakthroughFx()
        {
            Color gold = new Color(1.0f, 0.86f, 0.34f, 1f);
            Color cyan = new Color(0.38f, 0.96f, 0.88f, 1f);
            EmitBurst(gold, 45);
            EmitBurst(cyan, 30);
            TriggerFlash(gold, 7.5f, 1.45f);
            cameraRig?.AddShake(0.45f);
            XianxiaProceduralSfx.PlayPillSuccess();
        }

        private void EmitBurst(Color color, int count)
        {
            if (auraParticles == null) return;
            var p = new ParticleSystem.EmitParams { startColor = color };
            auraParticles.Emit(p, count);
        }

        private void TriggerFlash(Color color, float peak, float duration)
        {
            _flashColor = color;
            _flashPeak = peak;
            _flashDuration = Mathf.Max(0.1f, duration);
            _flashTimer = _flashDuration;
        }
    }
}