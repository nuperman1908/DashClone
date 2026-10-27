using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DashClone.Core
{
    public enum ParamKind { Float, Bool, Group, Color, Choice }

    /// <summary>Mô tả một tham số của object: kiểu, mặc định, khoảng cho phép (dùng cho inspector có kiểu).</summary>
    public sealed class ParamDef
    {
        public string Key;
        public string Label;
        public ParamKind Kind;
        public object Default;
        public float Min = float.NegativeInfinity;
        public float Max = float.PositiveInfinity;
        public string[] Options;
        /// <summary>Tham số bắt buộc được điền sẵn khi đặt object; tham số tùy chọn chỉ hiện trong inspector.</summary>
        public bool Required = true;
    }

    public static class ParamSchema
    {
        static ParamDef F(string key, string label, double def, float min = float.NegativeInfinity, float max = float.PositiveInfinity)
            => new ParamDef { Key = key, Label = label, Kind = ParamKind.Float, Default = def, Min = min, Max = max };
        static ParamDef G(string key, string label, double def)
            => new ParamDef { Key = key, Label = label, Kind = ParamKind.Group, Default = def, Min = 1, Max = MaxGroupId };
        static ParamDef B(string key, string label, bool def, bool required = true)
            => new ParamDef { Key = key, Label = label, Kind = ParamKind.Bool, Default = def, Required = required };
        static ParamDef C(string key, string label, string def)
            => new ParamDef { Key = key, Label = label, Kind = ParamKind.Color, Default = def };
        static ParamDef Ch(string key, string label, string def, params string[] options)
            => new ParamDef { Key = key, Label = label, Kind = ParamKind.Choice, Default = def, Options = options };

        public const int MaxGroupId = 9999;

        static readonly ParamDef[] None = new ParamDef[0];

        static readonly ParamDef[] CommonVisual =
        {
            B("hidden", "Bắt đầu ẩn", false, false),
            new ParamDef { Key = "opacity", Label = "Độ mờ", Kind = ParamKind.Float, Default = 1d, Min = 0, Max = 1, Required = false },
        };

        public static IReadOnlyList<ParamDef> For(ObjectType t)
        {
            switch (t)
            {
                case ObjectType.TriggerMove:
                    return new[] { G("target", "Group đích", 1), F("dx", "Dịch X (block)", 0), F("dy", "Dịch Y (block)", 2),
                        F("duration", "Thời gian (s)", 0.5, 0, 60), Ch("easing", "Easing", "inOut", "linear", "inOut") };
                case ObjectType.TriggerToggle:
                    return new[] { G("target", "Group đích", 1), B("on", "Bật", false) };
                case ObjectType.TriggerSpawn:
                    return new[] { G("target", "Group đích", 2), F("delay", "Trễ (s)", 0.5, 0, 60) };
                case ObjectType.TriggerColor:
                    return new[] { Ch("channel", "Kênh", "bg", "bg", "ground"), C("color", "Màu", "#FF3366"), F("duration", "Thời gian (s)", 0.5, 0, 60) };
                case ObjectType.TriggerAlpha:
                    return new[] { G("target", "Group đích", 1), F("opacity", "Độ mờ", 0.3, 0, 1), F("duration", "Thời gian (s)", 0.5, 0, 60) };
                case ObjectType.TriggerPulse:
                    return new[] { Ch("channel", "Kênh", "bg", "bg", "ground"), C("color", "Màu", "#FFFFFF"),
                        F("fadeIn", "Vào (s)", 0.05, 0, 60), F("hold", "Giữ (s)", 0.05, 0, 60), F("fadeOut", "Ra (s)", 0.3, 0, 60) };
                case ObjectType.TriggerCamera:
                    return new[] { F("zoom", "Zoom", 1.3, 0.4f, 3f), F("offsetY", "Lệch Y (block)", 0), F("duration", "Thời gian (s)", 1, 0, 60) };
            }
            if (ObjectRegistry.CategoryOf(t) == ObjectCategory.Finish || t == ObjectType.None) return None;
            var list = new List<ParamDef>(CommonVisual);
            if (ObjectRegistry.IsDecoration(t))
            {
                list.Insert(0, C("color", "Màu", "#FFFFFF"));
                list.Insert(1, Ch("z", "Lớp vẽ", ObjectRegistry.DefaultDecoLayer, ObjectRegistry.DecoLayers));
                list.Add(new ParamDef { Key = "spin", Label = "Quay (độ/s)", Kind = ParamKind.Float, Default = 0d, Min = -3600, Max = 3600, Required = false });
            }
            if (ObjectRegistry.IsOrb(t)) list.Add(B("multi", "Dùng lặp", false, false));
            if (ObjectRegistry.IsOrb(t) || ObjectRegistry.IsPad(t)) list.Add(B("reverse", "Đảo chiều", false, false));
            if (ObjectRegistry.IsPortal(t)) list.Add(new ParamDef { Key = "corridorBottom", Label = "Đáy hành lang", Kind = ParamKind.Float, Default = 0d, Required = false });
            return list;
        }

        /// <summary>Định nghĩa tham số <paramref name="key"/> của loại <paramref name="t"/>, hoặc null.</summary>
        public static ParamDef Find(ObjectType t, string key)
        {
            foreach (var p in For(t)) if (p.Key == key) return p;
            return null;
        }

        /// <summary>Loại có cho đổi scale không (14.1): mọi thứ có hình, trừ cột kết thúc và trigger.</summary>
        public static bool SupportsScale(ObjectType t)
        {
            var c = ObjectRegistry.CategoryOf(t);
            return t != ObjectType.None && c != ObjectCategory.Finish && c != ObjectCategory.Script;
        }

        public static Dictionary<string, object> Defaults(ObjectType t)
        {
            Dictionary<string, object> d = null;
            foreach (var p in For(t))
            {
                if (!p.Required) continue;
                if (d == null) d = new Dictionary<string, object>();
                d[p.Key] = p.Default;
            }
            return d;
        }

        public static string Help(ObjectType t)
        {
            if (ObjectRegistry.IsDecoration(t))
                return "Trang trí, không va chạm. color=#RRGGBB, z=B4..B1 (sau khối) | T1..T3 (trước khối), opacity, spin (độ/s), hidden.";
            switch (t)
            {
                case ObjectType.TriggerMove: return "target, dx, dy (block), duration (s), easing=linear|inOut. Group bị Move trở thành object động.";
                case ObjectType.TriggerToggle: return "target, on=true|false. Object có hidden=true bắt đầu ẩn.";
                case ObjectType.TriggerSpawn: return "target (group chứa trigger spawnOnly=true), delay (s).";
                case ObjectType.TriggerColor: return "channel=bg|ground, color=#RRGGBB, duration (s).";
                case ObjectType.TriggerAlpha: return "target, opacity 0..1, duration (s). Chỉ ảnh hưởng hình ảnh.";
                case ObjectType.TriggerPulse: return "channel=bg|ground, color, fadeIn, hold, fadeOut (s).";
                case ObjectType.TriggerCamera: return "zoom (nhân độ rộng khung nhìn), offsetY (block), duration (s).";
                default: return "Tham số chung: multi=true (orb dùng lặp), reverse=true, hidden=true, opacity, corridorBottom (portal form).";
            }
        }

        /// <summary>Tham số dạng "khóa=giá trị; ...". Số → double, true/false → bool, còn lại là chuỗi.</summary>
        public static Dictionary<string, object> Parse(string text)
        {
            var d = new Dictionary<string, object>();
            foreach (var part in text.Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part.Substring(0, eq).Trim();
                string v = part.Substring(eq + 1).Trim();
                if (bool.TryParse(v, out bool b)) d[k] = b;
                else if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double n)
                         && !double.IsNaN(n) && !double.IsInfinity(n)) d[k] = n;
                else d[k] = v;
            }
            return d.Count > 0 ? d : null;
        }

        public static string Format(Dictionary<string, object> p)
        {
            if (p == null) return "";
            return string.Join("; ", p.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv =>
                kv.Key + "=" + (kv.Value is double d ? d.ToString("R", CultureInfo.InvariantCulture)
                    : kv.Value is bool b ? (b ? "true" : "false") : kv.Value?.ToString())));
        }

        /// <summary>Kiểm tra một giá trị theo định nghĩa. Trả về null nếu hợp lệ, ngược lại là thông báo lỗi.</summary>
        public static string Validate(ParamDef def, object value)
        {
            switch (def.Kind)
            {
                case ParamKind.Bool:
                    return value is bool ? null : $"{def.Key} phải là true/false";
                case ParamKind.Float:
                case ParamKind.Group:
                    if (!(value is double d) || double.IsNaN(d) || double.IsInfinity(d)) return $"{def.Key} phải là số hữu hạn";
                    if (d < def.Min || d > def.Max) return $"{def.Key} ngoài khoảng {def.Min}..{def.Max}";
                    if (def.Kind == ParamKind.Group && d != Math.Floor(d)) return $"{def.Key} phải là số nguyên";
                    return null;
                case ParamKind.Color:
                    return value is string s && LevelSerializer.TryParseColor(s, out _, out _, out _) ? null : $"{def.Key} phải có dạng #RRGGBB";
                case ParamKind.Choice:
                    return value is string c && Array.IndexOf(def.Options, c) >= 0 ? null : $"{def.Key} phải là một trong: {string.Join(", ", def.Options)}";
            }
            return null;
        }
    }
}
