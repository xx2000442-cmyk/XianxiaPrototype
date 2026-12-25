using UnityEngine;
using UnityEngine.InputSystem;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Interactive bronze alchemy furnace wrapping the pure C# AlchemySession
    /// and driving live fire-core emission &amp; flickering light feedback.
    /// </summary>
    public sealed class AlchemyFurnaceStation : MonoBehaviour, IInteractable
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        public FurnaceLightFlicker furnaceFlicker;
        public FurnaceVfxController furnaceVfx;
        public XianxiaCameraRig cameraRig;
        public Renderer fireCoreRenderer;
        public Renderer[] highlightRenderers;
        public Color highlightColor = new Color(1.0f, 0.80f, 0.28f, 1f);

        public PlayerInteractionController ActiveInteractor { get; private set; }
        public AlchemySession ActiveSession { get; private set; }
        public bool IsOpen { get; private set; }
        public int SelectedRecipeIndex { get; private set; }

        public string PromptText => "按 [F] 开炉炼丹";
        public Vector3 InteractPosition => transform.position;
        public bool CanInteract => !IsOpen;
        public Renderer[] HighlightRenderers => highlightRenderers;
        public Color HighlightColor => highlightColor;

        private MaterialPropertyBlock _coreMpb;
        private readonly Color _idleEmissive = new Color(2.2f, 0.85f, 0.22f, 1f);

        private void Start()
        {
            if (cameraRig == null) cameraRig = FindAnyObjectByType<XianxiaCameraRig>();
            furnaceVfx?.ResetIdle();
        }

        public void Interact(PlayerInteractionController interactor) => Open(interactor);

        public void Open(PlayerInteractionController interactor)
        {
            ActiveInteractor = interactor;
            IsOpen = true;
            if (interactor != null)
            {
                interactor.IsPanelOpen = true;
                if (interactor.cultivator != null) interactor.cultivator.SetBenchFocus(true);
            }
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void Close()
        {
            IsOpen = false;
            if (ActiveInteractor != null)
            {
                ActiveInteractor.IsPanelOpen = false;
                if (ActiveInteractor.cultivator != null) ActiveInteractor.cultivator.SetBenchFocus(false);
            }
        }

        public void SelectRecipe(int idx)
        {
            if (ActiveInteractor?.Config?.recipes == null) return;
            SelectedRecipeIndex = Mathf.Clamp(idx, 0, ActiveInteractor.Config.recipes.Length - 1);
        }

        public RecipeDefinition CurrentRecipe
        {
            get
            {
                var recipes = ActiveInteractor?.Config?.recipes;
                if (recipes == null || recipes.Length == 0) return null;
                return recipes[Mathf.Clamp(SelectedRecipeIndex, 0, recipes.Length - 1)];
            }
        }

        public void StartBrew()
        {
            if (ActiveSession != null && ActiveSession.Outcome == AlchemyOutcome.InProgress) return;
            var recipe = CurrentRecipe;
            if (recipe == null || ActiveInteractor == null) return;
            if (!ActiveInteractor.Inventory.TryConsume(recipe))
            {
                ActiveInteractor.ShowToast($"药材不足，无法开炼「{recipe.displayName}」");
                return;
            }
            ActiveSession = new AlchemySession(recipe, ActiveInteractor.Cultivation.AlchemyPressureMult, ActiveInteractor.Cultivation.AlchemyInstabilityMult);
            XianxiaProceduralSfx.PlayFireTick((int)FireLevel.Low);
            ActiveInteractor.ShowToast($"起炉炼制「{recipe.displayName}」！控温 [0-3] / 泄压 [Space]");
        }

        public void SetFire(FireLevel fire)
        {
            if (ActiveSession == null || ActiveSession.Outcome != AlchemyOutcome.InProgress || ActiveSession.Fire == fire) return;
            ActiveSession.SetFire(fire);
            XianxiaProceduralSfx.PlayFireTick((int)fire);
        }

        public void VentPressure()
        {
            if (ActiveSession != null && ActiveSession.TryVentPressure())
            {
                furnaceFlicker?.TriggerBurst(new Color(0.58f, 0.88f, 1.0f), 2.4f, 0.45f);
                furnaceVfx?.PlayVentBurst();
                cameraRig?.AddShake(0.22f);
                XianxiaProceduralSfx.PlayVentHiss();
            }
        }

        private void OnDisable() => ResetVisuals();

        private void Update()
        {
            if (IsOpen && Keyboard.current != null)
            {
                var kb = Keyboard.current;
                if (kb.escapeKey.wasPressedThisFrame) { Close(); return; }
                if (kb.digit0Key.wasPressedThisFrame) SetFire(FireLevel.Off);
                if (kb.digit1Key.wasPressedThisFrame) SetFire(FireLevel.Low);
                if (kb.digit2Key.wasPressedThisFrame) SetFire(FireLevel.Medium);
                if (kb.digit3Key.wasPressedThisFrame) SetFire(FireLevel.High);
                if (kb.spaceKey.wasPressedThisFrame) VentPressure();
            }

            if (ActiveSession != null && ActiveSession.Outcome == AlchemyOutcome.InProgress)
            {
                ActiveSession.Tick(Time.deltaTime);
                ApplySessionFeedback(ActiveSession);

                if (ActiveSession.Outcome == AlchemyOutcome.Succeeded)
                {
                    var q = ActiveSession.ResultQuality;
                    string rName = ActiveSession.Recipe.displayName;
                    ActiveInteractor?.Inventory.AddPill(rName, q);
                    ActiveInteractor?.ShowToast($"丹成！炼出 {PlayerInventory.QualityName(q)}·{rName}", 4.0f);
                    furnaceFlicker?.TriggerBurst(new Color(1.0f, 0.85f, 0.30f), 7.5f, 1.25f);
                    furnaceVfx?.PlaySuccessBurst();
                    cameraRig?.AddShake(0.28f);
                    XianxiaProceduralSfx.PlayPillSuccess();
                    ResetVisuals();
                }
                else if (ActiveSession.Outcome == AlchemyOutcome.Exploded)
                {
                    string rName = ActiveSession.Recipe.displayName;
                    ActiveInteractor?.ShowToast($"轰——丹炉炸裂！「{rName}」化为药渣", 4.0f);
                    furnaceFlicker?.TriggerBurst(new Color(1.0f, 0.20f, 0.08f), 11.0f, 1.4f);
                    furnaceVfx?.PlayExplosionBurst();
                    cameraRig?.AddShake(0.85f);
                    XianxiaProceduralSfx.PlayExplosion();
                    ResetVisuals();
                }
            }
        }

        private void ApplySessionFeedback(AlchemySession s)
        {
            float heatN = Mathf.Clamp01((s.Temperature - 80f) / 760f);
            float pN = Mathf.Clamp01(s.Pressure / 100f);
            bool danger = s.Pressure > 78f || s.Stability < 35f;
            Color hotCol = Color.Lerp(new Color(1.0f, 0.56f, 0.18f), new Color(1.0f, 0.22f, 0.08f), pN);
            furnaceFlicker?.SetAlchemyFeedback(heatN * 3.8f, hotCol, 0.35f + pN * 0.55f, pN * 1.4f);
            furnaceVfx?.ApplyAlchemyState(true, s.Fire, heatN, pN, s.IsInIdealRange, danger);
            if (s.Pressure > 82f) cameraRig?.AddShake(Mathf.Min(0.06f, Time.deltaTime * 0.6f));
            if (fireCoreRenderer != null)
            {
                if (_coreMpb == null) _coreMpb = new MaterialPropertyBlock();
                _coreMpb.SetColor(EmissionColorId, hotCol * (1.8f + heatN * 3.2f));
                fireCoreRenderer.SetPropertyBlock(_coreMpb);
            }
        }

        private void ResetVisuals()
        {
            furnaceFlicker?.SetAlchemyFeedback(0f, _idleEmissive, 0f, 0f);
            furnaceVfx?.ResetIdle();
            fireCoreRenderer?.SetPropertyBlock(null);
        }
    }
}
