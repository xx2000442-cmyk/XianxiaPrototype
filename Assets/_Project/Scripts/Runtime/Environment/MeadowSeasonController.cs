using UnityEngine;
using UnityEngine.InputSystem;

namespace Xianxia.Runtime
{
    public enum MeadowSeason
    {
        Spring = 0, // 春·青绿
        Autumn = 1, // 秋·金原
        Winter = 2  // 冬·素雪
    }

    /// <summary>
    /// Drives shared painterly meadow palette &amp; drifting cumulus cloud-shadow globals
    /// across terrain and GPU velvet grass. Press [O] in Play Mode to transition Spring/Autumn/Winter.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(45)]
    public sealed class MeadowSeasonController : MonoBehaviour
    {
        private static readonly int IdRoot = Shader.PropertyToID("_MeadowRootColor");
        private static readonly int IdMid = Shader.PropertyToID("_MeadowMidColor");
        private static readonly int IdPatch = Shader.PropertyToID("_MeadowPatchColor");
        private static readonly int IdTip = Shader.PropertyToID("_MeadowTipColor");
        private static readonly int IdCloudCol = Shader.PropertyToID("_MeadowCloudShadowColor");
        private static readonly int IdWaveCol = Shader.PropertyToID("_MeadowWaveTintColor");
        private static readonly int IdCloudParams = Shader.PropertyToID("_MeadowCloudParams");
        private static readonly int IdSnow = Shader.PropertyToID("_MeadowSeasonSnow");
        private static readonly int IdReady = Shader.PropertyToID("_MeadowGlobalsReady");

        private struct Palette
        {
            public Color root, mid, patch, tip, cloud, wave;
            public float snow;
        }

        public MeadowSeason currentSeason = MeadowSeason.Spring;
        public float transitionSpeed = 1.15f;
        public Vector2 cloudDriftVelocity = new Vector2(1.4f, 0.65f);
        public float cloudScale = 0.022f;
        [Range(0f, 1f)] public float cloudShadowStrength = 0.78f;

        private Palette _cur;
        private bool _init;
        private string _toastText;
        private float _toastTimer;

        private static Palette GetPalette(MeadowSeason s) => s switch
        {
            MeadowSeason.Autumn => new Palette
            {
                root = Hex("#6E4E1E"), mid = Hex("#A87C2A"), patch = Hex("#966424"),
                tip = Hex("#E5BC4E"), cloud = Hex("#4C3618"), wave = Hex("#FFE488"), snow = 0f
            },
            MeadowSeason.Winter => new Palette
            {
                root = Hex("#8EA2B8"), mid = Hex("#C6D4E2"), patch = Hex("#B4C6DA"),
                tip = Hex("#EEF4FA"), cloud = Hex("#627894"), wave = Hex("#FFFFFF"), snow = 1f
            },
            _ => new Palette
            {
                root = Hex("#1A4F2F"), mid = Hex("#3A8C33"), patch = Hex("#78C83E"),
                tip = Hex("#B4EC52"), cloud = Hex("#123E38"), wave = Hex("#E8FF7A"), snow = 0f
            }
        };

        private static Color Hex(string h) => ColorUtility.TryParseHtmlString(h, out var c) ? c : Color.green;

        public void SetSeasonImmediate(MeadowSeason s)
        {
            currentSeason = s;
            _cur = GetPalette(s);
            _init = true;
            PushGlobals();
        }

        private void OnEnable() => SetSeasonImmediate(currentSeason);

        private void Update()
        {
            if (!_init) SetSeasonImmediate(currentSeason);
            if (Application.isPlaying)
            {
                _toastTimer = Mathf.Max(0f, _toastTimer - Time.deltaTime);
                if (Keyboard.current != null && Keyboard.current.oKey.wasPressedThisFrame)
                {
                    currentSeason = (MeadowSeason)(((int)currentSeason + 1) % 3);
                    _toastText = currentSeason switch
                    {
                        MeadowSeason.Autumn => "四季流转：秋·金原",
                        MeadowSeason.Winter => "四季流转：冬·素雪",
                        _ => "四季流转：春·青绿"
                    };
                    _toastTimer = 2.6f;
                }
            }
            Palette tgt = GetPalette(currentSeason);
            float k = Application.isPlaying ? (1f - Mathf.Exp(-transitionSpeed * 2.2f * Time.deltaTime)) : 1f;
            _cur.root = Color.Lerp(_cur.root, tgt.root, k);
            _cur.mid = Color.Lerp(_cur.mid, tgt.mid, k);
            _cur.patch = Color.Lerp(_cur.patch, tgt.patch, k);
            _cur.tip = Color.Lerp(_cur.tip, tgt.tip, k);
            _cur.cloud = Color.Lerp(_cur.cloud, tgt.cloud, k);
            _cur.wave = Color.Lerp(_cur.wave, tgt.wave, k);
            _cur.snow = Mathf.Lerp(_cur.snow, tgt.snow, k);
            PushGlobals();
        }

        private void PushGlobals()
        {
            Shader.SetGlobalColor(IdRoot, _cur.root.linear);
            Shader.SetGlobalColor(IdMid, _cur.mid.linear);
            Shader.SetGlobalColor(IdPatch, _cur.patch.linear);
            Shader.SetGlobalColor(IdTip, _cur.tip.linear);
            Shader.SetGlobalColor(IdCloudCol, _cur.cloud.linear);
            Shader.SetGlobalColor(IdWaveCol, _cur.wave.linear);
            Shader.SetGlobalVector(IdCloudParams, new Vector4(cloudDriftVelocity.x, cloudDriftVelocity.y, cloudScale, cloudShadowStrength));
            Shader.SetGlobalFloat(IdSnow, _cur.snow);
            Shader.SetGlobalFloat(IdReady, 1f);
        }

        private void OnGUI()
        {
            if (_toastTimer <= 0f || string.IsNullOrEmpty(_toastText)) return;
            GUI.Box(new Rect((Screen.width - 280f) * 0.5f, Screen.height - 166f, 280f, 34f), _toastText);
        }
    }
}
