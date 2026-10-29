using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DashClone.Core
{
    /// <summary>File level do bản game mới hơn tạo ra: từ chối thay vì nạp sai.</summary>
    public sealed class LevelVersionException : FormatException
    {
        public int Version { get; }
        public LevelVersionException(int version)
            : base($"Level dùng định dạng phiên bản {version}, game này chỉ đọc được đến {LevelData.FormatVersion}. Hãy cập nhật game.")
        { Version = version; }
    }

    /// <summary>
    /// Đọc/ghi level JSON. Mỗi object theo GDD 8.2; <c>id</c> nhận số (giá trị enum) hoặc tên enum.
    /// Khi ghi: mỗi object một dòng, bỏ trường mặc định để dễ diff.
    /// </summary>
    public static class LevelSerializer
    {
        public static LevelData FromJson(string json)
        {
            if (!(MiniJson.Parse(json) is Dictionary<string, object> root))
                throw new FormatException("Level JSON phải là một object");

            int version = (int)GetNumber(root, "version", 1);
            if (version > LevelData.FormatVersion)
                throw new LevelVersionException(version);

            var level = new LevelData
            {
                Name = GetString(root, "name", "Untitled"),
                Id = GetString(root, "id", ""),
                Author = GetString(root, "author", ""),
                CreatedUtc = (long)GetNumber(root, "createdUtc", 0),
                ModifiedUtc = (long)GetNumber(root, "modifiedUtc", 0),
                Song = GetString(root, "song", ""),
                SongOffset = (float)GetNumber(root, "songOffset", 0),
                BackgroundColor = GetString(root, "bgColor", "#287DFF"),
                GroundColor = GetString(root, "groundColor", "#0047C2"),
                StartSpeed = (int)GetNumber(root, "startSpeed", 1),
                StartForm = ParseEnum(GetString(root, "startForm", "Cube"), FormKind.Cube),
                StartMini = GetBool(root, "startMini", false),
                StartGravityFlipped = GetBool(root, "startGravityFlipped", false),
                Bpm = (float)GetNumber(root, "bpm", 128),
                MusicHash = GetString(root, "musicHash", ""),
                MusicName = GetString(root, "musicName", ""),
                OriginId = GetString(root, "originId", ""),
            };
            if (root.TryGetValue("editor", out var edRaw) && edRaw is Dictionary<string, object> ed)
                ReadEditor(ed, level.Editor);
            if (root.TryGetValue("channels", out var chRaw) && chRaw is Dictionary<string, object> chd)
                ReadChannels(chd, level.ChannelColors);

            if (root.TryGetValue("objects", out var objsRaw) && objsRaw is List<object> objs)
            {
                level.Objects.Capacity = objs.Count;
                for (int i = 0; i < objs.Count; i++)
                {
                    if (!(objs[i] is Dictionary<string, object> o))
                        throw new FormatException($"Object #{i} không phải object JSON");
                    level.Objects.Add(ReadObject(o, i));
                }
            }
            return level;
        }

        static LevelObject ReadObject(Dictionary<string, object> o, int index)
        {
            var obj = new LevelObject
            {
                Type = ReadType(o, index),
                X = (float)GetNumber(o, "x", 0),
                Y = (float)GetNumber(o, "y", 0),
                Rot = (float)GetNumber(o, "rot", 0),
                FlipX = GetBool(o, "flipX", false),
                FlipY = GetBool(o, "flipY", false),
                Scale = (float)GetNumber(o, "scale", 1),
                Layer = (int)Clamp(GetNumber(o, "layer", 0), 0, MaxLayer),
            };
            // Số quá lớn làm hỏng SAT, lưới không gian, camera (FDD 8). Ngoài vùng chơi thì validator báo lỗi.
            obj.X = (float)Clamp(obj.X, -SaneCoord, SaneCoord);
            obj.Y = (float)Clamp(obj.Y, -SaneCoord, SaneCoord);
            obj.Rot = (float)(obj.Rot % 360.0);
            obj.Scale = (float)Math.Min(obj.Scale, MaxScale);
            if (o.TryGetValue("groupIds", out var g) && g is List<object> gl)
            {
                obj.GroupIds = new int[gl.Count];
                for (int k = 0; k < gl.Count; k++)
                    obj.GroupIds[k] = gl[k] is double d ? (int)d : 0;
            }
            if (o.TryGetValue("params", out var p) && p is Dictionary<string, object> pd && pd.Count > 0)
                obj.Params = pd;
            return obj;
        }

        public const double SaneCoord = 100000;
        public const float MaxScale = 16f;
        public const int MaxLayer = 99;

        static double Clamp(double v, double min, double max) => v < min ? min : v > max ? max : v;

        /// <summary>Khối "channels": {"5": "#RRGGBB"}. Bỏ qua khóa không phải kênh có màu gốc riêng và màu sai định dạng.</summary>
        static void ReadChannels(Dictionary<string, object> d, Dictionary<int, string> into)
        {
            foreach (var kv in d)
            {
                if (!ColorChannel.TryParse(kv.Key, out int ch) || ch == ColorChannel.Bg || ch == ColorChannel.Ground) continue;
                if (kv.Value is string hex && TryParseColor(hex, out _, out _, out _)) into[ch] = hex;
            }
        }

        static void WriteChannels(StringBuilder sb, Dictionary<int, string> channels)
        {
            var keys = new List<int>(channels.Keys);
            keys.Sort();
            sb.Append("  \"channels\": {");
            for (int i = 0; i < keys.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                MiniJson.WriteString(sb, ColorChannel.NameOf(keys[i]));
                sb.Append(": ");
                MiniJson.WriteString(sb, channels[keys[i]]);
            }
            sb.Append("},\n");
        }

        static void ReadEditor(Dictionary<string, object> d, EditorMeta m)
        {
            if (d.TryGetValue("startPos", out var sp) && sp is double x)
            {
                m.HasStartPos = true;
                m.StartPosX = (float)Clamp(x, 0, LevelData.MaxLength);
            }
            if (d.TryGetValue("guidelines", out var g) && g is List<object> gl)
            {
                foreach (var v in gl)
                {
                    if (m.Guidelines.Count >= EditorMeta.MaxGuidelines) break;
                    if (v is double t && t >= 0) m.Guidelines.Add((float)t);
                }
                m.Guidelines.Sort();
            }
            if (d.TryGetValue("bookmarks", out var b) && b is List<object> bl)
            {
                foreach (var item in bl)
                {
                    if (!(item is List<object> e) || e.Count != 4) continue;
                    if (!(e[0] is double slot && e[1] is double cx && e[2] is double cy && e[3] is double w)) continue;
                    int s = (int)slot;
                    if (s < 0 || s >= EditorMeta.BookmarkCount) continue;
                    m.Bookmarks[s * 3] = (float)Clamp(cx, -SaneCoord, SaneCoord);
                    m.Bookmarks[s * 3 + 1] = (float)Clamp(cy, -SaneCoord, SaneCoord);
                    m.Bookmarks[s * 3 + 2] = (float)Clamp(w, 1, 1000);
                }
            }
        }

        static void WriteEditor(StringBuilder sb, EditorMeta m)
        {
            sb.Append("  \"editor\": {");
            bool first = true;
            void Key(string k)
            {
                if (!first) sb.Append(", ");
                first = false;
                MiniJson.WriteString(sb, k);
                sb.Append(": ");
            }
            if (m.HasStartPos) { Key("startPos"); MiniJson.WriteNumber(sb, m.StartPosX); }
            if (m.Guidelines.Count > 0) { Key("guidelines"); MiniJson.WriteValue(sb, m.Guidelines); }
            bool anyMark = false;
            for (int i = 0; i < EditorMeta.BookmarkCount; i++) anyMark |= m.HasBookmark(i);
            if (anyMark)
            {
                Key("bookmarks");
                sb.Append('[');
                bool firstMark = true;
                for (int i = 0; i < EditorMeta.BookmarkCount; i++)
                {
                    if (!m.HasBookmark(i)) continue;
                    if (!firstMark) sb.Append(", ");
                    firstMark = false;
                    sb.Append('[').Append(i).Append(", ");
                    MiniJson.WriteNumber(sb, m.Bookmarks[i * 3]); sb.Append(", ");
                    MiniJson.WriteNumber(sb, m.Bookmarks[i * 3 + 1]); sb.Append(", ");
                    MiniJson.WriteNumber(sb, m.Bookmarks[i * 3 + 2]);
                    sb.Append(']');
                }
                sb.Append(']');
            }
            sb.Append("},\n");
        }

        static ObjectType ReadType(Dictionary<string, object> o, int index)
        {
            if (!o.TryGetValue("id", out var id))
                throw new FormatException($"Object #{index} thiếu 'id'");
            if (id is double d)
            {
                var t = (ObjectType)(int)d;
                if (!Enum.IsDefined(typeof(ObjectType), t))
                    throw new FormatException($"Object #{index}: id {d} không tồn tại");
                return t;
            }
            if (id is string s && Enum.TryParse(s, true, out ObjectType named))
                return named;
            throw new FormatException($"Object #{index}: id '{id}' không hợp lệ");
        }

        public static string ToJson(LevelData level)
        {
            var sb = new StringBuilder(64 + level.Objects.Count * 48);
            sb.Append("{\n");
            Field(sb, "version", LevelData.FormatVersion);
            Field(sb, "name", level.Name);
            if (!string.IsNullOrEmpty(level.Id)) Field(sb, "id", level.Id);
            if (!string.IsNullOrEmpty(level.Author)) Field(sb, "author", level.Author);
            if (level.CreatedUtc != 0) Field(sb, "createdUtc", (double)level.CreatedUtc);
            if (level.ModifiedUtc != 0) Field(sb, "modifiedUtc", (double)level.ModifiedUtc);
            Field(sb, "song", level.Song);
            Field(sb, "songOffset", level.SongOffset);
            Field(sb, "bgColor", level.BackgroundColor);
            Field(sb, "groundColor", level.GroundColor);
            if (level.ChannelColors.Count > 0) WriteChannels(sb, level.ChannelColors);
            Field(sb, "startSpeed", level.StartSpeed);
            Field(sb, "startForm", level.StartForm.ToString());
            Field(sb, "startMini", level.StartMini);
            Field(sb, "startGravityFlipped", level.StartGravityFlipped);
            Field(sb, "bpm", level.Bpm);
            if (!string.IsNullOrEmpty(level.MusicHash)) Field(sb, "musicHash", level.MusicHash);
            if (!string.IsNullOrEmpty(level.MusicName)) Field(sb, "musicName", level.MusicName);
            if (!string.IsNullOrEmpty(level.OriginId)) Field(sb, "originId", level.OriginId);
            if (level.Editor != null && !level.Editor.IsEmpty) WriteEditor(sb, level.Editor);
            sb.Append("  \"objects\": [\n");
            for (int i = 0; i < level.Objects.Count; i++)
            {
                sb.Append("    ");
                WriteObject(sb, level.Objects[i]);
                sb.Append(i + 1 < level.Objects.Count ? ",\n" : "\n");
            }
            sb.Append("  ]\n}\n");
            return sb.ToString();
        }

        static void WriteObject(StringBuilder sb, LevelObject o)
        {
            sb.Append("{\"id\": ");
            MiniJson.WriteString(sb, o.Type.ToString());
            sb.Append(", \"x\": ");
            MiniJson.WriteNumber(sb, o.X);
            sb.Append(", \"y\": ");
            MiniJson.WriteNumber(sb, o.Y);
            if (o.Rot != 0f) { sb.Append(", \"rot\": "); MiniJson.WriteNumber(sb, o.Rot); }
            if (o.FlipX) sb.Append(", \"flipX\": true");
            if (o.FlipY) sb.Append(", \"flipY\": true");
            if (o.Scale != 1f) { sb.Append(", \"scale\": "); MiniJson.WriteNumber(sb, o.Scale); }
            if (o.GroupIds != null && o.GroupIds.Length > 0) { sb.Append(", \"groupIds\": "); MiniJson.WriteValue(sb, o.GroupIds); }
            if (o.Params != null && o.Params.Count > 0) { sb.Append(", \"params\": "); MiniJson.WriteValue(sb, o.Params); }
            if (o.Layer != 0) { sb.Append(", \"layer\": "); MiniJson.WriteNumber(sb, o.Layer); }
            sb.Append('}');
        }

        static void Field(StringBuilder sb, string key, object value)
        {
            sb.Append("  ");
            MiniJson.WriteString(sb, key);
            sb.Append(": ");
            MiniJson.WriteValue(sb, value);
            sb.Append(",\n");
        }

        static string GetString(Dictionary<string, object> d, string key, string fallback)
            => d.TryGetValue(key, out var v) && v is string s ? s : fallback;

        static double GetNumber(Dictionary<string, object> d, string key, double fallback)
            => d.TryGetValue(key, out var v) && v is double n ? n : fallback;

        static bool GetBool(Dictionary<string, object> d, string key, bool fallback)
            => d.TryGetValue(key, out var v) && v is bool b ? b : fallback;

        static T ParseEnum<T>(string s, T fallback) where T : struct
            => Enum.TryParse(s, true, out T v) ? v : fallback;

        /// <summary>Đọc màu "#RRGGBB" thành RGB 0..1. Trả về false nếu sai định dạng.</summary>
        public static bool TryParseColor(string hex, out float r, out float g, out float b)
        {
            r = g = b = 1f;
            if (string.IsNullOrEmpty(hex) || hex[0] != '#' || hex.Length != 7)
                return false;
            if (!int.TryParse(hex.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v))
                return false;
            r = ((v >> 16) & 0xFF) / 255f;
            g = ((v >> 8) & 0xFF) / 255f;
            b = (v & 0xFF) / 255f;
            return true;
        }
    }
}
