using System;
using System.Collections.Generic;

namespace Xianxia.Core
{
    /// <summary>
    /// Pure C# cultivation progression: Qi, realms, flight boost stamina, pill buffs, and breakthroughs.
    /// Zero UnityEngine references so it runs in standalone Core verification.
    /// </summary>
    public sealed class CultivationState
    {
        private static readonly string[] RealmNames =
            { "炼气一层", "炼气二层", "炼气三层", "筑基初期", "筑基中期", "筑基圆满", "金丹大道" };
        private static readonly float[] RealmQiCaps = { 100f, 160f, 240f, 340f, 480f, 660f, 999f };

        public int RealmIndex { get; private set; }
        public string RealmName => RealmNames[RealmIndex];
        public float CurrentQi { get; private set; }
        public float MaxQi => RealmQiCaps[RealmIndex];
        public float QiRatio => Clamp01(CurrentQi / MaxQi);
        public bool CanBreakthrough => CurrentQi >= MaxQi && RealmIndex < RealmNames.Length - 1;

        private bool _boostExhausted;

        public float Stamina { get; private set; } = 100f;
        public float MaxStamina => 100f + RealmIndex * 15f;
        public float StaminaRatio => Clamp01(Stamina / MaxStamina);
        public bool HasBoostStamina => !_boostExhausted && Stamina > 2f;

        public float MeditationBuffRemaining { get; private set; }
        public float FlightBuffRemaining { get; private set; }
        public float AlchemyBuffRemaining { get; private set; }

        public float FlightSpeedBonus => RealmIndex * 1.4f + (FlightBuffRemaining > 0f ? 4.5f : 0f);
        public float AlchemyPressureMult => AlchemyBuffRemaining > 0f ? 0.72f : 1.0f;
        public float AlchemyInstabilityMult => AlchemyBuffRemaining > 0f ? 0.55f : 1.0f;

        public void Tick(float dt, bool isFlightBoosting, bool isMeditating)
        {
            if (dt <= 0f) return;
            if (MeditationBuffRemaining > 0f) MeditationBuffRemaining = Math.Max(0f, MeditationBuffRemaining - dt);
            if (FlightBuffRemaining > 0f) FlightBuffRemaining = Math.Max(0f, FlightBuffRemaining - dt);
            if (AlchemyBuffRemaining > 0f) AlchemyBuffRemaining = Math.Max(0f, AlchemyBuffRemaining - dt);

            if (isFlightBoosting)
            {
                float drain = FlightBuffRemaining > 0f ? 7.2f : 16f;
                Stamina = Math.Max(0f, Stamina - drain * dt);
                if (Stamina <= 0.5f) _boostExhausted = true;
            }
            else
            {
                float regen = isMeditating ? 48f : 22f;
                Stamina = Math.Min(MaxStamina, Stamina + regen * dt);
                if (_boostExhausted && Stamina >= 22f) _boostExhausted = false;
            }

            if (isMeditating)
            {
                float trickle = 3.5f * (MeditationBuffRemaining > 0f ? 1.65f : 1f);
                CurrentQi = Math.Min(MaxQi * 1.25f, CurrentQi + trickle * dt);
            }
        }

        public float ApplyMeditationBreath(bool perfect)
        {
            float gain = (perfect ? 22f : 9f) * (MeditationBuffRemaining > 0f ? 1.65f : 1f);
            CurrentQi = Math.Min(MaxQi * 1.25f, CurrentQi + gain);
            return gain;
        }

        public void ApplyPillEffect(string recipeName, PillQuality quality, out string summary)
        {
            float qMult = quality switch
            {
                PillQuality.Low => 0.8f, PillQuality.Medium => 1.1f,
                PillQuality.High => 1.4f, PillQuality.Supreme => 1.8f, _ => 0.5f
            };
            if (recipeName == "聚气丹")
            {
                float qi = 28f * qMult; CurrentQi = Math.Min(MaxQi * 1.25f, CurrentQi + qi);
                MeditationBuffRemaining = 45f;
                summary = $"灵气 +{qi:0} · 聚灵吐纳 45s";
            }
            else if (recipeName == "回春丹")
            {
                float qi = 14f * qMult; CurrentQi = Math.Min(MaxQi * 1.25f, CurrentQi + qi);
                Stamina = MaxStamina; _boostExhausted = false; FlightBuffRemaining = 60f;
                summary = $"灵力回满 · 灵气 +{qi:0} · 御风轻身 60s";
            }
            else
            {
                float qi = 58f * qMult; CurrentQi = Math.Min(MaxQi * 1.25f, CurrentQi + qi);
                AlchemyBuffRemaining = 60f;
                summary = $"灵气 +{qi:0} · 稳炉固元 60s";
            }
        }

        public bool TryBreakthrough(out string newRealm)
        {
            if (!CanBreakthrough) { newRealm = RealmName; return false; }
            CurrentQi = Math.Max(0f, CurrentQi - MaxQi);
            RealmIndex++;
            Stamina = MaxStamina;
            _boostExhausted = false;
            newRealm = RealmName;
            return true;
        }

        public string BuildBuffSummary()
        {
            var parts = new List<string>(3);
            if (MeditationBuffRemaining > 0f) parts.Add($"聚灵 {MeditationBuffRemaining:0}s");
            if (FlightBuffRemaining > 0f) parts.Add($"御风 {FlightBuffRemaining:0}s");
            if (AlchemyBuffRemaining > 0f) parts.Add($"稳炉 {AlchemyBuffRemaining:0}s");
            return parts.Count == 0 ? "" : string.Join(" · ", parts);
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }
}