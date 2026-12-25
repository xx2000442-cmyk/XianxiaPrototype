using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Xianxia.Runtime
{
    /// <summary>
    /// 2F scripture bookshelf station: read-only alchemy &amp; cultivation codex driven by live JSON config.
    /// </summary>
    public sealed class ScriptureShelfStation : MonoBehaviour, IInteractable
    {
        public Renderer[] highlightRenderers;
        public Color highlightColor = new Color(1.0f, 0.84f, 0.42f, 1f);

        public PlayerInteractionController ActiveInteractor { get; private set; }
        public bool IsOpen { get; private set; }

        public string PromptText => "按 [F] 研读丹道玉简";
        public Vector3 InteractPosition => transform.position;
        public bool CanInteract => !IsOpen;
        public Renderer[] HighlightRenderers => highlightRenderers;
        public Color HighlightColor => highlightColor;

        public void Interact(PlayerInteractionController interactor) => Open(interactor);

        public void Open(PlayerInteractionController interactor)
        {
            ActiveInteractor = interactor;
            IsOpen = true;
            if (interactor != null)
            {
                interactor.IsPanelOpen = true;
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
                ActiveInteractor.cultivator?.SetBenchFocus(false);
            }
        }

        public string BuildCodexText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("【丹方总览】");
            var cfg = ActiveInteractor?.Config;
            if (cfg?.recipes != null)
            {
                for (int i = 0; i < cfg.recipes.Length; i++)
                {
                    var r = cfg.recipes[i];
                    sb.Append($"· {r.displayName}（理想温区 {r.idealTempMin:0}–{r.idealTempMax:0}°C）：");
                    if (r.ingredients != null)
                    {
                        for (int k = 0; k < r.ingredients.Length; k++)
                        {
                            var hd = cfg.FindHerb(r.ingredients[k].herbId);
                            sb.Append($"{(hd != null ? hd.displayName : r.ingredients[k].herbId)}×{r.ingredients[k].count} ");
                        }
                    }
                    sb.AppendLine();
                }
            }
            sb.AppendLine("\n【服丹功效（按 [G] 服用最高品阶成丹）】");
            sb.AppendLine("· 聚气丹：增进灵气 + 聚灵吐纳 45s（打坐收益 ×1.65）");
            sb.AppendLine("· 回春丹：回满灵力 + 御风轻身 60s（疾行加速且耗力减半）");
            sb.AppendLine("· 筑基灵丹：大量灵气 + 稳炉固元 60s（控压 -28%、抗爆）");
            sb.AppendLine("\n【灵草采集地】");
            sb.AppendLine("· 青木莲 / 凝露草：庭院四周与灵泉池畔");
            sb.AppendLine("· 赤阳芝：东侧栈道与观景亭");
            sb.AppendLine("· 玄岩参：西南石阶与悬崖观云台");
            return sb.ToString();
        }

        private void Update()
        {
            if (IsOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                Close();
        }
    }
}
