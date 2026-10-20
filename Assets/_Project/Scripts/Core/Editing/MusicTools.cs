using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    public enum AudioFormat { Unknown, Ogg, Wav, Mp3 }

    /// <summary>
    /// Nhận định dạng nhạc theo magic bytes, bỏ qua đuôi file (FDD 8: đuôi có thể giả). Chỉ là bước lọc đầu: game vẫn phải
    /// giải mã thử thành công mới nhận file.
    /// </summary>
    public static class AudioSniffer
    {
        /// <summary>Đủ để đọc header ID3 và khung MPEG đầu tiên trong đa số file.</summary>
        public const int HeadBytes = 64 * 1024;
        public const int MaxMusicBytes = 20 * 1024 * 1024;
        public const float MaxMusicSeconds = 6f * 60f;

        public static string Extension(AudioFormat f)
        {
            switch (f)
            {
                case AudioFormat.Ogg: return "ogg";
                case AudioFormat.Wav: return "wav";
                case AudioFormat.Mp3: return "mp3";
                default: return null;
            }
        }

        public static AudioFormat Detect(byte[] data) => data == null ? AudioFormat.Unknown : Detect(data, data.Length);

        public static AudioFormat Detect(byte[] d, int length)
        {
            if (d == null || length < 4) return AudioFormat.Unknown;
            length = Math.Min(length, d.Length);
            if (d[0] == 'O' && d[1] == 'g' && d[2] == 'g' && d[3] == 'S') return AudioFormat.Ogg;
            if (length >= 12 && d[0] == 'R' && d[1] == 'I' && d[2] == 'F' && d[3] == 'F'
                && d[8] == 'W' && d[9] == 'A' && d[10] == 'V' && d[11] == 'E') return AudioFormat.Wav;
            if (length >= 10 && d[0] == 'I' && d[1] == 'D' && d[2] == '3')
            {
                // Thẻ ID3v2: kích thước syncsafe ở byte 6..9 (7 bit mỗi byte), cộng 10 byte header.
                if ((d[6] | d[7] | d[8] | d[9]) >= 0x80) return AudioFormat.Unknown;
                int size = (d[6] << 21) | (d[7] << 14) | (d[8] << 7) | d[9];
                int frame = 10 + size;
                if ((d[5] & 0x10) != 0) frame += 10; // footer
                // Thẻ dài hơn phần đã đọc: chấp nhận theo thẻ; giải mã thử sẽ quyết.
                if (frame + 4 > length) return frame < MaxMusicBytes ? AudioFormat.Mp3 : AudioFormat.Unknown;
                // Một số bộ mã hóa để vài byte 0 đệm sau thẻ.
                for (int i = frame; i + 4 <= length && i < frame + 4096; i++)
                {
                    if (IsMpegFrame(d, i)) return AudioFormat.Mp3;
                    if (d[i] != 0) break;
                }
                return AudioFormat.Unknown;
            }
            return IsMpegFrame(d, 0) ? AudioFormat.Mp3 : AudioFormat.Unknown;
        }

        /// <summary>Header khung MPEG audio hợp lệ tại vị trí i (sync 11 bit, version, layer, bitrate, tần số).</summary>
        static bool IsMpegFrame(byte[] d, int i)
        {
            if (i + 4 > d.Length) return false;
            if (d[i] != 0xFF || (d[i + 1] & 0xE0) != 0xE0) return false;
            int version = (d[i + 1] >> 3) & 3, layer = (d[i + 1] >> 1) & 3;
            int bitrate = (d[i + 2] >> 4) & 0xF, rate = (d[i + 2] >> 2) & 3;
            return version != 1 && layer != 0 && bitrate != 0xF && bitrate != 0 && rate != 3;
        }
    }

    /// <summary>
    /// "Gõ nhịp" (FDD 9.3): người chơi bấm theo nhạc, lấy trung vị khoảng cách, bỏ khoảng lệch hẳn, trung bình phần còn lại.
    /// </summary>
    public sealed class TapTempo
    {
        public const int MaxTaps = 16;
        /// <summary>Cách lần gõ trước quá lâu thì bắt đầu lại.</summary>
        public const double ResetGap = 2.0;
        public const int MinTaps = 4;

        readonly List<double> _taps = new List<double>();

        public int Count => _taps.Count;

        public void Clear() => _taps.Clear();

        public void Tap(double time)
        {
            if (_taps.Count > 0 && (time - _taps[_taps.Count - 1] > ResetGap || time <= _taps[_taps.Count - 1])) _taps.Clear();
            _taps.Add(time);
            if (_taps.Count > MaxTaps) _taps.RemoveAt(0);
        }

        /// <summary>BPM ước lượng, hoặc 0 nếu chưa đủ <see cref="MinTaps"/> lần gõ.</summary>
        public float Bpm
        {
            get
            {
                if (_taps.Count < MinTaps) return 0f;
                var gaps = new List<double>();
                for (int i = 1; i < _taps.Count; i++) gaps.Add(_taps[i] - _taps[i - 1]);
                var sorted = new List<double>(gaps);
                sorted.Sort();
                double median = sorted[sorted.Count / 2];
                double sum = 0;
                int n = 0;
                foreach (var g in gaps)
                {
                    if (Math.Abs(g - median) > median * 0.25) continue;
                    sum += g;
                    n++;
                }
                if (n == 0 || sum <= 0) return 0f;
                return (float)(60.0 / (sum / n));
            }
        }
    }

    /// <summary>
    /// Quan hệ x ↔ thời gian dọc level theo tốc độ đầu và portal tốc độ (FDD 9.3, 14.5): dùng cho phát nhạc theo camera,
    /// vạch nhịp và dạng sóng. Bỏ qua gương, dịch chuyển và đổi hướng (không biết trước khi chưa chơi).
    /// </summary>
    public sealed class LevelTimeline
    {
        readonly float[] _x;     // điểm đổi tốc độ, tăng dần, _x[0] = 0
        readonly float[] _t;     // thời điểm tới _x[i]
        readonly float[] _speed; // tốc độ (block/s) từ _x[i]

        public LevelTimeline(LevelData level, PhysicsConfig config)
        {
            var changes = new List<(float x, int i, int speed)>();
            for (int i = 0; i < level.Objects.Count; i++)
            {
                var o = level.Objects[i];
                int s = SpeedIndex(o.Type);
                if (s >= 0 && o.X > 0f) changes.Add((o.X, i, s));
            }
            changes.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.i.CompareTo(b.i));
            var xs = new List<float> { 0f };
            var ts = new List<float> { 0f };
            var sp = new List<float> { Math.Max(0.1f, config.Speed(Math.Max(0, Math.Min(4, level.StartSpeed)))) };
            foreach (var (x, _, s) in changes)
            {
                int last = xs.Count - 1;
                float t = ts[last] + (x - xs[last]) / sp[last];
                if (x == xs[last]) { sp[last] = Math.Max(0.1f, config.Speed(s)); continue; }
                xs.Add(x);
                ts.Add(t);
                sp.Add(Math.Max(0.1f, config.Speed(s)));
            }
            _x = xs.ToArray();
            _t = ts.ToArray();
            _speed = sp.ToArray();
        }

        static int SpeedIndex(ObjectType t)
        {
            switch (t)
            {
                case ObjectType.SpeedHalf: return 0;
                case ObjectType.Speed1x: return 1;
                case ObjectType.Speed2x: return 2;
                case ObjectType.Speed3x: return 3;
                case ObjectType.Speed4x: return 4;
                default: return -1;
            }
        }

        /// <summary>Thời điểm (giây, từ đầu level) icon tới x.</summary>
        public float TimeAt(float x)
        {
            if (x <= 0f) return x / _speed[0];
            int i = Array.BinarySearch(_x, x);
            if (i < 0) i = ~i - 1;
            return _t[i] + (x - _x[i]) / _speed[i];
        }

        /// <summary>x của icon tại thời điểm t.</summary>
        public float XAt(float t)
        {
            if (t <= 0f) return t * _speed[0];
            int i = Array.BinarySearch(_t, t);
            if (i < 0) i = ~i - 1;
            return _x[i] + (t - _t[i]) * _speed[i];
        }

        /// <summary>Tốc độ (block/s) tại x.</summary>
        public float SpeedAt(float x)
        {
            if (x <= 0f) return _speed[0];
            int i = Array.BinarySearch(_x, x);
            if (i < 0) i = ~i - 1;
            return _speed[i];
        }

        /// <summary>
        /// x của các nhịp theo BPM (giây nhạc = giây level + <paramref name="songOffset"/>) trong [0, <paramref name="maxX"/>],
        /// tối đa <paramref name="max"/> vạch.
        /// </summary>
        public float[] BeatXs(float bpm, float songOffset, float maxX, int max = 20000)
        {
            if (!(bpm > 0f) || float.IsInfinity(bpm)) return Array.Empty<float>();
            float period = 60f / bpm;
            var list = new List<float>();
            int k = Math.Max(0, (int)Math.Ceiling(songOffset / period));
            for (; list.Count < max; k++)
            {
                float t = k * period - songOffset;
                if (t < 0f) continue;
                float x = XAt(t);
                if (x > maxX) break;
                list.Add(x);
            }
            return list.ToArray();
        }
    }
}
