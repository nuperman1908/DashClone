using System;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Âm thanh tự sinh (GDD 10): hiệu ứng ngắn và một vòng nhạc theo BPM của level.
    /// Nhạc chỉ là đầu ra: vị trí phát luôn bám theo đồng hồ vật lý, lệch quá ngưỡng thì chỉnh lại.
    /// Âm lượng nhạc và hiệu ứng tách riêng (thay cho AudioMixer, xem DOC/IMPLEMENTATION.md).
    /// </summary>
    public sealed class AudioSystem
    {
        const int Rate = 44100;
        const float ResyncThreshold = 0.04f;

        readonly AudioSource _music;
        readonly AudioSource _sfx;
        readonly AudioClip _jump, _death, _orb, _pad, _portal, _win, _click, _checkpoint;
        AudioClip _loop;
        float _loopBpm = -1f;
        int _loopSeed;
        bool _isSong, _active;
        float _songOffset;

        public AudioSystem(GameObject host)
        {
            _music = host.AddComponent<AudioSource>();
            _music.loop = true;
            _music.playOnAwake = false;
            _sfx = host.AddComponent<AudioSource>();
            _sfx.playOnAwake = false;

            _jump = Make("jump", 0.06f, (t, d) => Square(t, Mathf.Lerp(520, 780, t / d)) * Env(t, d, 0.002f) * 0.25f);
            _death = Make("death", 0.45f, (t, d) => Noise(t) * Env(t, d, 0.001f) * Mathf.Lerp(0.6f, 0f, t / d) + Sine(t, 90f * (1f - t / d)) * 0.4f * Env(t, d, 0.001f));
            _orb = Make("orb", 0.18f, (t, d) => (Sine(t, 880) + 0.5f * Sine(t, 1320)) * Env(t, d, 0.002f) * 0.3f);
            _pad = Make("pad", 0.16f, (t, d) => Square(t, Mathf.Lerp(300, 900, t / d)) * Env(t, d, 0.002f) * 0.2f);
            _portal = Make("portal", 0.3f, (t, d) => (Sine(t, Mathf.Lerp(200, 1200, t / d)) * 0.4f + Noise(t) * 0.1f) * Env(t, d, 0.01f));
            _win = Make("win", 1.2f, (t, d) =>
            {
                float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
                int i = Mathf.Min(3, (int)(t / 0.12f));
                return Square(t, notes[i]) * 0.18f * Env(t, d, 0.005f);
            });
            _click = Make("click", 0.03f, (t, d) => Sine(t, 1500) * Env(t, d, 0.001f) * 0.3f);
            _checkpoint = Make("checkpoint", 0.2f, (t, d) => Sine(t, t < 0.08f ? 660 : 990) * Env(t, d, 0.002f) * 0.3f);
            ApplyVolumes();
        }

        public void ApplyVolumes()
        {
            _music.volume = GameSettings.MusicVolume * 0.6f;
            _sfx.volume = GameSettings.SfxVolume;
        }

        public void Jump() => _sfx.PlayOneShot(_jump, 0.5f);
        public void Death() => _sfx.PlayOneShot(_death);
        public void Orb() => _sfx.PlayOneShot(_orb);
        public void Pad() => _sfx.PlayOneShot(_pad);
        public void Portal() => _sfx.PlayOneShot(_portal, 0.7f);
        public void Win() => _sfx.PlayOneShot(_win);
        public void Click() => _sfx.PlayOneShot(_click);
        public void Checkpoint() => _sfx.PlayOneShot(_checkpoint);

        // ------------------------------------------------------------ Nhạc

        /// <summary>Chuẩn bị nhạc cho level: dùng <paramref name="song"/> nếu có, không thì sinh vòng nhạc theo BPM và tên.</summary>
        public void PrepareMusic(float bpm, string seedName, AudioClip song = null, float songOffset = 0f)
        {
            _music.Stop();
            _active = false;
            _isSong = song != null;
            _songOffset = songOffset;
            _music.loop = !_isSong;
            if (_isSong)
            {
                _loop = song;
                _loopBpm = -1f;
                _music.clip = _loop;
                return;
            }
            int seed = seedName?.GetHashCode() ?? 0;
            if (_loop != null && _loopBpm > 0f && Mathf.Approximately(bpm, _loopBpm) && seed == _loopSeed)
            {
                _music.clip = _loop;
                return;
            }
            _loopBpm = bpm;
            _loopSeed = seed;
            _loop = MusicSynth.Build(Mathf.Clamp(bpm, 60f, 220f), seed, Rate);
            _music.clip = _loop;
        }

        /// <summary>Bắt đầu phát tại thời điểm vật lý <paramref name="simTime"/> (giây).</summary>
        public void PlayMusicAt(float simTime)
        {
            if (_loop == null) return;
            _active = true;
            if (_isSong) { SyncSong(simTime, true); return; }
            _music.time = Wrap(simTime + GameSettings.AudioOffsetMs / 1000f);
            if (!_music.isPlaying) _music.Play();
        }

        /// <summary>Giữ nhạc bám đồng hồ vật lý (GDD 13 – đồng bộ nhạc).</summary>
        public void SyncMusic(float simTime)
        {
            if (_loop == null || !_active) return;
            if (_isSong) { SyncSong(simTime, false); return; }
            if (!_music.isPlaying) return;
            float expected = Wrap(simTime + GameSettings.AudioOffsetMs / 1000f);
            float diff = Mathf.Abs(_music.time - expected);
            if (diff > ResyncThreshold && diff < _loop.length - ResyncThreshold)
                _music.time = expected;
        }

        public void StopMusic() { _active = false; _music.Stop(); }
        public void PauseMusic() { _active = false; _music.Pause(); }

        // Bài thật không lặp: chưa tới đầu bài thì im, hết bài thì dừng.
        void SyncSong(float simTime, bool force)
        {
            float pos = simTime + _songOffset + GameSettings.AudioOffsetMs / 1000f;
            if (pos < 0f || pos >= _loop.length - 0.02f)
            {
                if (_music.isPlaying) _music.Stop();
                return;
            }
            if (!_music.isPlaying)
            {
                _music.time = pos;
                _music.Play();
            }
            else if (force || Mathf.Abs(_music.time - pos) > ResyncThreshold)
                _music.time = pos;
        }

        float Wrap(float t) => _loop == null ? 0f : Mathf.Repeat(Mathf.Max(0f, t), _loop.length - 0.001f);

        // ------------------------------------------------------------ Tổng hợp

        static AudioClip Make(string name, float duration, Func<float, float, float> fn)
        {
            int n = Mathf.CeilToInt(duration * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++)
                data[i] = Mathf.Clamp(fn(i / (float)Rate, duration), -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        internal static float Sine(float t, float f) => Mathf.Sin(2f * Mathf.PI * f * t);
        internal static float Square(float t, float f) => Mathf.Repeat(t * f, 1f) < 0.5f ? 1f : -1f;

        static uint _noise = 22222;
        internal static float Noise(float t)
        {
            _noise ^= _noise << 13; _noise ^= _noise >> 17; _noise ^= _noise << 5;
            return (_noise / (float)uint.MaxValue) * 2f - 1f;
        }

        /// <summary>Đường bao: lên nhanh trong <paramref name="attack"/>, tắt dần tuyến tính tới hết.</summary>
        internal static float Env(float t, float d, float attack)
            => t < attack ? t / attack : Mathf.Clamp01(1f - (t - attack) / Mathf.Max(0.0001f, d - attack));
    }

    /// <summary>Sinh một vòng nhạc điện tử 8 ô nhịp: trống, bass, arpeggio, tất định theo seed.</summary>
    static class MusicSynth
    {
        public static AudioClip Build(float bpm, int seed, int rate)
        {
            float beat = 60f / bpm;
            int bars = 8;
            float length = bars * 4 * beat;
            int n = Mathf.CeilToInt(length * rate);
            var data = new float[n];
            var rng = new System.Random(seed);

            // Vòng hợp âm thứ: i – VI – III – VII (tính theo nửa cung từ A).
            int[] roots = { 0, -4, 3, -2 };
            int[] arpPattern = { 0, 7, 12, 15, 12, 7, 3, 7 };
            if (rng.Next(2) == 0) arpPattern = new[] { 0, 3, 7, 12, 7, 15, 12, 3 };
            float baseFreq = 110f;

            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float beatPos = t / beat;
                int beatIndex = (int)beatPos;
                float inBeat = (beatPos - beatIndex) * beat;
                int bar = beatIndex / 4;
                int root = roots[(bar / 2) % roots.Length];
                float s = 0f;

                // Kick mỗi phách
                s += Mathf.Sin(2f * Mathf.PI * (50f + 120f * Mathf.Exp(-inBeat * 30f)) * inBeat) * Mathf.Exp(-inBeat * 9f) * 0.55f;
                // Snare phách 2 và 4
                if (beatIndex % 2 == 1)
                    s += AudioSystem.Noise(t) * Mathf.Exp(-inBeat * 22f) * 0.25f;
                // Hi-hat nửa phách
                float half = beat * 0.5f;
                float inHalf = Mathf.Repeat(t, half);
                if (Mathf.Repeat(t, beat) >= half)
                    s += AudioSystem.Noise(t) * Mathf.Exp(-inHalf * 60f) * 0.1f;

                // Bass: nốt 1/8, sawtooth lọc nhẹ
                float eighth = beat * 0.5f;
                float inEighth = Mathf.Repeat(t, eighth);
                float bassF = baseFreq * Mathf.Pow(2f, root / 12f) * 0.5f;
                float saw = Mathf.Repeat(t * bassF, 1f) * 2f - 1f;
                s += saw * 0.18f * Mathf.Exp(-inEighth * 6f);

                // Arpeggio 1/16
                float six = beat * 0.25f;
                int step = (int)(t / six) % arpPattern.Length;
                float inSix = Mathf.Repeat(t, six);
                float arpF = baseFreq * 4f * Mathf.Pow(2f, (root + arpPattern[step]) / 12f);
                s += AudioSystem.Square(t, arpF) * 0.06f * Mathf.Exp(-inSix * 14f);

                data[i] = Mathf.Clamp(s * 0.8f, -1f, 1f);
            }

            var clip = AudioClip.Create($"music_{bpm:0}", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
