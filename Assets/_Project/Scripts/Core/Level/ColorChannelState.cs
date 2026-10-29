using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>
    /// Màu hiện tại của từng kênh màu trong lúc chơi (FDD E14): mỗi kênh có một tween (trigger Color) và một nhịp sáng
    /// (trigger Pulse), giá trị = tween trộn với màu nhịp sáng. Chỉ là trạng thái hiển thị, không ảnh hưởng mô phỏng.
    /// Slot của mọi kênh được tạo sẵn ở <see cref="Reset"/> nên lúc chơi không cấp phát.
    /// </summary>
    public sealed class ColorChannelState
    {
        struct Slot
        {
            public int Channel;
            public Rgb From, To;
            public float Time, Duration;
            public Rgb PulseColor;
            public float PulseTime, FadeIn, Hold, FadeOut;
            public bool PulseActive;

            public Rgb Tween => Duration <= 0f ? To : Rgb.Lerp(From, To, Time / Duration);

            public float PulseWeight
            {
                get
                {
                    if (!PulseActive) return 0f;
                    if (PulseTime < FadeIn) return FadeIn <= 0f ? 1f : PulseTime / FadeIn;
                    if (PulseTime < FadeIn + Hold) return 1f;
                    float t = PulseTime - FadeIn - Hold;
                    return FadeOut <= 0f ? 0f : Math.Max(0f, Math.Min(1f, 1f - t / FadeOut));
                }
            }
        }

        Slot[] _slots = new Slot[0];
        readonly Dictionary<int, int> _index = new Dictionary<int, int>();
        readonly List<int> _scratch = new List<int>();

        public int Count => _slots.Length;

        /// <summary>Số kênh của slot (theo thứ tự tăng dần).</summary>
        public int ChannelAt(int slot) => _slots[slot].Channel;

        /// <summary>Slot của kênh, hoặc -1 nếu level không dùng kênh đó. Với cùng một level, chỉ số slot không đổi giữa các lần Reset.</summary>
        public int SlotOf(int channel) => _index.TryGetValue(channel, out int s) ? s : -1;

        /// <summary>
        /// Dựng slot cho mọi kênh đặc biệt và mọi kênh mà object trong level nhắc tới, rồi đặt về màu gốc.
        /// </summary>
        public void Reset(LevelData level)
        {
            _scratch.Clear();
            foreach (int id in ColorChannel.SpecialIds) _scratch.Add(id);
            foreach (var kv in level.ChannelColors) _scratch.Add(kv.Key);
            var objects = level.Objects;
            for (int i = 0; i < objects.Count; i++)
                if (ColorChannel.TryRead(objects[i], out int c))
                    _scratch.Add(c);
            _scratch.Sort();

            _index.Clear();
            int n = 0;
            for (int i = 0; i < _scratch.Count; i++)
                if (i == 0 || _scratch[i] != _scratch[i - 1]) _scratch[n++] = _scratch[i];
            if (_slots.Length != n) _slots = new Slot[n];
            for (int i = 0; i < n; i++)
            {
                int ch = _scratch[i];
                var baseColor = Rgb.Parse(level.BaseColorOf(ch), Rgb.White);
                _slots[i] = new Slot { Channel = ch, From = baseColor, To = baseColor };
                _index[ch] = i;
            }
        }

        /// <summary>Trigger Color: chuyển dần từ màu hiện tại sang <paramref name="target"/> trong <paramref name="duration"/> giây (0 = ngay).</summary>
        public void Apply(int channel, Rgb target, float duration)
        {
            if (!_index.TryGetValue(channel, out int s)) return;
            ref var slot = ref _slots[s];
            slot.From = slot.Tween;
            slot.To = target;
            slot.Time = 0f;
            slot.Duration = duration;
        }

        /// <summary>Trigger Pulse: trộn màu nhịp sáng lên màu của kênh (vào, giữ, ra), thay nhịp đang chạy nếu có.</summary>
        public void Pulse(int channel, Rgb color, float fadeIn, float hold, float fadeOut)
        {
            if (!_index.TryGetValue(channel, out int s)) return;
            ref var slot = ref _slots[s];
            slot.PulseActive = true;
            slot.PulseColor = color;
            slot.PulseTime = 0f;
            slot.FadeIn = fadeIn;
            slot.Hold = hold;
            slot.FadeOut = fadeOut;
        }

        public void Advance(float dt)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                ref var s = ref _slots[i];
                if (s.Time < s.Duration) s.Time += dt;
                if (!s.PulseActive) continue;
                s.PulseTime += dt;
                if (s.PulseWeight <= 0f && s.PulseTime > s.FadeIn) s.PulseActive = false;
            }
        }

        /// <summary>Màu hiện tại của slot (đã trộn nhịp sáng).</summary>
        public Rgb Get(int slot)
        {
            ref var s = ref _slots[slot];
            var v = s.Tween;
            float w = s.PulseWeight;
            return w > 0f ? Rgb.Lerp(v, s.PulseColor, w) : v;
        }

        /// <summary>Màu hiện tại của kênh, hoặc <paramref name="fallback"/> nếu level không dùng kênh đó.</summary>
        public Rgb GetChannel(int channel, Rgb fallback) => _index.TryGetValue(channel, out int s) ? Get(s) : fallback;
    }
}
