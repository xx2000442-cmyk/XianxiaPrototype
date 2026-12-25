using UnityEngine;

namespace Xianxia.Runtime
{
    /// <summary>
    /// Lightweight procedural SFX synthesizer for alchemy &amp; sword-flight feedback (zero asset deps).
    /// Safe no-op outside Play Mode.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class XianxiaProceduralSfx
    {
        private const int SampleRate = 22050;
        private static AudioSource _source;
        private static AudioClip _herbClip, _ventClip, _bellClip, _boomClip, _unsheatheClip, _landClip, _slashClip, _boostClip, _rainLoopClip, _thunderClip;
        private static AudioClip[] _fireClips;

        public static void PlayHerbPickup()
        {
            if (!Application.isPlaying) return;
            if (_herbClip == null) _herbClip = MakeToneSweep("Sfx_Herb", 0.22f, 660f, 990f, 0.35f, 0f, true);
            Play(_herbClip, 0.52f);
        }

        public static void PlayFireTick(int level)
        {
            if (!Application.isPlaying) return;
            int idx = Mathf.Clamp(level, 0, 3);
            if (_fireClips == null) _fireClips = new AudioClip[4];
            if (_fireClips[idx] == null)
                _fireClips[idx] = MakeToneSweep($"Sfx_Fire_{idx}", 0.11f, 180f + idx * 55f, 110f + idx * 25f, 0.45f, 0.18f, false);
            Play(_fireClips[idx], 0.48f);
        }

        public static void PlayVentHiss()
        {
            if (!Application.isPlaying) return;
            if (_ventClip == null) _ventClip = MakeNoiseBurst("Sfx_Vent", 0.42f, 0.55f, true);
            Play(_ventClip, 0.50f);
        }

        public static void PlayPillSuccess()
        {
            if (!Application.isPlaying) return;
            if (_bellClip == null) _bellClip = MakeBellChord("Sfx_Bell", 0.85f);
            Play(_bellClip, 0.58f);
        }

        public static void PlayExplosion()
        {
            if (!Application.isPlaying) return;
            if (_boomClip == null) _boomClip = MakeToneSweep("Sfx_Boom", 0.65f, 95f, 38f, 0.72f, 0.55f, false);
            Play(_boomClip, 0.78f);
        }

        public static void PlaySwordUnsheathe()
        {
            if (!Application.isPlaying) return;
            if (_unsheatheClip == null) _unsheatheClip = MakeToneSweep("Sfx_Unsheathe", 0.28f, 1180f, 1680f, 0.34f, 0.12f, false);
            Play(_unsheatheClip, 0.45f);
        }

        public static void PlaySwordLand()
        {
            if (!Application.isPlaying) return;
            if (_landClip == null) _landClip = MakeToneSweep("Sfx_Land", 0.16f, 150f, 70f, 0.42f, 0.08f, false);
            Play(_landClip, 0.48f);
        }

        public static void PlaySwordQiSlash()
        {
            if (!Application.isPlaying) return;
            if (_slashClip == null) _slashClip = MakeToneSweep("Sfx_SwordQiSlash", 0.42f, 1420f, 520f, 0.58f, 0.46f, false);
            Play(_slashClip, 0.62f);
        }

        public static void PlayBoostIgnition()
        {
            if (!Application.isPlaying) return;
            if (_boostClip == null) _boostClip = MakeToneSweep("Sfx_BoostIgnite", 0.36f, 320f, 980f, 0.52f, 0.55f, false);
            Play(_boostClip, 0.56f);
        }

        public static AudioClip GetRainLoopClip()
        {
            if (_rainLoopClip != null) return _rainLoopClip;
            int n = Mathf.RoundToInt(SampleRate * 3.5f);
            var data = new float[n];
            var rng = new System.Random(202607);
            float lp = 0f, hpPrev = 0f;
            for (int i = 0; i < n; i++)
            {
                float w = (float)rng.NextDouble() * 2f - 1f;
                lp = lp * 0.86f + w * 0.14f;
                float hp = w - hpPrev * 0.78f; hpPrev = w;
                float drop = (rng.NextDouble() < 0.0022) ? ((float)rng.NextDouble() * 0.45f) : 0f;
                data[i] = Mathf.Clamp((lp * 0.42f + hp * 0.18f + drop) * 0.55f, -1f, 1f);
            }
            _rainLoopClip = AudioClip.Create("Sfx_RainLoop", n, 1, SampleRate, false);
            _rainLoopClip.SetData(data, 0);
            return _rainLoopClip;
        }

        public static void PlayThunder()
        {
            if (!Application.isPlaying) return;
            if (_thunderClip == null)
            {
                int n = Mathf.RoundToInt(SampleRate * 2.6f);
                var data = new float[n];
                var rng = new System.Random(9099);
                float lp1 = 0f, lp2 = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)n;
                    float w = (float)rng.NextDouble() * 2f - 1f;
                    lp1 = lp1 * 0.94f + w * 0.06f;
                    lp2 = lp2 * 0.96f + lp1 * 0.04f;
                    float rumble = 0.7f + 0.3f * Mathf.Sin(t * 28f) * Mathf.Exp(-t * 1.4f);
                    float env = Mathf.Min(1f, t * 24f) * Mathf.Exp(-t * 1.95f);
                    data[i] = Mathf.Clamp(lp2 * rumble * env * 6.5f, -1f, 1f);
                }
                _thunderClip = AudioClip.Create("Sfx_Thunder", n, 1, SampleRate, false);
                _thunderClip.SetData(data, 0);
            }
            Play(_thunderClip, 0.85f);
        }

        private static void Play(AudioClip clip, float volume)
        {
            if (clip == null) return;
            if (_source == null)
            {
                var go = new GameObject("_XianxiaProceduralSfx");
                go.hideFlags = HideFlags.HideAndDontSave;
                Object.DontDestroyOnLoad(go);
                _source = go.AddComponent<AudioSource>();
                _source.playOnAwake = false;
                _source.spatialBlend = 0f;
            }
            _source.PlayOneShot(clip, volume);
        }

        private static AudioClip MakeToneSweep(string name, float dur, float f0, float f1, float amp, float noiseMix, bool twoStep)
        {
            int n = Mathf.Max(64, Mathf.RoundToInt(SampleRate * dur));
            var data = new float[n];
            float phase = 0f;
            var rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float freq = twoStep ? (t < 0.45f ? f0 : f1) : Mathf.Lerp(f0, f1, t);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float env = Mathf.Sin(Mathf.Min(1f, t * 14f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * 4.2f);
                float sig = Mathf.Sin(phase) * (1f - noiseMix) + ((float)rng.NextDouble() * 2f - 1f) * noiseMix;
                data[i] = Mathf.Clamp(sig * env * amp, -1f, 1f);
            }
            var clip = AudioClip.Create(name, n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakeNoiseBurst(string name, float dur, float amp, bool highPass)
        {
            int n = Mathf.Max(64, Mathf.RoundToInt(SampleRate * dur));
            var data = new float[n];
            var rng = new System.Random(7331);
            float prev = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)n;
                float white = (float)rng.NextDouble() * 2f - 1f;
                float s = highPass ? (white - prev * 0.68f) : white;
                prev = white;
                float env = Mathf.Sin(Mathf.Min(1f, t * 18f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * 5.0f);
                data[i] = Mathf.Clamp(s * env * amp, -1f, 1f);
            }
            var clip = AudioClip.Create(name, n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip MakeBellChord(string name, float dur)
        {
            int n = Mathf.Max(64, Mathf.RoundToInt(SampleRate * dur));
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float u = i / (float)n;
                float env = Mathf.Exp(-u * 3.8f) * Mathf.Min(1f, t * 80f);
                float v = Mathf.Sin(2f * Mathf.PI * 523.25f * t) * 0.50f
                        + Mathf.Sin(2f * Mathf.PI * 783.99f * t) * 0.30f
                        + Mathf.Sin(2f * Mathf.PI * 1046.5f * t) * 0.22f;
                data[i] = Mathf.Clamp(v * env * 0.52f, -1f, 1f);
            }
            var clip = AudioClip.Create(name, n, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}