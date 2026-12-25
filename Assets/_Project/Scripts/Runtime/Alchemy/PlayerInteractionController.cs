using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Owns PlayerInventory, loads Resources/Data/alchemy_config.json, scans nearby IInteractables,
    /// drives the Render Graph interact outline, and handles the F interact key.
    /// </summary>
    public sealed class PlayerInteractionController : MonoBehaviour
    {
        public CultivatorController cultivator;
        public CultivatorVfxController cultivatorVfx;
        public float interactRange = 3.3f;

        public AlchemyConfigData Config { get; private set; }
        public PlayerInventory Inventory { get; } = new PlayerInventory();
        public CultivationState Cultivation { get; } = new CultivationState();
        public IInteractable FocusedTarget { get; private set; }
        public string ToastMessage { get; private set; }
        public float ToastRemaining { get; private set; }
        public bool IsPanelOpen { get; set; }
        public bool IsMeditating { get; set; }

        private readonly List<IInteractable> _interactables = new List<IInteractable>(24);

        private void Awake()
        {
            if (cultivator == null) cultivator = GetComponent<CultivatorController>();
            if (cultivatorVfx == null) cultivatorVfx = GetComponent<CultivatorVfxController>();
            LoadConfig();
        }

        private void Start()
        {
            _interactables.Clear();
            var behaviours = FindObjectsByType<MonoBehaviour>();
            for (int i = 0; i < behaviours.Length; i++)
                if (behaviours[i] is IInteractable item) _interactables.Add(item);
        }

        private void OnDisable()
        {
            InteractableHighlightRegistry.Clear();
        }

        public void RegisterInteractable(IInteractable item)
        {
            if (item != null && !_interactables.Contains(item)) _interactables.Add(item);
        }

        public void UnregisterInteractable(IInteractable item)
        {
            if (item != null) _interactables.Remove(item);
        }

        public void ShowToast(string message, float duration = 2.6f)
        {
            ToastMessage = message;
            ToastRemaining = duration;
        }

        public bool ConsumeBestPill()
        {
            if (!Inventory.TryConsumeBestPill(out string rName, out PillQuality q))
            {
                ShowToast("灵囊中暂无可用丹药");
                return false;
            }
            Cultivation.ApplyPillEffect(rName, q, out string fx);
            Color tint = rName == "回春丹" ? new Color(0.40f, 0.96f, 0.62f, 1f) : (rName == "筑基灵丹" ? new Color(1.0f, 0.72f, 0.28f, 1f) : new Color(0.42f, 0.88f, 1.0f, 1f));
            cultivatorVfx?.PlayPillConsumeFx(tint);
            ShowToast($"服下 {PlayerInventory.QualityName(q)}·{rName}：{fx}", 3.4f);
            return true;
        }

        private void Update()
        {
            if (ToastRemaining > 0f) ToastRemaining = Mathf.Max(0f, ToastRemaining - Time.deltaTime);
            Cultivation.Tick(Time.deltaTime, cultivator != null && cultivator.IsFlightBoosting, IsMeditating);
            if (Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame)
                ConsumeBestPill();

            if (IsPanelOpen || (cultivator != null && cultivator.IsFlying))
            {
                FocusedTarget = null;
                InteractableHighlightRegistry.Clear();
                return;
            }

            IInteractable best = null;
            float bestDistSq = interactRange * interactRange;
            Vector3 pos = transform.position;
            for (int i = 0; i < _interactables.Count; i++)
            {
                var cand = _interactables[i];
                if (cand == null || !cand.CanInteract) continue;
                float dSq = (cand.InteractPosition - pos).sqrMagnitude;
                if (dSq <= bestDistSq) { bestDistSq = dSq; best = cand; }
            }

            FocusedTarget = best;
            if (best != null)
                InteractableHighlightRegistry.SetTargets(best.HighlightRenderers, best.HighlightColor);
            else
                InteractableHighlightRegistry.Clear();

            if (best != null && Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
                best.Interact(this);
        }

        private void LoadConfig()
        {
            TextAsset asset = Resources.Load<TextAsset>("Data/alchemy_config");
            if (asset != null) Config = JsonUtility.FromJson<AlchemyConfigData>(asset.text);
            if (Config == null || Config.recipes == null || Config.recipes.Length == 0)
                Config = new AlchemyConfigData { herbs = new HerbDefinition[0], recipes = new RecipeDefinition[0] };
        }
    }
}
