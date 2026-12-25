using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Xianxia.Core;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Lightweight programmatic Chinese uGUI HUD for M1 alchemy slice (New Input System safe).
    /// </summary>
    public sealed class AlchemyHudView : MonoBehaviour
    {
        public PlayerInteractionController interactor;
        public AlchemyFurnaceStation furnace;
        public SpatialLightingController lighting;
        public XianxiaWeatherSystem weather;
        public InfiniteTerrainManager infiniteTerrain;
        public Transform CanvasRoot { get; private set; }

        private Font _font;
        private Text _inventoryText, _promptText, _toastText, _recipeInfoText, _statusText, _controlsText;
        private string _lastTimeLabel;
        private GameObject _promptPanel, _toastPanel, _furnacePanel;
        private CanvasGroup _promptCg, _toastCg;
        private RectTransform _promptRt, _toastRt;
        private Image _ctrlTopLine, _promptTopLine;
        private float _promptAlpha, _toastAlpha;
        private Image _tempFill, _tempIdealBand, _pressureFill, _stabilityFill, _progressFill;
        private Text _tempLabel, _pressureLabel, _stabilityLabel, _progressLabel, _brewBtnLabel;
        private Button[] _recipeButtons;
        private Text[] _recipeBtnLabels;
        private Button _brewButton, _ventButton;
        private Button[] _fireButtons = new Button[4];
        private Color[] _fireBaseColors;
        private Text _ventBtnLabel;
        private string _lastCtrlText;

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            EnsureEventSystem();
            BuildCanvas();
        }

        private void Start()
        {
            if (lighting == null) lighting = FindAnyObjectByType<SpatialLightingController>();
            if (weather == null) weather = FindAnyObjectByType<XianxiaWeatherSystem>();
            if (infiniteTerrain == null) infiniteTerrain = FindAnyObjectByType<InfiniteTerrainManager>();
        }

        private void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();
        }

        private void BuildCanvas()
        {
            var canvasGo = new GameObject("AlchemyCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            Transform root = canvasGo.transform;
            CanvasRoot = root;

            var ctrlBar = MakePanel("ControlsBar", root, new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, -20), new Vector2(920, 36), new Color(0.07f, 0.09f, 0.12f, 0.80f), true);
            _ctrlTopLine = ctrlBar.Find("GoldTopLine")?.GetComponent<Image>();
            _controlsText = MakeText("ControlsTxt", ctrlBar, "时辰：正午（T 切换）  |  V 视角  |  Tab 御剑  |  G 服丹  |  P 画风  |  O 四季  |  K 剑气劈浪  |  L 风场  |  H 翼龙算法  |  J 惊避", 15, TextAnchor.MiddleLeft, new Vector2(14, 0), new Vector2(892, 36), new Color(0.92f, 0.91f, 0.86f));
            var invBox = MakePanel("InventoryBox", root, new Vector2(1, 1), new Vector2(1, 1), new Vector2(-24, -24), new Vector2(280, 220), new Color(0.08f, 0.10f, 0.13f, 0.78f), true);
            MakeText("InvTitle", invBox, "灵 囊", 22, TextAnchor.UpperLeft, new Vector2(16, -12), new Vector2(248, 30), new Color(0.98f, 0.85f, 0.45f));
            _inventoryText = MakeText("InvBody", invBox, "", 17, TextAnchor.UpperLeft, new Vector2(16, -46), new Vector2(248, 162), Color.white);

            _promptRt = MakePanel("PromptPanel", root, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0, 72), new Vector2(360, 48), new Color(0.06f, 0.08f, 0.11f, 0.84f), true);
            _promptPanel = _promptRt.gameObject;
            _promptTopLine = _promptRt.Find("GoldTopLine")?.GetComponent<Image>();
            _promptCg = _promptPanel.AddComponent<CanvasGroup>(); _promptCg.alpha = 0f; _promptCg.blocksRaycasts = false;
            _promptText = MakeText("PromptTxt", _promptPanel.transform, "", 22, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(360, 48), new Color(1f, 0.92f, 0.58f), true);

            _toastRt = MakePanel("ToastPanel", root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -32), new Vector2(560, 46), new Color(0.10f, 0.14f, 0.12f, 0.90f), true);
            _toastPanel = _toastRt.gameObject;
            _toastCg = _toastPanel.AddComponent<CanvasGroup>(); _toastCg.alpha = 0f; _toastCg.blocksRaycasts = false;
            _toastText = MakeText("ToastTxt", _toastPanel.transform, "", 21, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(540, 46), new Color(0.85f, 1f, 0.80f), true);

            BuildFurnacePanel(root);
        }

        private void BuildFurnacePanel(Transform root)
        {
            var panel = MakePanel("FurnacePanel", root, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-36, -20), new Vector2(540, 560), new Color(0.07f, 0.09f, 0.12f, 0.90f), true);
            _furnacePanel = panel.gameObject;
            MakeText("Title", panel, "青 铜 丹 炉 · 控 火 微 操", 24, TextAnchor.UpperCenter, new Vector2(0, -16), new Vector2(500, 34), new Color(1f, 0.85f, 0.42f));

            _recipeButtons = new Button[3];
            _recipeBtnLabels = new Text[3];
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var btn = MakeButton($"RecipeBtn_{i}", panel, new Vector2(28 + i * 164, -64), new Vector2(154, 42), new Color(0.18f, 0.22f, 0.28f), "", out var lbl);
                btn.onClick.AddListener(() => furnace?.SelectRecipe(idx));
                _recipeButtons[i] = btn;
                _recipeBtnLabels[i] = lbl;
            }

            _recipeInfoText = MakeText("RecipeInfo", panel, "", 17, TextAnchor.UpperLeft, new Vector2(28, -118), new Vector2(484, 54), new Color(0.88f, 0.92f, 0.96f));
            _brewButton = MakeButton("BrewBtn", panel, new Vector2(28, -178), new Vector2(484, 44), new Color(0.24f, 0.52f, 0.36f), "起 炉 炼 丹", out _brewBtnLabel);
            _brewButton.onClick.AddListener(() => furnace?.StartBrew());

            _tempFill = MakeBar(panel, "炉温", -242, new Color(1.0f, 0.58f, 0.18f), out _tempLabel, out _tempIdealBand);
            _pressureFill = MakeBar(panel, "灵压", -298, new Color(0.35f, 0.78f, 0.96f), out _pressureLabel, out _);
            _stabilityFill = MakeBar(panel, "稳定", -354, new Color(0.44f, 0.84f, 0.52f), out _stabilityLabel, out _);
            _progressFill = MakeBar(panel, "进度", -410, new Color(0.98f, 0.84f, 0.32f), out _progressLabel, out _);

            string[] fNames = { "熄火 [0]", "小火 [1]", "中火 [2]", "猛火 [3]" };
            _fireBaseColors = new[] { new Color(0.24f, 0.26f, 0.30f), new Color(0.48f, 0.34f, 0.20f), new Color(0.72f, 0.38f, 0.16f), new Color(0.78f, 0.20f, 0.14f) };
            for (int i = 0; i < 4; i++)
            {
                FireLevel lv = (FireLevel)i;
                var fb = MakeButton($"Fire_{i}", panel, new Vector2(28 + i * 123, -468), new Vector2(115, 38), _fireBaseColors[i], fNames[i], out _);
                fb.onClick.AddListener(() => furnace?.SetFire(lv));
                _fireButtons[i] = fb;
            }

            _ventButton = MakeButton("VentBtn", panel, new Vector2(28, -514), new Vector2(236, 36), new Color(0.20f, 0.44f, 0.58f), "泄 压 降 温 [Space]", out _ventBtnLabel);
            _ventButton.onClick.AddListener(() => furnace?.VentPressure());
            var closeBtn = MakeButton("CloseBtn", panel, new Vector2(276, -514), new Vector2(236, 36), new Color(0.34f, 0.26f, 0.26f), "离 炉 [Esc]", out _);
            closeBtn.onClick.AddListener(() => furnace?.Close());

            _statusText = MakeText("Status", panel, "", 15, TextAnchor.LowerCenter, new Vector2(28, -554), new Vector2(484, 18), new Color(0.72f, 0.78f, 0.84f));
            _furnacePanel.SetActive(false);
        }

        private void Update()
        {
            if (_controlsText != null)
            {
                var ctrl = interactor != null ? interactor.cultivator : null;
                string bLabel = infiniteTerrain != null ? $"{infiniteTerrain.CurrentBiomeLabel}({infiniteTerrain.CurrentLogicalChunk.x},{infiniteTerrain.CurrentLogicalChunk.y})" : "灵草青原(0,0)";
                string next;
                if (ctrl != null && ctrl.IsFlying)
                {
                    float spd = ctrl.CurrentVelocity.magnitude;
                    next = $"御剑 · {bLabel} · 高 {ctrl.FlightAltitudeAboveGround:0.0}m · 速 {spd:0.0}m/s  |  Space/Ctrl 升降  |  Shift 疾行  |  K 剑气  |  Tab 降落";
                }
                else
                {
                    string label = lighting != null ? lighting.CurrentTimeLabel : "正午";
                    string wLabel = weather != null ? weather.CurrentWeatherLabel : "晴朗";
                    _lastTimeLabel = label;
                    next = $"{bLabel} · {label}·{wLabel}（T/R）  |  V 视角  |  Tab 御剑  |  G 服丹  |  O 四季  |  K 剑气  |  L 风场  |  H 翼龙";
                }
                if (next != _lastCtrlText) { _lastCtrlText = next; _controlsText.text = next; }
            }
            if (_ctrlTopLine != null)
            {
                bool flying = interactor != null && interactor.cultivator != null && interactor.cultivator.IsFlying;
                Color tgt = flying ? new Color(0.38f, 0.92f, 1.0f, 0.85f) : new Color(0.95f, 0.80f, 0.40f, 0.72f);
                _ctrlTopLine.color = Color.Lerp(_ctrlTopLine.color, tgt, 1f - Mathf.Exp(-8f * Time.deltaTime));
            }
            if (interactor == null) return;
            _inventoryText.text = $"{interactor.Inventory.BuildHerbsSummary(interactor.Config)}\n\n— 丹药 —\n{interactor.Inventory.BuildPillsSummary()}";

            float dt = Time.deltaTime;
            bool toastWant = interactor.ToastRemaining > 0f && !string.IsNullOrEmpty(interactor.ToastMessage);
            float toastTgt = toastWant ? Mathf.Clamp01(interactor.ToastRemaining / 0.45f) : 0f;
            if (toastWant) _toastText.text = interactor.ToastMessage;
            _toastAlpha = Mathf.MoveTowards(_toastAlpha, toastTgt, dt * 10f);
            _toastPanel.SetActive(_toastAlpha > 0.01f);
            if (_toastCg != null) _toastCg.alpha = _toastAlpha;
            if (_toastRt != null) _toastRt.anchoredPosition = new Vector2(0f, Mathf.Lerp(-24f, -32f, _toastAlpha));

            bool promptWant = !interactor.IsPanelOpen && interactor.FocusedTarget != null;
            if (promptWant) _promptText.text = interactor.FocusedTarget.PromptText;
            _promptAlpha = Mathf.MoveTowards(_promptAlpha, promptWant ? 1f : 0f, dt * 9f);
            _promptPanel.SetActive(_promptAlpha > 0.01f);
            if (_promptCg != null) _promptCg.alpha = _promptAlpha;
            if (_promptRt != null) _promptRt.anchoredPosition = new Vector2(0f, Mathf.Lerp(62f, 74f, _promptAlpha));
            if (_promptTopLine != null && promptWant)
                _promptTopLine.color = new Color(1.0f, 0.84f, 0.42f, 0.60f + 0.35f * (0.5f + 0.5f * Mathf.Sin(Time.time * 4.2f)));

            bool showFurnace = furnace != null && furnace.IsOpen;
            _furnacePanel.SetActive(showFurnace);
            if (showFurnace) UpdateFurnaceUI();
        }

        private void UpdateFurnaceUI()
        {
            var recipes = interactor.Config?.recipes;
            if (recipes != null)
            {
                for (int i = 0; i < _recipeButtons.Length && i < recipes.Length; i++)
                {
                    bool sel = i == furnace.SelectedRecipeIndex;
                    _recipeButtons[i].image.color = sel ? new Color(0.32f, 0.44f, 0.58f) : new Color(0.16f, 0.20f, 0.25f);
                    _recipeBtnLabels[i].text = recipes[i].displayName;
                }
            }

            var rec = furnace.CurrentRecipe;
            var s = furnace.ActiveSession;
            bool brewing = s != null && s.Outcome == AlchemyOutcome.InProgress;
            if (rec != null)
            {
                string need = "";
                for (int i = 0; i < rec.ingredients.Length; i++)
                {
                    var ing = rec.ingredients[i];
                    var hd = interactor.Config.FindHerb(ing.herbId);
                    string hName = hd != null ? hd.displayName : ing.herbId;
                    need += $"{hName} {interactor.Inventory.GetHerbCount(ing.herbId)}/{ing.count}  ";
                }
                _recipeInfoText.text = $"需求：{need}\n理想温区：{rec.idealTempMin:0}°C ~ {rec.idealTempMax:0}°C";
            }

            _brewButton.interactable = !brewing && rec != null && interactor.Inventory.CanCraft(rec);
            _brewBtnLabel.text = brewing ? "炼 制 中 ..." : "起 炉 炼 丹";
            _ventButton.interactable = brewing && s.VentCooldown <= 0f;
            if (_ventBtnLabel != null)
                _ventBtnLabel.text = (brewing && s.VentCooldown > 0.05f) ? $"泄压冷却 ({s.VentCooldown:0.0}s)" : "泄 压 降 温 [Space]";
            for (int i = 0; i < _fireButtons.Length && _fireBaseColors != null; i++)
            {
                if (_fireButtons[i] == null) continue;
                bool active = brewing && (int)s.Fire == i;
                _fireButtons[i].image.color = active ? new Color(1.0f, 0.72f, 0.24f) : Color.Lerp(_fireBaseColors[i], new Color(0.14f, 0.16f, 0.20f), 0.52f);
            }

            float temp = s != null ? s.Temperature : 180f;
            float pres = s != null ? s.Pressure : 0f;
            float stab = s != null ? s.Stability : 100f;
            float prog = s != null ? s.Progress : 0f;
            SetBar(_tempFill, temp / 1000f, s != null && s.IsInIdealRange ? new Color(0.45f, 0.92f, 0.46f) : new Color(1f, 0.56f, 0.18f));
            _tempLabel.text = $"炉温 {temp:0}°C";
            if (rec != null)
            {
                var rt = _tempIdealBand.rectTransform;
                rt.anchorMin = new Vector2(Mathf.Clamp01(rec.idealTempMin / 1000f), 0f);
                rt.anchorMax = new Vector2(Mathf.Clamp01(rec.idealTempMax / 1000f), 1f);
                rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            }
            SetBar(_pressureFill, pres / 100f, pres > 80f ? new Color(0.95f, 0.25f, 0.18f) : new Color(0.35f, 0.78f, 0.96f));
            _pressureLabel.text = $"灵压 {pres:0}%";
            SetBar(_stabilityFill, stab / 100f, stab < 35f ? new Color(0.96f, 0.30f, 0.20f) : new Color(0.44f, 0.84f, 0.52f));
            _stabilityLabel.text = $"稳定 {stab:0}%";
            SetBar(_progressFill, prog, new Color(0.98f, 0.84f, 0.32f));
            _progressLabel.text = $"进度 {prog * 100f:0}%";
            if (brewing)
            {
                bool danger = s.Pressure > 78f || s.Stability < 35f;
                if (danger) { _statusText.color = new Color(1f, 0.36f, 0.28f); _statusText.text = "【灵压过载！速按 Space 泄压】"; }
                else if (s.IsInIdealRange) { _statusText.color = new Color(0.45f, 0.98f, 0.62f); _statusText.text = "【火候恰当 · 灵气凝丹中】"; }
                else { _statusText.color = new Color(1f, 0.84f, 0.44f); _statusText.text = $"当前火候：{s.Fire} · 调节 [0-3] 进入绿区"; }
            }
            else
            {
                _statusText.color = new Color(0.72f, 0.78f, 0.84f);
                _statusText.text = s != null && s.Outcome == AlchemyOutcome.Succeeded ? $"上次成丹：{PlayerInventory.QualityName(s.ResultQuality)}·{s.Recipe.displayName}" : (s != null && s.Outcome == AlchemyOutcome.Exploded ? "上次炼丹炸炉，请重新起炉" : "选定丹方后点击起炉");
            }
        }

        private RectTransform MakePanel(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pos, Vector2 size, Color col, bool goldTopBar = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = col;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = aMin;
            rt.anchoredPosition = pos; rt.sizeDelta = size;
            if (goldTopBar)
            {
                var lineGo = new GameObject("GoldTopLine");
                lineGo.transform.SetParent(go.transform, false);
                var lineImg = lineGo.AddComponent<Image>();
                lineImg.color = new Color(0.95f, 0.80f, 0.40f, 0.72f);
                lineImg.raycastTarget = false;
                var lrt = lineGo.GetComponent<RectTransform>();
                lrt.anchorMin = new Vector2(0f, 1f); lrt.anchorMax = new Vector2(1f, 1f);
                lrt.pivot = new Vector2(0.5f, 1f);
                lrt.anchoredPosition = Vector2.zero; lrt.sizeDelta = new Vector2(0f, 2f);
            }
            return rt;
        }

        private Text MakeText(string name, Transform parent, string text, int size, TextAnchor align, Vector2 pos, Vector2 box, Color col, bool stretch = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var t = go.AddComponent<Text>();
            t.font = _font; t.text = text; t.fontSize = size; t.alignment = align; t.color = col;
            t.raycastTarget = false;
            var rt = go.GetComponent<RectTransform>();
            if (stretch)
            {
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            }
            else
            {
                rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1);
                rt.anchoredPosition = pos; rt.sizeDelta = box;
            }
            return t;
        }

        private Button MakeButton(string name, Transform parent, Vector2 pos, Vector2 size, Color col, string label, out Text lbl)
        {
            var rt = MakePanel(name, parent, new Vector2(0, 1), new Vector2(0, 1), pos, size, col);
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = rt.GetComponent<Image>();
            lbl = MakeText("Lbl", rt, label, 16, TextAnchor.MiddleCenter, Vector2.zero, size, Color.white, true);
            return btn;
        }

        private Image MakeBar(Transform parent, string caption, float y, Color col, out Text label, out Image idealBand)
        {
            label = MakeText(caption + "Lbl", parent, caption, 16, TextAnchor.MiddleLeft, new Vector2(28, y), new Vector2(140, 22), new Color(0.9f, 0.92f, 0.95f));
            var bg = MakePanel(caption + "Bg", parent, new Vector2(0, 1), new Vector2(0, 1), new Vector2(28, y - 22), new Vector2(484, 22), new Color(0.14f, 0.16f, 0.20f));
            var bandRt = MakePanel("IdealBand", bg, new Vector2(0.3f, 0f), new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero, new Color(0.30f, 0.85f, 0.42f, 0.30f));
            idealBand = bandRt.GetComponent<Image>();
            idealBand.gameObject.SetActive(caption == "炉温");
            var fillRt = MakePanel("Fill", bg, new Vector2(0, 0), new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero, col);
            return fillRt.GetComponent<Image>();
        }

        private static void SetBar(Image fill, float ratio, Color col)
        {
            var rt = fill.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            fill.color = col;
        }
    }
}
