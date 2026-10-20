using System;
using System.IO;
using DashClone.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace DashClone.Game
{
    /// <summary>
    /// Nạp file nhạc người chơi thành AudioClip (FDD 9.3): nhận định dạng theo magic bytes, <c>UnityWebRequestMultimedia</c>
    /// với <c>file://</c>, giải nén hết vào bộ nhớ (không stream) để tua chính xác. Chỉ giữ một clip; nạp clip mới hoặc
    /// <see cref="Unload"/> thì Destroy clip cũ. Bất đồng bộ: gọi <see cref="Update"/> mỗi frame.
    /// </summary>
    public sealed class UserMusicLoader : IDisposable
    {
        UnityWebRequest _req;
        Action<AudioClip, string> _done;
        string _pendingPath;
        string _clipKey;

        public AudioClip Clip { get; private set; }
        public string ClipPath { get; private set; }
        public bool Busy => _req != null;
        /// <summary>Số clip đã tạo mà chưa Destroy (test rò rỉ, FDD 10.1).</summary>
        public static int LiveClips { get; private set; }

        public static AudioType TypeOf(AudioFormat f)
        {
            switch (f)
            {
                case AudioFormat.Ogg: return AudioType.OGGVORBIS;
                case AudioFormat.Wav: return AudioType.WAV;
                case AudioFormat.Mp3: return AudioType.MPEG;
                default: return AudioType.UNKNOWN;
            }
        }

        /// <summary>Đọc phần đầu file để nhận định dạng; Unknown nếu không đọc được.</summary>
        public static AudioFormat Sniff(string path)
        {
            try
            {
                using (var fs = File.OpenRead(path))
                {
                    var head = new byte[Math.Min(AudioSniffer.HeadBytes, (int)Math.Min(int.MaxValue, fs.Length))];
                    int n = fs.Read(head, 0, head.Length);
                    return AudioSniffer.Detect(head, n);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return AudioFormat.Unknown; }
        }

        static string Key(string path)
        {
            var fi = new FileInfo(path);
            return path + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks;
        }

        /// <summary>
        /// Nạp nhạc. <paramref name="done"/> nhận clip (null nếu lỗi) và thông báo lỗi cụ thể. File đã nạp trước đó và chưa đổi
        /// thì trả ngay clip đang giữ.
        /// </summary>
        public void Load(string path, Action<AudioClip, string> done)
        {
            Cancel();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) { done?.Invoke(null, "Không tìm thấy file nhạc"); return; }
            long size = new FileInfo(path).Length;
            if (size > AudioSniffer.MaxMusicBytes) { done?.Invoke(null, $"File nhạc lớn hơn {AudioSniffer.MaxMusicBytes / (1024 * 1024)} MB"); return; }
            string key = Key(path);
            if (Clip != null && key == _clipKey) { done?.Invoke(Clip, null); return; }
            var fmt = Sniff(path);
            if (fmt == AudioFormat.Unknown) { done?.Invoke(null, "Không phải file ogg / mp3 / wav (kiểm tra theo nội dung, không theo đuôi)"); return; }

            _done = done;
            _pendingPath = path;
            _req = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, TypeOf(fmt));
            if (_req.downloadHandler is DownloadHandlerAudioClip dh)
            {
                dh.streamAudio = false;
                dh.compressed = false; // giải nén hết vào RAM: tua theo SongOffset chính xác
            }
            _req.SendWebRequest();
        }

        public void Update()
        {
            if (_req == null || !_req.isDone) return;
            var req = _req;
            var done = _done;
            string path = _pendingPath;
            _req = null;
            _done = null;
            AudioClip clip = null;
            string error = null;
            try
            {
                if (req.result != UnityWebRequest.Result.Success) error = "Không đọc được file nhạc: " + req.error;
                else
                {
                    clip = DownloadHandlerAudioClip.GetContent(req);
                    if (clip == null || clip.length <= 0f || clip.loadState == AudioDataLoadState.Failed) error = "Không giải mã được file này";
                    else if (clip.length > AudioSniffer.MaxMusicSeconds) error = $"Dài quá {AudioSniffer.MaxMusicSeconds / 60f:0} phút";
                }
            }
            catch (Exception e) { error = "Không giải mã được file này (" + e.Message + ")"; }
            req.Dispose();
            if (clip != null) LiveClips++;
            if (error != null)
            {
                if (clip != null) DestroyClip(clip);
                done?.Invoke(null, error);
                return;
            }
            if (Clip != null && Clip != clip) DestroyClip(Clip);
            Clip = clip;
            Clip.name = Path.GetFileName(path);
            ClipPath = path;
            _clipKey = Key(path);
            done?.Invoke(clip, null);
        }

        public void Cancel()
        {
            if (_req == null) return;
            _req.Abort();
            _req.Dispose();
            _req = null;
            _done = null;
        }

        /// <summary>Giải phóng clip (thoát level hoặc editor). Chỉ giữ một clip tại một thời điểm.</summary>
        public void Unload()
        {
            Cancel();
            if (Clip != null) DestroyClip(Clip);
            Clip = null;
            ClipPath = null;
            _clipKey = null;
        }

        static void DestroyClip(AudioClip c)
        {
            LiveClips--;
            if (Application.isPlaying) UnityEngine.Object.Destroy(c);
            else UnityEngine.Object.DestroyImmediate(c);
        }

        public void Dispose() => Unload();

        /// <summary>
        /// Dạng sóng thu nhỏ (FDD 9.3): biên độ đỉnh mỗi <paramref name="stepSeconds"/> giây, 0..1. Tính một lần khi nạp nhạc.
        /// </summary>
        public static float[] Peaks(AudioClip clip, float stepSeconds = 0.01f)
        {
            if (clip == null || clip.samples == 0) return Array.Empty<float>();
            int ch = Mathf.Max(1, clip.channels);
            int per = Mathf.Max(1, Mathf.RoundToInt(clip.frequency * stepSeconds));
            int count = Mathf.CeilToInt(clip.samples / (float)per);
            var peaks = new float[count];
            var buf = new float[per * ch * 64];
            int frame = 0;
            float max = 1e-4f;
            while (frame < clip.samples)
            {
                int frames = Mathf.Min(per * 64, clip.samples - frame);
                if (frames * ch != buf.Length) buf = new float[frames * ch];
                if (!clip.GetData(buf, frame)) break;
                for (int f = 0; f < frames; f++)
                {
                    int bin = (frame + f) / per;
                    float a = 0f;
                    for (int c = 0; c < ch; c++) a = Mathf.Max(a, Mathf.Abs(buf[f * ch + c]));
                    if (a > peaks[bin]) peaks[bin] = a;
                }
                frame += frames;
            }
            foreach (var p in peaks) max = Mathf.Max(max, p);
            for (int i = 0; i < peaks.Length; i++) peaks[i] /= max;
            return peaks;
        }
    }
}
