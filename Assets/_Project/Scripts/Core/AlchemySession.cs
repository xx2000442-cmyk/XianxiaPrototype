using System;

namespace Xianxia.Core
{
    /// <summary>
    /// Pure C# alchemy furnace simulation: temperature equilibrium, spirit pressure, venting,
    /// quality grading, and furnace explosion (zero Unity dependencies).
    /// </summary>
    public sealed class AlchemySession
    {
        public RecipeDefinition Recipe { get; }
        public FireLevel Fire { get; private set; } = FireLevel.Low;
        public float Temperature { get; private set; } = 180f;
        public float Pressure { get; private set; }
        public float Progress { get; private set; }
        public float Stability { get; private set; } = 100f;
        public float VentCooldown { get; private set; }
        public AlchemyOutcome Outcome { get; private set; } = AlchemyOutcome.InProgress;
        public PillQuality ResultQuality { get; private set; } = PillQuality.Ruined;

        public bool IsInIdealRange =>
            Temperature >= Recipe.idealTempMin && Temperature <= Recipe.idealTempMax;

        private float _qualityAccum;
        private float _qualityWeight;
        private readonly float _pressureMult;
        private readonly float _instabilityMult;

        public AlchemySession(RecipeDefinition recipe, float pressureMult = 1f, float instabilityMult = 1f)
        {
            Recipe = recipe ?? throw new ArgumentNullException(nameof(recipe));
            _pressureMult = pressureMult > 0.05f ? pressureMult : 1f;
            _instabilityMult = instabilityMult > 0.05f ? instabilityMult : 1f;
        }

        public void SetFire(FireLevel fire)
        {
            if (Outcome == AlchemyOutcome.InProgress) Fire = fire;
        }

        public bool TryVentPressure()
        {
            if (Outcome != AlchemyOutcome.InProgress || VentCooldown > 0f) return false;
            Pressure = Math.Max(0f, Pressure - 28f);
            Temperature = Math.Max(40f, Temperature - 42f);
            VentCooldown = 1.1f;
            return true;
        }

        public void Tick(float dt)
        {
            if (Outcome != AlchemyOutcome.InProgress || dt <= 0f) return;
            if (VentCooldown > 0f) VentCooldown = Math.Max(0f, VentCooldown - dt);

            float heat = Fire switch
            {
                FireLevel.Low => 72f,
                FireLevel.Medium => 152f,
                FireLevel.High => 248f,
                _ => 0f
            };
            float cool = (Temperature - 25f) * 0.24f;
            Temperature = Clamp(Temperature + (heat - cool) * dt, 25f, 1000f);

            float fireMult = Fire switch
            {
                FireLevel.High => 1.55f,
                FireLevel.Medium => 0.92f,
                FireLevel.Low => 0.35f,
                _ => 0f
            };
            if (Fire >= FireLevel.Medium || Temperature > Recipe.idealTempMin)
            {
                float overheat = Temperature > Recipe.idealTempMax
                    ? (Temperature - Recipe.idealTempMax) * 0.08f
                    : 0f;
                Pressure += (Recipe.pressureRate * fireMult + overheat) * _pressureMult * dt;
            }
            if (Fire == FireLevel.Off) Pressure -= 12f * dt;
            else if (Fire == FireLevel.Low) Pressure -= 4f * dt;
            Pressure = Clamp(Pressure, 0f, 100f);

            float minT = Recipe.idealTempMin - 25f;
            float maxT = Recipe.idealTempMax + 25f;
            if (Temperature >= minT && Temperature <= maxT)
            {
                float mid = (Recipe.idealTempMin + Recipe.idealTempMax) * 0.5f;
                float half = Math.Max(1f, (Recipe.idealTempMax - Recipe.idealTempMin) * 0.5f);
                float proximity = Clamp(1f - Math.Abs(Temperature - mid) / (half + 30f), 0f, 1f);
                float zoneFactor = 0.65f + 0.55f * proximity;
                Progress += (dt / Math.Max(1f, Recipe.brewSeconds)) * zoneFactor;
                _qualityAccum += (0.45f + 0.55f * proximity) * dt;
                _qualityWeight += dt;
            }

            if (Temperature > Recipe.idealTempMax + 75f) Stability -= 16f * _instabilityMult * dt;
            if (Pressure > 80f) Stability -= 24f * _instabilityMult * dt;
            Stability = Clamp(Stability, 0f, 100f);

            if (Stability <= 0f || Pressure >= 100f)
            {
                Outcome = AlchemyOutcome.Exploded;
                ResultQuality = PillQuality.Ruined;
                return;
            }

            if (Progress >= 1f)
            {
                Progress = 1f;
                Outcome = AlchemyOutcome.Succeeded;
                float avgQ = _qualityWeight > 0.01f ? _qualityAccum / _qualityWeight : 0.4f;
                float score = avgQ * 0.7f + (Stability / 100f) * 0.3f;
                if (score >= 0.86f) ResultQuality = PillQuality.Supreme;
                else if (score >= 0.68f) ResultQuality = PillQuality.High;
                else if (score >= 0.48f) ResultQuality = PillQuality.Medium;
                else ResultQuality = PillQuality.Low;
            }
        }

        private static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    }
}
