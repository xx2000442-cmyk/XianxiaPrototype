using System;
using System.Collections.Generic;
using System.Text;

namespace Xianxia.Core
{
    public enum FiveElement { Wood = 0, Fire = 1, Earth = 2, Metal = 3, Water = 4 }
    public enum FireLevel { Off = 0, Low = 1, Medium = 2, High = 3 }
    public enum PillQuality { Ruined = 0, Low = 1, Medium = 2, High = 3, Supreme = 4 }
    public enum AlchemyOutcome { InProgress = 0, Succeeded = 1, Exploded = 2 }

    [Serializable]
    public sealed class HerbDefinition
    {
        public string id;
        public string displayName;
        public int element;
        public string colorHex;
    }

    [Serializable]
    public sealed class RecipeIngredient
    {
        public string herbId;
        public int count;
    }

    [Serializable]
    public sealed class RecipeDefinition
    {
        public string id;
        public string displayName;
        public float idealTempMin;
        public float idealTempMax;
        public float brewSeconds;
        public float pressureRate;
        public RecipeIngredient[] ingredients;
    }

    [Serializable]
    public sealed class AlchemyConfigData
    {
        public HerbDefinition[] herbs;
        public RecipeDefinition[] recipes;

        public HerbDefinition FindHerb(string id)
        {
            if (herbs == null) return null;
            for (int i = 0; i < herbs.Length; i++)
                if (herbs[i] != null && herbs[i].id == id) return herbs[i];
            return null;
        }

        public RecipeDefinition FindRecipe(string id)
        {
            if (recipes == null) return null;
            for (int i = 0; i < recipes.Length; i++)
                if (recipes[i] != null && recipes[i].id == id) return recipes[i];
            return null;
        }
    }

    public sealed class PlayerInventory
    {
        private readonly Dictionary<string, int> _herbs = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _pills = new Dictionary<string, int>();
        public event Action Changed;

        public void AddHerb(string herbId, int count = 1)
        {
            if (string.IsNullOrEmpty(herbId) || count <= 0) return;
            _herbs.TryGetValue(herbId, out int cur);
            _herbs[herbId] = cur + count;
            Changed?.Invoke();
        }

        public int GetHerbCount(string herbId) =>
            herbId != null && _herbs.TryGetValue(herbId, out int cur) ? cur : 0;

        public bool CanCraft(RecipeDefinition recipe)
        {
            if (recipe == null || recipe.ingredients == null) return false;
            for (int i = 0; i < recipe.ingredients.Length; i++)
                if (GetHerbCount(recipe.ingredients[i].herbId) < recipe.ingredients[i].count)
                    return false;
            return true;
        }

        public bool TryConsume(RecipeDefinition recipe)
        {
            if (!CanCraft(recipe)) return false;
            for (int i = 0; i < recipe.ingredients.Length; i++)
            {
                var ing = recipe.ingredients[i];
                _herbs[ing.herbId] = GetHerbCount(ing.herbId) - ing.count;
            }
            Changed?.Invoke();
            return true;
        }

        public void AddPill(string recipeName, PillQuality quality)
        {
            string key = $"{QualityName(quality)}·{recipeName}";
            _pills.TryGetValue(key, out int cur);
            _pills[key] = cur + 1;
            Changed?.Invoke();
        }

        public bool TryConsumeBestPill(out string recipeName, out PillQuality quality)
        {
            recipeName = null; quality = PillQuality.Ruined;
            string bestKey = null; int bestScore = -1;
            foreach (var kv in _pills)
            {
                if (kv.Value <= 0) continue;
                int dot = kv.Key.IndexOf('·');
                if (dot <= 0 || dot >= kv.Key.Length - 1) continue;
                PillQuality q = ParseQuality(kv.Key.Substring(0, dot));
                if ((int)q > bestScore)
                {
                    bestScore = (int)q; bestKey = kv.Key;
                    quality = q; recipeName = kv.Key.Substring(dot + 1);
                }
            }
            if (bestKey == null) return false;
            int left = _pills[bestKey] - 1;
            if (left <= 0) _pills.Remove(bestKey); else _pills[bestKey] = left;
            Changed?.Invoke();
            return true;
        }

        private static PillQuality ParseQuality(string s) => s switch
        {
            "极品" => PillQuality.Supreme, "上品" => PillQuality.High,
            "中品" => PillQuality.Medium, "下品" => PillQuality.Low, _ => PillQuality.Ruined
        };

        public int GetTotalPills()
        {
            int sum = 0;
            foreach (var kv in _pills) sum += kv.Value;
            return sum;
        }

        public string BuildHerbsSummary(AlchemyConfigData cfg)
        {
            var sb = new StringBuilder();
            if (cfg != null && cfg.herbs != null)
            {
                for (int i = 0; i < cfg.herbs.Length; i++)
                {
                    var h = cfg.herbs[i];
                    sb.Append($"{h.displayName}: {GetHerbCount(h.id)}");
                    if (i < cfg.herbs.Length - 1) sb.Append('\n');
                }
            }
            return sb.ToString();
        }

        public string BuildPillsSummary()
        {
            if (_pills.Count == 0) return "暂无成丹";
            var sb = new StringBuilder();
            int i = 0;
            foreach (var kv in _pills)
            {
                if (i++ > 0) sb.Append('\n');
                sb.Append($"{kv.Key} x{kv.Value}");
            }
            return sb.ToString();
        }

        public static string QualityName(PillQuality q) => q switch
        {
            PillQuality.Supreme => "极品",
            PillQuality.High => "上品",
            PillQuality.Medium => "中品",
            PillQuality.Low => "下品",
            _ => "废渣"
        };
    }
}
