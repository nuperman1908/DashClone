using System;
using System.Globalization;

namespace DashClone.Core
{
    /// <summary>Màu RGB 0..1 thuần C# (Core không dùng UnityEngine.Color).</summary>
    public readonly struct Rgb : IEquatable<Rgb>
    {
        public readonly float R, G, B;

        public Rgb(float r, float g, float b) { R = r; G = g; B = b; }

        public static readonly Rgb White = new Rgb(1f, 1f, 1f);

        /// <summary>Đọc "#RRGGBB"; sai định dạng thì trả về <paramref name="fallback"/>.</summary>
        public static Rgb Parse(string hex, Rgb fallback)
            => LevelSerializer.TryParseColor(hex, out float r, out float g, out float b) ? new Rgb(r, g, b) : fallback;

        public static Rgb Lerp(Rgb a, Rgb b, float t)
        {
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return new Rgb(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
        }

        public bool Equals(Rgb o) => R == o.R && G == o.G && B == o.B;
        public override bool Equals(object obj) => obj is Rgb o && Equals(o);
        public override int GetHashCode() => (R.GetHashCode() * 397 ^ G.GetHashCode()) * 397 ^ B.GetHashCode();
        public static bool operator ==(Rgb a, Rgb b) => a.Equals(b);
        public static bool operator !=(Rgb a, Rgb b) => !a.Equals(b);
        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "({0:0.###}, {1:0.###}, {2:0.###})", R, G, B);
    }

    /// <summary>
    /// Kênh màu (FDD A3, A11). Kênh người dùng 1..<see cref="MaxUser"/>; kênh đặc biệt đánh số từ 1000 và có tên:
    /// bg (màu nền), ground (màu sàn), line (đường viền sàn), object (màu mặc định của object).
    /// Giá trị tham số "channel" là số (kênh người dùng) hoặc tên chuỗi; level cũ chỉ có "bg"/"ground".
    /// </summary>
    public static class ColorChannel
    {
        public const int MaxUser = 999;
        public const int Bg = 1000;
        public const int Ground = 1001;
        public const int Line = 1002;
        public const int ObjectColor = 1004;
        public const int Line3D = 1003;
        public const int P1 = 1005;
        public const int P2 = 1006;
        public const int Lbg = 1007;

        /// <summary>
        /// Kênh đặc biệt theo thứ tự hiển thị; <see cref="SpecialNames"/> cùng chỉ số. Số theo kênh GD cùng tên
        /// (3DL, P1, P2, Lbg): màu gốc là màu người chơi / nền sáng hơn, trigger Color và Pulse đổi được như kênh thường.
        /// </summary>
        public static readonly int[] SpecialIds = { Bg, Ground, Line, ObjectColor, Line3D, P1, P2, Lbg };
        public static readonly string[] SpecialNames = { "bg", "ground", "line", "object", "3dl", "p1", "p2", "lbg" };

        public static bool IsValid(int channel) => (channel >= 1 && channel <= MaxUser) || IsSpecial(channel);

        public static bool IsSpecial(int channel) => Array.IndexOf(SpecialIds, channel) >= 0;

        public static string NameOf(int channel)
        {
            int i = Array.IndexOf(SpecialIds, channel);
            return i >= 0 ? SpecialNames[i] : channel.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Số kênh từ tên đặc biệt, số trong chuỗi ("12"), hoặc số nguyên (double). Sai thì false.</summary>
        public static bool TryParse(object value, out int channel)
        {
            channel = 0;
            if (value is double d)
            {
                if (double.IsNaN(d) || d != Math.Floor(d) || d < 1 || d > MaxUser) return false;
                channel = (int)d;
                return true;
            }
            if (value is string s)
            {
                int i = Array.IndexOf(SpecialNames, s);
                if (i >= 0) { channel = SpecialIds[i]; return true; }
                if (int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n >= 1 && n <= MaxUser)
                {
                    channel = n;
                    return true;
                }
            }
            return false;
        }

        public const string ParamKey = "channel";

        /// <summary>Kênh của object (tham số "channel"); false nếu không khai báo hoặc giá trị sai.</summary>
        public static bool TryRead(LevelObject o, out int channel)
        {
            channel = 0;
            return o.Params != null && o.Params.TryGetValue(ParamKey, out var v) && TryParse(v, out channel);
        }

        /// <summary>Kênh của object, hoặc <paramref name="fallback"/> khi không khai báo / sai.</summary>
        public static int Read(LevelObject o, int fallback) => TryRead(o, out int c) ? c : fallback;

        /// <summary>Có khai báo tham số "channel" hay không (kể cả giá trị sai, để validator báo).</summary>
        public static bool HasChannelParam(LevelObject o) => o.HasParam("channel");
    }
}
