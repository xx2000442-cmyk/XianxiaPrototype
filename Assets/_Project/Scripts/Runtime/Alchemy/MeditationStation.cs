using UnityEngine;
using UnityEngine.InputSystem;

namespace Xianxia.Runtime
{
    /// <summary>
    /// 2F meditation mat station: rhythm-based Qi breathing minigame and realm breakthroughs.
    /// </summary>
    public sealed class MeditationStation : MonoBehaviour, IInteractable
    {
        public const float SweetMin = 0.40f;
        public const float SweetMax = 0.60f;

        public Renderer[] highlightRenderers;
        public Color highlightColor = new Color(0.38f, 0.92f, 0.88f, 1f);
        public float cycleSpeed = 0.95f;

        public PlayerInteractionController ActiveInteractor { get; private set; }
        public bool IsOpen { get; private set; }
        public float CycleCursor { get; private set; } = 0.5f;
        public float BreathCooldown { get; private set; }
        public string LastFeedback { get; private set; } = "";

        public string PromptText => "按 [F] 打坐吐纳";
        public Vector3 InteractPosition => transform.position;
        public bool CanInteract => !IsOpen;
        public Renderer[] HighlightRenderers => highlightRenderers;
        public Color HighlightColor => highlightColor;

        private float _phase;

        public void Interact(PlayerInteractionController interactor) => Open(interactor);

        public void Open(PlayerInteractionController interactor)
        {
            ActiveInteractor = interactor;
            IsOpen = true;
            LastFeedback = "针入青区按 [Space] 引气入体";
            if (interactor != null)
            {
                interactor.IsPanelOpen = true;
                interactor.IsMeditating = true;
                interactor.cultivator?.SetBenchFocus(true);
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
                ActiveInteractor.IsMeditating = false;
                ActiveInteractor.cultivator?.SetBenchFocus(false);
            }
        }

        public void TryDrawBreath()
        {
            if (!IsOpen || ActiveInteractor == null || BreathCooldown > 0f) return;
            bool perfect = CycleCursor >= SweetMin && CycleCursor <= SweetMax;
            float gain = ActiveInteractor.Cultivation.ApplyMeditationBreath(perfect);
            BreathCooldown = 0.42f;
            ActiveInteractor.cultivatorVfx?.PlayMeditationPulse(perfect);
            LastFeedback = perfect ? $"周天圆满！灵气 +{gain:0}" : $"吐纳微滞 · 灵气 +{gain:0}";
        }

        public void TryBreakthrough()
        {
            if (!IsOpen || ActiveInteractor == null) return;
            if (!ActiveInteractor.Cultivation.TryBreakthrough(out string realm))
            {
                LastFeedback = "灵气未满，尚不可破境";
                return;
            }
            ActiveInteractor.cultivatorVfx?.PlayBreakthroughFx();
            ActiveInteractor.ShowToast($"恭喜突破至【{realm}】！灵力上限与遁速提升！", 4.2f);
            LastFeedback = $"突破成功：{realm}";
        }

        private void Update()
        {
            if (!IsOpen) return;
            _phase += Time.deltaTime * cycleSpeed;
            CycleCursor = Mathf.PingPong(_phase, 1f);
            if (BreathCooldown > 0f) BreathCooldown = Mathf.Max(0f, BreathCooldown - Time.deltaTime);

            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.escapeKey.wasPressedThisFrame) { Close(); return; }
            if (kb.spaceKey.wasPressedThisFrame) TryDrawBreath();
            if (kb.bKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame) TryBreakthrough();
        }
    }
}
