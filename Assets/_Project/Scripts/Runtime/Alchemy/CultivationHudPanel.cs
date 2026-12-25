using UnityEngine;
using UnityEngine.UI;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Unified uGUI panels for cultivation realm/Qi/stamina, 2F meditation rhythm, and scripture codex.
    /// </summary>
    public sealed class CultivationHudPanel : MonoBehaviour
    {
        public AlchemyHudView hud;
        public PlayerInteractionController interactor;
        public MeditationStation meditation;
        public ScriptureShelfStation scripture;

        private Font _font;
        private Text _realmTxt, _buffTxt, _qiTxt, _stmTxt, _medFeedbackTxt, _codexBodyTxt;
        private Image _qiFill, _stmFill;
        private RectTransform _cursorRt;
        private Button _pillBtn, _breakBtn;
        private Text _pillBtnLbl;
        private GameObject _medPanel, _codexPanel;
        private float _dispQi, _dispStm = 1f;

        private void Start()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (hud == null) hud = GetComponent<AlchemyHudView>();
            if (hud == null || hud.CanvasRoot == null) return;
            BuildStatusStrip(hud.CanvasRoot);
            BuildMeditationPanel(hud.CanvasRoot);
            BuildCodexPanel(hud.CanvasRoot);
        }

        private void BuildStatusStrip(Transform root)
        {
            var box = Box("CultStatusBox", root, new Vector2(0, 1), new Vector2(24, -64), new Vector2(520, 82), new Color(0.07f, 0.09f, 0.12f, 0.82f), true);
            _realmTxt = Txt("Realm", box, "炼气一层", 18, TextAnchor.MiddleLeft, new Vector2(14, -10), new Vector2(140, 26), new Color(1f, 0.86f, 0.44f));
            _buffTxt = Txt("Buffs", box, "", 14, TextAnchor.MiddleLeft, new Vector2(150, -10), new Vector2(240, 26), new Color(0.68f, 0.96f, 0.78f));
            _pillBtn = Btn("PillBtn", box, new Vector2(396, -10), new Vector2(110, 26), new Color(0.24f, 0.46f, 0.34f), "[G] 无丹", out _pillBtnLbl);
            _pillBtn.onClick.AddListener(() => interactor?.ConsumeBestPill());

            _qiFill = Bar(box, "Qi", new Vector2(14, -48), new Vector2(240, 20), new Color(0.95f, 0.78f, 0.30f), out _qiTxt);
            _stmFill = Bar(box, "Stm", new Vector2(266, -48), new Vector2(240, 20), new Color(0.32f, 0.78f, 0.96f), out _stmTxt);
        }

        private void BuildMeditationPanel(Transform root)
        {
            var box = Box("MeditationPanel", root, new Vector2(0.5f, 0f), new Vector2(-260, 132), new Vector2(520, 132), new Color(0.06f, 0.08f, 0.12f, 0.90f), true);
            _medPanel = box.gameObject;
            Txt("Title", box, "打 坐 吐 纳 · 周 天 运 行", 19, TextAnchor.MiddleCenter, new Vector2(16, -8), new Vector2(488, 26), new Color(0.55f, 0.96f, 0.90f));
            var track = Box("Track", box, new Vector2(0, 1), new Vector2(28, -42), new Vector2(464, 22), new Color(0.14f, 0.17f, 0.22f, 1f), false);
            var sweet = Box("Sweet", track, new Vector2(MeditationStation.SweetMin, 0f), Vector2.zero, Vector2.zero, new Color(0.32f, 0.92f, 0.60f, 0.48f), false);
            sweet.anchorMax = new Vector2(MeditationStation.SweetMax, 1f); sweet.offsetMin = Vector2.zero; sweet.offsetMax = Vector2.zero;
            _cursorRt = Box("Cursor", track, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(8, 0), new Color(1f, 0.94f, 0.48f, 1f), false);
            _cursorRt.anchorMax = new Vector2(0.5f, 1f); _cursorRt.pivot = new Vector2(0.5f, 0.5f); _cursorRt.offsetMin = new Vector2(-4, -3); _cursorRt.offsetMax = new Vector2(4, 3);
            _medFeedbackTxt = Txt("Feedback", box, "针入青区按 [Space] 引气入体  |  [Esc] 收功", 15, TextAnchor.MiddleCenter, new Vector2(16, -68), new Vector2(488, 22), new Color(0.92f, 0.92f, 0.88f));
            _breakBtn = Btn("BreakBtn", box, new Vector2(28, -96), new Vector2(226, 28), new Color(0.68f, 0.50f, 0.16f), "[B] 破 境 突 破", out _);
            _breakBtn.onClick.AddListener(() => meditation?.TryBreakthrough());
            var closeBtn = Btn("CloseMed", box, new Vector2(266, -96), new Vector2(226, 28), new Color(0.28f, 0.24f, 0.26f), "[Esc] 收 功 起 身", out _);
            closeBtn.onClick.AddListener(() => meditation?.Close());
            _medPanel.SetActive(false);
        }

        private void BuildCodexPanel(Transform root)
        {
            var box = Box("CodexPanel", root, new Vector2(0.5f, 0.5f), new Vector2(-290, 200), new Vector2(580, 400), new Color(0.06f, 0.08f, 0.12f, 0.93f), true);
            _codexPanel = box.gameObject;
            Txt("Title", box, "丹 道 玉 简 · 功 法 总 录", 22, TextAnchor.MiddleCenter, new Vector2(20, -14), new Vector2(540, 32), new Color(1f, 0.86f, 0.44f));
            _codexBodyTxt = Txt("Body", box, "", 16, TextAnchor.UpperLeft, new Vector2(28, -56), new Vector2(524, 286), new Color(0.92f, 0.92f, 0.88f));
            var close = Btn("CloseCodex", box, new Vector2(180, -352), new Vector2(220, 34), new Color(0.30f, 0.26f, 0.24f), "合 上 玉 简 [Esc]", out _);
            close.onClick.AddListener(() => scripture?.Close());
            _codexPanel.SetActive(false);
        }

        private void Update()
        {
            if (interactor == null || _realmTxt == null) return;
            var c = interactor.Cultivation;
            float dt = Time.deltaTime;
            float pulse = 0.78f + 0.22f * Mathf.Sin(Time.time * 5.0f);
            string buffs = c.BuildBuffSummary();
            _realmTxt.text = c.CanBreakthrough ? $"{c.RealmName} · 可破境" : c.RealmName;
            _realmTxt.color = c.CanBreakthrough ? new Color(1f, 0.88f, 0.34f) * pulse : new Color(1f, 0.86f, 0.44f);
            _buffTxt.text = (c.CanBreakthrough && string.IsNullOrEmpty(buffs)) ? "可破境 · 二楼蒲团[B]" : buffs;

            int pillCount = interactor.Inventory.GetTotalPills();
            _pillBtn.interactable = pillCount > 0;
            _pillBtn.image.color = pillCount > 0 ? new Color(0.22f, 0.56f, 0.38f) : new Color(0.18f, 0.20f, 0.24f);
            if (_pillBtnLbl != null) _pillBtnLbl.text = pillCount > 0 ? $"[G] 服丹 ({pillCount})" : "[G] 无丹";

            _dispQi = Mathf.Lerp(_dispQi, c.QiRatio, 1f - Mathf.Exp(-10f * dt));
            _dispStm = Mathf.Lerp(_dispStm, c.StaminaRatio, 1f - Mathf.Exp(-10f * dt));
            Color qiCol = c.CanBreakthrough ? new Color(1f, 0.88f, 0.30f) * pulse : new Color(0.45f, 0.88f, 0.62f);
            SetFill(_qiFill, _dispQi, qiCol);
            _qiTxt.text = $"灵气 {c.CurrentQi:0}/{c.MaxQi:0}";
            SetFill(_stmFill, _dispStm, c.StaminaRatio < 0.25f ? new Color(0.95f, 0.35f, 0.26f) : new Color(0.32f, 0.78f, 0.96f));
            _stmTxt.text = $"灵力 {c.Stamina:0}/{c.MaxStamina:0}";

            bool medOpen = meditation != null && meditation.IsOpen;
            _medPanel.SetActive(medOpen);
            if (medOpen)
            {
                _cursorRt.anchorMin = new Vector2(meditation.CycleCursor, 0f); _cursorRt.anchorMax = new Vector2(meditation.CycleCursor, 1f);
                _medFeedbackTxt.text = meditation.LastFeedback;
                _breakBtn.interactable = c.CanBreakthrough;
            }
            bool codOpen = scripture != null && scripture.IsOpen;
            _codexPanel.SetActive(codOpen);
            if (codOpen) _codexBodyTxt.text = scripture.BuildCodexText();
        }

        private RectTransform Box(string n, Transform p, Vector2 a, Vector2 pos, Vector2 sz, Color col, bool gold)
        {
            var g = new GameObject(n); g.transform.SetParent(p, false);
            g.AddComponent<Image>().color = col;
            var rt = g.GetComponent<RectTransform>(); rt.anchorMin = a; rt.anchorMax = a; rt.pivot = new Vector2(0, 1); rt.anchoredPosition = pos; rt.sizeDelta = sz;
            if (gold) { var l = new GameObject("Gold"); l.transform.SetParent(g.transform, false); var li = l.AddComponent<Image>(); li.color = new Color(0.95f, 0.80f, 0.40f, 0.72f); li.raycastTarget = false; var lr = l.GetComponent<RectTransform>(); lr.anchorMin = new Vector2(0, 1); lr.anchorMax = Vector2.one; lr.pivot = new Vector2(0.5f, 1); lr.sizeDelta = new Vector2(0, 2); }
            return rt;
        }
        private Text Txt(string n, Transform p, string s, int fs, TextAnchor al, Vector2 pos, Vector2 sz, Color c)
        {
            var g = new GameObject(n); g.transform.SetParent(p, false); var t = g.AddComponent<Text>(); t.font = _font; t.text = s; t.fontSize = fs; t.alignment = al; t.color = c; t.raycastTarget = false;
            var rt = g.GetComponent<RectTransform>(); rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1); rt.anchoredPosition = pos; rt.sizeDelta = sz; return t;
        }
        private Button Btn(string n, Transform p, Vector2 pos, Vector2 sz, Color c, string lbl, out Text tx)
        {
            var rt = Box(n, p, new Vector2(0, 1), pos, sz, c, false); var b = rt.gameObject.AddComponent<Button>(); b.targetGraphic = rt.GetComponent<Image>();
            tx = Txt("L", rt, lbl, 14, TextAnchor.MiddleCenter, Vector2.zero, sz, Color.white); return b;
        }
        private Image Bar(Transform p, string n, Vector2 pos, Vector2 sz, Color c, out Text tx)
        {
            var bg = Box(n + "Bg", p, new Vector2(0, 1), pos, sz, new Color(0.14f, 0.16f, 0.21f), false);
            var f = Box(n + "F", bg, Vector2.zero, Vector2.zero, Vector2.zero, c, false); f.anchorMax = new Vector2(0.5f, 1f); f.offsetMin = Vector2.zero; f.offsetMax = Vector2.zero;
            tx = Txt(n + "T", bg, "", 12, TextAnchor.MiddleCenter, Vector2.zero, sz, Color.white); return f.GetComponent<Image>();
        }
        private static void SetFill(Image f, float r, Color c) { var rt = f.rectTransform; rt.anchorMax = new Vector2(Mathf.Clamp01(r), 1f); f.color = c; }
    }
}