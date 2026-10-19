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
            };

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
            };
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
            Field(sb, "startSpeed", level.StartSpeed);
            Field(sb, "startForm", level.StartForm.ToString());
            Field(sb, "startMini", level.StartMini);
            Field(sb, "startGravityFlipped", level.StartGravityFlipped);
            Field(sb, "bpm", level.Bpm);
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
