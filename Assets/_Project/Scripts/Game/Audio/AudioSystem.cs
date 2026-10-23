using System;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Âm thanh (GDD 10): hiệu ứng ngắn (Resources/Sfx) và vòng nhạc nền gần BPM của level (Resources/Loops).
    /// File WAV do Tools/MakeAudio.ps1 soạn và xuất.
    /// Nhạc chỉ là đầu ra: vị trí phát luôn bám theo đồng hồ vật lý, lệch quá ngưỡng thì chỉnh lại.
    /// Âm lượng nhạc và hiệu ứng tách riêng (thay cho AudioMixer, xem DOC/IMPLEMENTATION.md).
    /// </summary>
    public sealed class AudioSystem
    {
        const float ResyncThreshold = 0.04f;
        const string SfxFolder = "Sfx/";
        const string LoopFolder = "Loops/";
        static readonly int[] LoopBpms = { 100, 120, 132, 148, 170 };

        readonly AudioSource _music;
        readonly AudioSource _sfx;
        readonly AudioClip _jump, _death, _win, _click, _checkpoint;
        AudioClip _loop;
        bool _isSong, _active;
        float _songOffset;

        public AudioSystem(GameObject host)
        {
            _music = host.AddComponent<AudioSource>();
            _music.loop = true;
            _music.playOnAwake = false;
            _sfx = host.AddComponent<AudioSource>();
            _sfx.playOnAwake = false;

            _jump = Load(SfxFolder + "jump");
            _death = Load(SfxFolder + "death");
            _win = Load(SfxFolder + "win");
            _click = Load(SfxFolder + "click");
            _checkpoint = Load(SfxFolder + "checkpoint");
            ApplyVolumes();
        }

        public void ApplyVolumes()
        {
            _music.volume = GameSettings.MusicVolume * 0.6f;
            _sfx.volume = GameSettings.SfxVolume;
        }

        public void Jump() => _sfx.PlayOneShot(_jump, 0.5f);
        public void Death() => _sfx.PlayOneShot(_death);
        public void Win() => _sfx.PlayOneShot(_win);
        public void Click() => _sfx.PlayOneShot(_click);
        public void Checkpoint() => _sfx.PlayOneShot(_checkpoint);

        // ------------------------------------------------------------ Nhạc

        /// <summary>Chuẩn bị nhạc cho level: dùng <paramref name="song"/> nếu có, không thì vòng nhạc nền gần BPM nhất.</summary>
        public void PrepareMusic(float bpm, AudioClip song = null, float songOffset = 0f)
        {
            _music.Stop();
            _active = false;
            _isSong = song != null;
            _songOffset = songOffset;
            _music.loop = !_isSong;
            _loop = _isSong ? song : FallbackLoop(bpm);
            _music.clip = _loop;
        }

        /// <summary>Vòng nhạc nền đi kèm game có BPM gần <paramref name="bpm"/> nhất (Resources/Loops).</summary>
        public static AudioClip FallbackLoop(float bpm)
        {
            int best = LoopBpms[0];
            foreach (int b in LoopBpms)
                if (Mathf.Abs(b - bpm) < Mathf.Abs(best - bpm)) best = b;
            return Load(LoopFolder + "loop_" + best);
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

        // ------------------------------------------------------------ Tải clip

        static AudioClip Load(string path)
        {
            var clip = Resources.Load<AudioClip>(path);
            if (clip == null)
                throw new InvalidOperationException(
                    $"Thiếu âm thanh 'Resources/{path}.wav'. Chạy Tools/MakeAudio.ps1 để xuất lại rồi để Unity import.");
            return clip;
        }
    }
}