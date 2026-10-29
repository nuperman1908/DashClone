using System;

namespace DashClone.Core
{
    /// <summary>Hàm easing của trigger Move. Giá trị số của <see cref="Mode"/> lưu trong <see cref="BakedObject.Easing"/>.</summary>
    public static class Ease
    {
        public const byte Linear = 0, InOut = 1, EaseIn = 2, EaseOut = 3;
        public const float DefaultRate = 2f;

        /// <summary>Tên easing trong tham số "easing" → mã; tên lạ là tuyến tính.</summary>
        public static byte Mode(string name)
        {
            switch (name)
            {
                case "inOut": return InOut;
                case "easeIn": return EaseIn;
                case "easeOut": return EaseOut;
                default: return Linear;
            }
        }

        /// <summary>k thuộc 0..1 → giá trị đã easing. InOut giữ nguyên smoothstep cũ để level cũ chạy y hệt.</summary>
        public static float Apply(byte mode, float k, float rate)
        {
            switch (mode)
            {
                case InOut: return k * k * (3f - 2f * k);
                case EaseIn: return (float)Math.Pow(k, rate);
                case EaseOut: return 1f - (float)Math.Pow(1f - k, rate);
                default: return k;
            }
        }
    }
}
