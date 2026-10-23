using System;
using System.Collections.Generic;

namespace DashClone.Core
{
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
