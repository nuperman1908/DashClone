using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace DashClone.Core
{
    /// <summary>Kết quả nhập level Geometry Dash: số object theo từng nhóm và những gì bị bỏ hoặc làm gần đúng.</summary>
    public sealed class GdImportReport
    {
        public string Name = "", Author = "", Description = "", Song = "";
        /// <summary><see cref="Decoration"/> = trang trí bị bỏ; <see cref="DecorationKept"/> = trang trí đã đổi (nằm trong <see cref="Converted"/>).</summary>
        public int Total, Converted, Decoration, DecorationKept;
        /// <summary>Lý do → số object bị bỏ (trigger chưa hỗ trợ, portal 2.2...).</summary>
        public readonly SortedDictionary<string, int> Skipped = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>Lý do → số object được giữ nhưng đổi gần đúng.</summary>
        public readonly SortedDictionary<string, int> Approximated = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>ID không có trong bảng (trang trí, hoặc object của GD 2.2) → số lần.</summary>
        public readonly Dictionary<int, int> UnknownIds = new Dictionary<int, int>();

        internal void Skip(string reason) => Skipped[reason] = Skipped.TryGetValue(reason, out int n) ? n + 1 : 1;
        internal void Approx(string reason) => Approximated[reason] = Approximated.TryGetValue(reason, out int n) ? n + 1 : 1;

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append("Level: ").Append(Name);
            if (Author.Length > 0) sb.Append(" (").Append(Author).Append(')');
            sb.AppendLine();
            if (Song.Length > 0) sb.Append("Nhạc gốc: ").AppendLine(Song);
            sb.Append("Object GD: ").Append(Total).Append(" → đã đổi ").Append(Converted)
              .Append(" (trang trí ").Append(DecorationKept).Append("), trang trí bỏ qua ").Append(Decoration).AppendLine();
            if (Approximated.Count > 0)
            {
                sb.AppendLine("Đổi gần đúng:");
                foreach (var kv in Approximated) sb.Append("  ").Append(kv.Value).Append(" × ").AppendLine(kv.Key);
            }
            if (Skipped.Count > 0)
            {
                sb.AppendLine("Bỏ qua (chưa hỗ trợ):");
                foreach (var kv in Skipped) sb.Append("  ").Append(kv.Value).Append(" × ").AppendLine(kv.Key);
            }
            if (UnknownIds.Count > 0)
            {
                var list = new List<KeyValuePair<int, int>>(UnknownIds);
                list.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : a.Key.CompareTo(b.Key));
                sb.Append("ID trang trí/không rõ nhiều nhất: ");
                for (int i = 0; i < list.Count && i < 15; i++)
                    sb.Append(i > 0 ? ", " : "").Append(list[i].Key).Append('×').Append(list[i].Value);
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Nhập level Geometry Dash (file .gmd hoặc chuỗi level) thành <see cref="LevelData"/>.
    /// Tọa độ GD: 30 đơn vị = 1 block, tâm object; góc xoay theo chiều kim đồng hồ như game này.
    /// Khối, gai, cưa giữ hitbox gốc qua tham số ghi đè (<see cref="LevelBaker.LocalHitboxOf"/>);
    /// trang trí đổi sang hình trang trí gần nhất (<see cref="GdDecoTable"/>) với màu theo kênh màu của level;
    /// trigger đổi sang bộ trigger của game nếu có tương đương.
    /// </summary>
    public static class GdImporter
    {
        const float Unit = 30f;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Màu người chơi của game, dùng cho kênh P1/P2 của GD (trùng Palette.PlayerPrimary/Secondary).</summary>
        const string PlayerColor1 = "#7CFF4F", PlayerColor2 = "#46E6FF";

        /// <summary>Một kênh màu trong header GD (kS38): RGB, độ mờ, màu người chơi (1/2), chép từ kênh khác.</summary>
        sealed class Channel
        {
            public string Hex = "#FFFFFF";
            public float Opacity = 1f;
            public int Player;
            public int Copy;
        }

        /// <summary>Trạng thái của một lần nhập: tùy chọn và bảng kênh màu.</summary>
        sealed class Context
        {
            public bool Decoration;
            public LevelData Level;
            public readonly Dictionary<int, Channel> Channels = new Dictionary<int, Channel>();
            /// <summary>Kênh màu game đã được trigger / trang trí dùng; chỉ những kênh này mới ghi màu gốc vào level.</summary>
            public readonly HashSet<int> UsedChannels = new HashSet<int>();
            /// <summary>true = giữ trigger nhắm group có trong file GD dù thành viên chưa nhập được (trigger chạy vô hại, cảnh báo ở validator).</summary>
            public bool KeepOrphans;
            /// <summary>Mọi group ID có trong file GD, kể cả của object bị bỏ.</summary>
            public readonly HashSet<int> RawGroups = new HashSet<int>();
        }

        // ------------------------------------------------------------------ Đọc file

        /// <summary>Nhập từ nội dung file .gmd (plist XML một level, GDShare/GD 2.2 xuất ra).</summary>
        /// <param name="decoration">false = bỏ mọi trang trí (level nhẹ hơn, chỉ còn phần chơi).</param>
        /// <param name="keepOrphanTriggers">true = giữ cả trigger nhắm group có trong file GD mà object trong đó chưa nhập được (ví dụ text, trang trí lạ).</param>
        public static LevelData ImportGmd(string gmdText, out GdImportReport report, bool decoration = true, bool keepOrphanTriggers = false)
        {
            var keys = ParsePlist(gmdText);
            if (!keys.TryGetValue("k4", out string data) || string.IsNullOrEmpty(data))
                throw new FormatException("File .gmd không có dữ liệu level (khóa k4)");
            string name = keys.TryGetValue("k2", out var n) ? n : "GD Level";
            var level = ImportLevelString(data, name, out report, decoration, keepOrphanTriggers);
            if (keys.TryGetValue("k5", out var author)) { level.Author = author; report.Author = author; }
            if (keys.TryGetValue("k3", out var desc)) report.Description = TryDecodeBase64Text(desc);
            if (keys.TryGetValue("k45", out var custom) && custom != "0") report.Song = "Newgrounds/custom song ID " + custom;
            else if (keys.TryGetValue("k8", out var official)) report.Song = "Nhạc chính thức số " + official;
            return level;
        }

        /// <summary>Nhập từ chuỗi level (mã hóa base64+gzip như trong file lưu, hoặc đã giải nén).</summary>
        public static LevelData ImportLevelString(string data, string name, out GdImportReport report, bool decoration = true, bool keepOrphanTriggers = false)
        {
            string raw = DecodeLevelString(data);
            report = new GdImportReport { Name = name };
            var level = new LevelData { Name = name };
            var parts = raw.Split(';');
            var ctx = new Context { Decoration = decoration, Level = level, KeepOrphans = keepOrphanTriggers };
            ReadHeader(parts[0], ctx);

            float maxX = 0f;
            for (int i = 1; i < parts.Length; i++)
            {
                if (parts[i].Length == 0) continue;
                var o = ParseObject(parts[i]);
                if (!o.TryGetValue(1, out var idText) || !int.TryParse(idText, NumberStyles.Integer, Inv, out int id)) continue;
                report.Total++;
                foreach (int g in Groups(o)) ctx.RawGroups.Add(g);
                float gx = F(o, 2, 0f);
                maxX = Math.Max(maxX, gx / Unit);
                int before = level.Objects.Count;
                Convert(id, o, level.Objects, report, ctx);
                if (level.Objects.Count > before) report.Converted++;
            }

            // Bỏ object nằm quá xa phía trước điểm xuất phát (validator chỉ nhận x ≥ -10).
            int dropped = level.Objects.RemoveAll(ob => ob.X < -10f);
            for (int i = 0; i < dropped; i++) report.Skip("object nằm trước điểm xuất phát (x < -10)");
            report.Converted -= dropped;

            // GD cho Spawn gọi vòng (lặp hiệu ứng); game coi là lỗi: bỏ trigger khép vòng tới khi hết vòng.
            for (int cycle = LevelValidator.FindSpawnCycle(level); cycle >= 0; cycle = LevelValidator.FindSpawnCycle(level))
            {
                level.Objects.RemoveAt(cycle);
                report.Converted--;
                report.Skip("trigger Spawn tạo vòng lặp");
            }
            Cleanup(level, report, ctx);

            // Màu gốc của các kênh còn được dùng (Color/Pulse hoặc trang trí), lấy theo header GD kể cả kênh chép / theo người chơi.
            var used = new HashSet<int>();
            foreach (var ob in level.Objects)
                if (ColorChannel.HasChannelParam(ob) && ColorChannel.TryRead(ob, out int ch)) used.Add(ch);
            foreach (int ch in used)
                if (ctx.UsedChannels.Contains(ch)) level.SetBaseColor(ch, ChannelColor(ctx, ch, out _));

            level.Objects.Add(new LevelObject(ObjectType.FinishLine, (float)Math.Ceiling(maxX) + 3f, 0f));
            return level;
        }

        /// <summary>
        /// Bỏ những object chắc chắn vô dụng sau khi đổi: trigger nhắm group chỉ còn trang trí (đã bỏ), bản sao y hệt,
        /// object không group nằm hẳn dưới mặt đất (không trigger nào kéo lên được).
        /// </summary>
        static void Cleanup(LevelData level, GdImportReport report, Context ctx)
        {
            var objs = level.Objects;
            int before = objs.Count;

            int under = objs.RemoveAll(o => o.GroupIds.Length == 0 && ObjectRegistry.CategoryOf(o.Type) != ObjectCategory.Script
                                            && o.Y + 0.5f * Math.Max(1f, o.Scale) < 0f);
            for (int i = 0; i < under; i++) report.Skip("object không group nằm dưới mặt đất");

            var seen = new HashSet<string>(StringComparer.Ordinal);
            int dup = objs.RemoveAll(o => ObjectRegistry.CategoryOf(o.Type) != ObjectCategory.Script && !seen.Add(Key(o)));
            for (int i = 0; i < dup; i++) report.Skip("bản sao trùng hoàn toàn");

            // Lặp tới khi ổn định: bỏ trigger có thể làm rỗng group mà Spawn khác nhắm tới.
            while (true)
            {
                var groups = new HashSet<int>();
                foreach (var o in objs) foreach (int g in o.GroupIds) groups.Add(g);
                if (ctx.KeepOrphans) groups.UnionWith(ctx.RawGroups); // group còn trong file GD thì trigger được giữ
                int dead = objs.RemoveAll(o => EditorQueries.TargetsGroup(o.Type) && !HasLiveTarget(o, groups));
                for (int i = 0; i < dead; i++) report.Skip("trigger nhắm group không còn object (đã bỏ)");
                if (dead == 0) break;
            }
            report.Converted -= before - objs.Count;
        }

        /// <summary>
        /// Trigger còn nhắm tới group có object không. Random có hai group đích, chỉ cần một còn sống;
        /// group tâm (Rotate, Scale) và group được theo (Follow) chỉ là tham chiếu, không phải đích.
        /// </summary>
        static bool HasLiveTarget(LevelObject o, HashSet<int> groups)
        {
            foreach (string key in EditorQueries.GroupKeys(o.Type))
            {
                if (key == "center" || key == "follow" || key == "dest") continue;
                if (groups.Contains((int)o.GetFloat(key, 0f))) return true;
            }
            return false;
        }

        static string Key(LevelObject o)
        {
            var sb = new StringBuilder();
            sb.Append((int)o.Type).Append('|').Append(o.X.ToString("R", Inv)).Append('|').Append(o.Y.ToString("R", Inv))
              .Append('|').Append(o.Rot.ToString("R", Inv)).Append('|').Append(o.FlipX).Append(o.FlipY)
              .Append('|').Append(o.Scale.ToString("R", Inv)).Append('|').Append(string.Join(".", o.GroupIds));
            if (o.Params != null)
                foreach (var kv in new SortedDictionary<string, object>(o.Params, StringComparer.Ordinal))
                    sb.Append('|').Append(kv.Key).Append('=').Append(System.Convert.ToString(kv.Value, Inv));
            return sb.ToString();
        }

        /// <summary>Giải mã chuỗi level: base64 URL-safe rồi gzip/zlib. Chuỗi đã giải nén thì trả lại nguyên.</summary>
        public static string DecodeLevelString(string data)
        {
            data = data.Trim();
            if (data.StartsWith("kS", StringComparison.Ordinal) || data.StartsWith("kA", StringComparison.Ordinal) || data.Contains(";"))
                return data;
            var b64 = new StringBuilder(data.Length + 4);
            foreach (char c in data)
            {
                if (c == '-') b64.Append('+');
                else if (c == '_') b64.Append('/');
                else if (!char.IsWhiteSpace(c) && c != '=') b64.Append(c);
            }
            while (b64.Length % 4 != 0) b64.Append('=');
            byte[] bytes = System.Convert.FromBase64String(b64.ToString());
            return Inflate(bytes);
        }

        static string Inflate(byte[] bytes)
        {
            Stream input = new MemoryStream(bytes);
            Stream z;
            if (bytes.Length > 2 && bytes[0] == 0x1F && bytes[1] == 0x8B)
                z = new GZipStream(input, CompressionMode.Decompress);
            else
            {
                if (bytes.Length > 2 && bytes[0] == 0x78) input.Position = 2; // header zlib
                z = new DeflateStream(input, CompressionMode.Decompress);
            }
            using (z)
            using (var r = new StreamReader(z, Encoding.UTF8))
                return r.ReadToEnd();
        }

        /// <summary>Đọc các cặp &lt;k&gt;khóa&lt;/k&gt;&lt;s|i|r&gt;giá trị&lt;/..&gt; ở mức ngoài cùng; &lt;t/&gt; = "1".</summary>
        public static Dictionary<string, string> ParsePlist(string xml)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            int p = 0;
            while (true)
            {
                int k = xml.IndexOf("<k>", p, StringComparison.Ordinal);
                if (k < 0) break;
                int ke = xml.IndexOf("</k>", k, StringComparison.Ordinal);
                if (ke < 0) break;
                string key = xml.Substring(k + 3, ke - k - 3);
                p = ke + 4;
                while (p < xml.Length && char.IsWhiteSpace(xml[p])) p++;
                if (p >= xml.Length || xml[p] != '<') continue;
                int tagEnd = xml.IndexOf('>', p);
                if (tagEnd < 0) break;
                string tag = xml.Substring(p + 1, tagEnd - p - 1);
                if (tag.EndsWith("/", StringComparison.Ordinal))
                {
                    d[key] = tag.StartsWith("t", StringComparison.Ordinal) ? "1" : "";
                    p = tagEnd + 1;
                    continue;
                }
                if (tag != "s" && tag != "i" && tag != "r") { p = tagEnd + 1; continue; }
                string close = "</" + tag + ">";
                int ve = xml.IndexOf(close, tagEnd, StringComparison.Ordinal);
                if (ve < 0) break;
                d[key] = UnescapeXml(xml.Substring(tagEnd + 1, ve - tagEnd - 1));
                p = ve + close.Length;
            }
            return d;
        }

        static string UnescapeXml(string s)
            => s.IndexOf('&') < 0 ? s
             : s.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&amp;", "&");

        static string TryDecodeBase64Text(string s)
        {
            try
            {
                string t = s.Replace('-', '+').Replace('_', '/');
                while (t.Length % 4 != 0) t += "=";
                return Encoding.UTF8.GetString(System.Convert.FromBase64String(t));
            }
            catch (FormatException) { return s; }
        }

        static Dictionary<int, string> ParseObject(string s)
        {
            var d = new Dictionary<int, string>();
            var kv = s.Split(',');
            for (int i = 0; i + 1 < kv.Length; i += 2)
                if (int.TryParse(kv[i], NumberStyles.Integer, Inv, out int k)) d[k] = kv[i + 1];
            return d;
        }

        static float F(Dictionary<int, string> o, int key, float fallback)
            => o.TryGetValue(key, out var v) && float.TryParse(v, NumberStyles.Float, Inv, out float f) && !float.IsNaN(f) && !float.IsInfinity(f) ? f : fallback;

        static bool B(Dictionary<int, string> o, int key) => o.TryGetValue(key, out var v) && v == "1";

        /// <summary>
        /// Đọc danh sách cặp "group.giá trị.group.giá trị..." (khóa chuỗi của Sequence, Advanced Random) thành tối đa
        /// <see cref="LevelBaker.MaxListGroups"/> cặp; cặp có group không hợp lệ bị bỏ, giá trị thiếu lấy <paramref name="fallback"/>.
        /// </summary>
        static List<KeyValuePair<int, float>> Pairs(Dictionary<int, string> o, int key, float fallback)
        {
            var list = new List<KeyValuePair<int, float>>();
            if (!o.TryGetValue(key, out var s) || string.IsNullOrEmpty(s)) return list;
            var parts = s.Split('.');
            for (int i = 0; i < parts.Length && list.Count < LevelBaker.MaxListGroups; i += 2)
            {
                if (!int.TryParse(parts[i], NumberStyles.Integer, Inv, out int g) || g <= 0 || g > ParamSchema.MaxGroupId) continue;
                float w = fallback;
                if (i + 1 < parts.Length && float.TryParse(parts[i + 1], NumberStyles.Float, Inv, out float f) && !float.IsNaN(f) && !float.IsInfinity(f)) w = f;
                list.Add(new KeyValuePair<int, float>(g, w));
            }
            return list;
        }

        // ------------------------------------------------------------------ Header

        static void ReadHeader(string header, Context ctx)
        {
            var level = ctx.Level;
            var kv = header.Split(',');
            var h = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < kv.Length; i += 2) h[kv[i]] = kv[i + 1];

            if (h.TryGetValue("kA2", out var mode) && int.TryParse(mode, out int m) && m >= 0 && m <= 7)
                level.StartForm = (FormKind)m; // cùng thứ tự: cube, ship, ball, ufo, wave, robot, spider, swing
            level.StartMini = h.TryGetValue("kA3", out var mini) && mini == "1";
            if (h.TryGetValue("kA4", out var sp) && int.TryParse(sp, out int s))
                level.StartSpeed = s == 0 ? 1 : s == 1 ? 0 : Math.Min(4, Math.Max(0, s)); // GD: 0 = 1x, 1 = 0.5x
            level.StartGravityFlipped = h.TryGetValue("kA11", out var flip) && flip == "1";
            if (h.TryGetValue("kA13", out var off) && float.TryParse(off, NumberStyles.Float, Inv, out float so))
                level.SongOffset = so;

            if (h.TryGetValue("kS38", out var colors))
            {
                foreach (var entry in colors.Split('|'))
                {
                    var c = entry.Split('_');
                    var props = new Dictionary<int, string>();
                    for (int i = 0; i + 1 < c.Length; i += 2)
                        if (int.TryParse(c[i], out int k)) props[k] = c[i + 1];
                    if (!props.TryGetValue(6, out var ch)) continue;
                    string hex = Hex(props, 1, 2, 3);
                    if (ch == "1000") level.BackgroundColor = hex;
                    else if (ch == "1001") level.GroundColor = hex;
                    if (!int.TryParse(ch, NumberStyles.Integer, Inv, out int chId)) continue;
                    ctx.Channels[chId] = new Channel
                    {
                        Hex = hex,
                        Opacity = Clamp(F(props, 7, 1f), 0f, 1f),
                        Player = (int)F(props, 4, -1f),
                        Copy = (int)F(props, 9, 0f),
                    };
                }
            }
            else if (h.ContainsKey("kS1"))
            {
                level.BackgroundColor = HexOf(h, "kS1", "kS2", "kS3");
                if (h.ContainsKey("kS4")) level.GroundColor = HexOf(h, "kS4", "kS5", "kS6");
            }
        }

        static string Hex(Dictionary<int, string> d, int r, int g, int b)
            => "#" + Byte(d.TryGetValue(r, out var x) ? x : "255") + Byte(d.TryGetValue(g, out var y) ? y : "255") + Byte(d.TryGetValue(b, out var z) ? z : "255");

        static string HexOf(Dictionary<string, string> d, string r, string g, string b)
            => "#" + Byte(d.TryGetValue(r, out var x) ? x : "255") + Byte(d.TryGetValue(g, out var y) ? y : "255") + Byte(d.TryGetValue(b, out var z) ? z : "255");

        static string Byte(string s)
        {
            float.TryParse(s, NumberStyles.Float, Inv, out float v);
            return ((int)Math.Max(0, Math.Min(255, Math.Round(v)))).ToString("X2", Inv);
        }

        static string Hex(Dictionary<int, string> o) => Hex(o, 7, 8, 9);

        /// <summary>
        /// Màu và độ mờ của kênh màu GD: kênh người chơi, đen/trắng cố định, kênh khai báo trong header
        /// (kể cả chép từ kênh khác), rồi mặc định của GD (nền, mặt đất, còn lại trắng).
        /// </summary>
        static string ChannelColor(Context ctx, int ch, out float opacity, int depth = 0)
        {
            opacity = 1f;
            switch (ch)
            {
                case 1005: return PlayerColor1;
                case 1006: return PlayerColor2;
                case 1010: return "#000000";
                case 1011: case 1012: return "#FFFFFF";
            }
            if (ctx.Channels.TryGetValue(ch, out var c))
            {
                opacity = c.Opacity;
                if (c.Player == 1) return PlayerColor1;
                if (c.Player == 2) return PlayerColor2;
                if (c.Copy > 0 && c.Copy != ch && depth < 8) return ChannelColor(ctx, c.Copy, out _, depth + 1);
                return c.Hex;
            }
            switch (ch)
            {
                case 1000: return ctx.Level.BackgroundColor;
                case 1001: case 1009: return ctx.Level.GroundColor;
                case 1003: case 1007: return Mix(ctx.Level.BackgroundColor, "#FFFFFF", 0.35f); // 3DL, LBG: nền sáng hơn
                default: return "#FFFFFF";
            }
        }

        /// <summary>Kênh màu GD → kênh của game (0 = không có: đen/trắng cố định; P1, P2, 3DL, Lbg đã có kênh riêng).</summary>
        static int GameChannel(int gdChannel)
        {
            if (gdChannel == 1009) gdChannel = ColorChannel.Ground; // GD "kênh sàn" thứ hai: cùng màu mặt đất
            return ColorChannel.IsValid(gdChannel) ? gdChannel : 0;
        }

        static string Mix(string a, string b, float t)
        {
            LevelSerializer.TryParseColor(a, out float ar, out float ag, out float ab);
            LevelSerializer.TryParseColor(b, out float br, out float bg, out float bb);
            string C(float x, float y) => ((int)Math.Round(255f * (x + (y - x) * t))).ToString("X2", Inv);
            return "#" + C(ar, br) + C(ag, bg) + C(ab, bb);
        }

        // ------------------------------------------------------------------ Object

        struct TableEntry
        {
            public int Type;
            public float H, W, X, Y, Radius;
            public bool SpikeShape;
        }

        static Dictionary<int, TableEntry> _table;

        static Dictionary<int, TableEntry> Table
        {
            get
            {
                if (_table != null) return _table;
                var t = new Dictionary<int, TableEntry>();
                foreach (var item in GdObjectTable.Data.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var f = item.Split(':');
                    var e = new TableEntry { Type = int.Parse(f[1], Inv), SpikeShape = f[4] == "s" };
                    var hb = f[2].Split(',');
                    e.H = float.Parse(hb[0], Inv); e.W = float.Parse(hb[1], Inv);
                    e.X = float.Parse(hb[2], Inv); e.Y = float.Parse(hb[3], Inv);
                    if (f[3].Length > 1) e.Radius = float.Parse(f[3].Substring(1), Inv);
                    t[int.Parse(f[0], Inv)] = e;
                }
                return _table = t;
            }
        }

        /// <summary>Portal, pad, orb của GD → loại tương ứng (hitbox theo cấu hình của game).</summary>
        static readonly Dictionary<int, ObjectType> Direct = new Dictionary<int, ObjectType>
        {
            { 12, ObjectType.PortalCube }, { 13, ObjectType.PortalShip }, { 47, ObjectType.PortalBall },
            { 111, ObjectType.PortalUfo }, { 660, ObjectType.PortalWave }, { 745, ObjectType.PortalRobot },
            { 1331, ObjectType.PortalSpider }, { 1933, ObjectType.PortalSwing },
            { 10, ObjectType.PortalGravityNormal }, { 11, ObjectType.PortalGravityFlip }, { 2926, ObjectType.PortalGravityToggle },
            { 99, ObjectType.PortalSizeNormal }, { 101, ObjectType.PortalSizeMini },
            { 45, ObjectType.PortalMirrorOn }, { 46, ObjectType.PortalMirrorOff },
            { 286, ObjectType.PortalDualOn }, { 287, ObjectType.PortalDualOff },
            { 747, ObjectType.PortalTeleportIn }, { 2902, ObjectType.PortalTeleportIn },
            { 749, ObjectType.PortalTeleportOut }, { 2064, ObjectType.PortalTeleportOut },
            // Khối chức năng (modifier) của GD 2.2: Allow Wave Drag, Stop Jump Buffer, Stop Dash, Allow Head Collision, Gravity Flip.
            { 1755, ObjectType.BlockD }, { 1813, ObjectType.BlockJ }, { 1829, ObjectType.BlockS },
            { 1859, ObjectType.BlockH }, { 2866, ObjectType.BlockF },
            { 200, ObjectType.SpeedHalf }, { 201, ObjectType.Speed1x }, { 202, ObjectType.Speed2x },
            { 203, ObjectType.Speed3x }, { 1334, ObjectType.Speed4x },
            { 35, ObjectType.PadYellow }, { 140, ObjectType.PadPink }, { 1332, ObjectType.PadRed }, { 67, ObjectType.PadBlue },
            { 36, ObjectType.OrbYellow }, { 141, ObjectType.OrbPink }, { 1333, ObjectType.OrbRed }, { 84, ObjectType.OrbBlue },
            { 1022, ObjectType.OrbGreen }, { 1330, ObjectType.OrbBlack }, { 1704, ObjectType.OrbDashGreen },
            { 1751, ObjectType.OrbDashPink }, { 3004, ObjectType.OrbSpider }, { 3005, ObjectType.PadSpider },
        };

        /// <summary>Chiều cao hitbox pad trong GD (px): pad nằm sát mặt đỡ, tâm cao bằng nửa hitbox.</summary>
        static readonly Dictionary<int, float> PadHeight = new Dictionary<int, float> { { 35, 4f }, { 140, 5f }, { 1332, 7f }, { 67, 6f } };

        /// <summary>Trigger và object GD không có tương đương (tên hiện trong báo cáo).</summary>
        static readonly Dictionary<int, string> Unsupported = new Dictionary<int, string>
        {
            { 1585, "trigger Animate" },
            { 1818, "trigger BG Effect On" }, { 1819, "trigger BG Effect Off" },
            { 1915, "trigger Don't Fade" }, { 1934, "trigger Song" },
            { 2015, "trigger Camera Rotate" }, { 2016, "trigger Camera Guide" },
            { 2062, "trigger Camera Edge" },
            { 2899, "trigger Options (2.2)" },
            { 22, "trigger Transition" }, { 23, "trigger Transition" }, { 24, "trigger Transition" }, { 25, "trigger Transition" },
            { 26, "trigger Transition" }, { 27, "trigger Transition" }, { 28, "trigger Transition" }, { 55, "trigger Transition" },
            { 56, "trigger Transition" }, { 57, "trigger Transition" }, { 58, "trigger Transition" }, { 59, "trigger Transition" },
            { 31, "Start Pos" }, { 3812, "object 2.2" }, { 3823, "object 2.2" },
        };

        /// <summary>Hình trang trí của GD (chữ cái trong <see cref="GdDecoTable"/>) → loại của game.</summary>
        static ObjectType DecoType(char kind)
        {
            switch (kind)
            {
                case 'S': return ObjectType.DecoSquare;
                case 'B': return ObjectType.DecoBlock;
                case 'C': return ObjectType.DecoCircle;
                case 'R': return ObjectType.DecoRing;
                case 'T': return ObjectType.DecoTriangle;
                case 'L': return ObjectType.DecoSlope;
                case 'G': return ObjectType.DecoGlow;
                case 'A': return ObjectType.DecoArrow;
                case 'W': return ObjectType.DecoGear;
                default: return ObjectType.DecoLine; // I, V
            }
        }

        struct DecoEntry
        {
            public char Kind;
            public int ZLayer, Channel;
        }

        static Dictionary<int, DecoEntry> _deco;

        static Dictionary<int, DecoEntry> Deco
        {
            get
            {
                if (_deco != null) return _deco;
                var t = new Dictionary<int, DecoEntry>();
                foreach (var item in GdDecoTable.Data.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var f = item.Split(':');
                    t[int.Parse(f[0], Inv)] = new DecoEntry
                    {
                        Kind = f[1][0], ZLayer = int.Parse(f[2], Inv), Channel = int.Parse(f[3], Inv),
                    };
                }
                return _deco = t;
            }
        }

        /// <summary>Lớp Z của GD (khóa 24: -3 B4, -1 B3, 1 B2, 3 B1, 5 T1, 7 T2, 9 T3) → tham số "z".</summary>
        static string DecoLayer(int gdZ)
        {
            if (gdZ <= -3) return "B4";
            if (gdZ <= -1) return "B3";
            if (gdZ <= 1) return "B2";
            if (gdZ <= 3) return "B1";
            if (gdZ <= 5) return "T1";
            if (gdZ <= 7) return "T2";
            return "T3";
        }

        /// <summary>
        /// Tạo object trang trí: scale đều, màu theo kênh chính (khóa 21, không có thì kênh mặc định của loại),
        /// độ mờ của kênh, lớp vẽ theo khóa 24. Thanh dọc (xích, cột) = thanh ngang xoay 90°.
        /// </summary>
        static void MakeDeco(ObjectType type, Func<ObjectType, LevelObject> make, Dictionary<int, string> o, Context ctx,
                             float sx, float sy, int defaultChannel, int defaultZ, bool vertical, GdImportReport report)
        {
            var ob = make(type);
            float us = (float)Math.Sqrt(sx * sy);
            if (Math.Abs(us - 1f) > 0.01f) ob.Scale = Clamp(us, 0.05f, LevelSerializer.MaxScale);
            if (vertical) ob.Rot = Norm(ob.Rot + 90f);

            int ch = (int)F(o, 21, 0f);
            if (ch <= 0) ch = defaultChannel;
            string color = ChannelColor(ctx, ch, out float opacity);
            int z = (int)F(o, 24, 0f);
            if (z == 0) z = defaultZ;
            Param(ob, "color", color);
            // Giữ cả kênh để Color/Pulse đổi được màu trang trí; "color" là màu dự phòng khi kênh GD không có tương đương.
            int gameChannel = GameChannel(ch);
            if (gameChannel > 0)
            {
                Param(ob, ColorChannel.ParamKey, ColorChannel.NameOf(gameChannel));
                ctx.UsedChannels.Add(gameChannel);
            }
            Param(ob, "z", DecoLayer(z));
            if (opacity < 0.999f) Param(ob, "opacity", (double)opacity);
            // Bánh răng GD tự quay; khóa 98 tắt quay.
            if (type == ObjectType.DecoGear && B(o, 98)) Param(ob, "spin", 0d);
            report.DecorationKept++;
        }

        static void Convert(int id, Dictionary<int, string> o, List<LevelObject> output, GdImportReport report, Context ctx)
        {
            float x = F(o, 2, 0f) / Unit, y = F(o, 3, 0f) / Unit;
            bool fx = B(o, 4), fy = B(o, 5);
            float rot = F(o, 6, 0f);
            float s = F(o, 32, 1f);
            float sx = s * F(o, 128, 1f), sy = s * F(o, 129, 1f);
            if (sx <= 0f) sx = 1f;
            if (sy <= 0f) sy = 1f;

            LevelObject Make(ObjectType t)
            {
                var ob = new LevelObject(t, x, y, Norm(rot)) { FlipX = fx, FlipY = fy };
                ob.GroupIds = Groups(o);
                ob.Layer = Math.Max(0, Math.Min(LevelSerializer.MaxLayer, (int)F(o, 20, 0f)));
                output.Add(ob);
                return ob;
            }

            if (TryTrigger(id, o, x, Make, report, ctx)) return;
            if (TryUtility(id, o, (float)Math.Sqrt(sx * sy), Make, report)) return;

            if (Direct.TryGetValue(id, out var direct))
            {
                var ob = Make(direct);
                float us = (float)Math.Sqrt(sx * sy);
                if (Math.Abs(us - 1f) > 0.01f) ob.Scale = Clamp(us, 0.1f, LevelSerializer.MaxScale);
                float shift = 0f;
                if (PadHeight.TryGetValue(id, out float ph))
                {
                    // Tâm pad GD cao nửa hitbox trên mặt đỡ; pad của game vẽ tại tâm ô.
                    shift = 0.5f - ph / Unit * 0.5f;
                    float oy = shift * (fy ? -1f : 1f);
                    double r = rot * Math.PI / 180.0;
                    ob.X = x + oy * (float)Math.Sin(r);
                    ob.Y = y + oy * (float)Math.Cos(r);
                }
                // Hitbox đúng như GD (pad, portal có trong bảng), tâm tại vị trí gốc của object GD.
                if (Table.TryGetValue(id, out var de))
                {
                    float k = ob.Scale;
                    SetBox(ob, de.W / Unit * sx / k, de.H / Unit * sy / k,
                           (de.X + de.W * 0.5f) / Unit * sx / k, ((de.Y + de.H * 0.5f) / Unit * sy - shift) / k);
                }
                // GD 2.2 Reverse (key 117) của pad/orb: bấm/chạm thì đảo hướng chạy ngang.
                if ((ObjectRegistry.IsOrb(direct) || ObjectRegistry.IsPad(direct)) && B(o, 117))
                    Param(ob, "reverse", true);
                // 747 là cặp liên kết (độ lệch Y ở khóa 54); 2902 không liên kết: ghép với portal ra gần nhất phía sau khi bake.
                if (id == 747)
                    ob.Params = new Dictionary<string, object> { { "dy", (double)(F(o, 54, 100f) / Unit) } };
                // GD 2.2 Free Mode (key 111) trên portal form / Dual bật: bỏ đáy và trần.
                if (ObjectRegistry.HasFreeMode(direct) && B(o, 111))
                {
                    if (ob.Params == null) ob.Params = new Dictionary<string, object>();
                    ob.Params["freeMode"] = true;
                }
                return;
            }

            if (Unsupported.TryGetValue(id, out var what)) { report.Skip(what); return; }

            if (Deco.TryGetValue(id, out var deco))
            {
                if (!ctx.Decoration) { report.Decoration++; return; }
                MakeDeco(DecoType(deco.Kind), Make, o, ctx, sx, sy, deco.Channel, deco.ZLayer, deco.Kind == 'V', report);
                return;
            }

            if (!Table.TryGetValue(id, out var e))
            {
                report.Decoration++;
                report.UnknownIds[id] = report.UnknownIds.TryGetValue(id, out int n) ? n + 1 : 1;
                return;
            }
            // Khối "không va chạm" (passable) / gai "no touch" chỉ còn là trang trí: giữ hình, bỏ va chạm.
            if (B(o, 134) || B(o, 121))
            {
                bool shapeKnown = e.Type == 0 || e.Type == 21 || e.Type == 2 && e.Radius <= 0f || e.Type == 25;
                if (!ctx.Decoration || !shapeKnown) { report.Decoration++; return; }
                var type = e.Type == 2 ? ObjectType.DecoTriangle : e.Type == 25 ? ObjectType.DecoSlope : ObjectType.DecoBlock;
                MakeDeco(type, Make, o, ctx, sx, sy, 1004, 5, false, report);
                return;
            }

            float cx = (e.X + e.W * 0.5f) / Unit, cy = (e.Y + e.H * 0.5f) / Unit;
            float w = e.W / Unit, h = e.H / Unit;
            switch (e.Type)
            {
                case 0:  // khối
                case 21: // khối vỡ
                {
                    var ob = Make(e.Type == 21 ? ObjectType.BreakableBlock : ObjectType.Block);
                    float bw = w * sx, bh = h * sy, bx = cx * sx, by = cy * sy;
                    if (Math.Abs(bw - 1f) > 0.001f || Math.Abs(bh - 1f) > 0.001f || Math.Abs(bx) > 0.001f || Math.Abs(by) > 0.001f)
                        SetBox(ob, bw, bh, bx, by);
                    return;
                }
                case 2: // nguy hiểm
                {
                    if (e.Radius > 0f)
                    {
                        // Cưa: hình vẽ đường kính ≈ hitbox / 0.85, hitbox tròn đúng bán kính GD.
                        var ob = Make(ObjectType.Saw);
                        float big = Math.Max(sx, sy);
                        float r = e.Radius / Unit * big;
                        ob.Scale = Clamp(2f * r / 0.85f, 0.05f, LevelSerializer.MaxScale);
                        Param(ob, LevelBaker.HitboxRadiusParam, (double)(r / ob.Scale));
                        return;
                    }
                    else
                    {
                        // Gai và hố gai: hình gai, cỡ theo chiều cao hitbox (gai GD 12 px cao trong ô 30 px).
                        var ob = Make(ObjectType.Spike);
                        float us = (float)Math.Sqrt(sx * sy) * Clamp(e.H / 12f, 0.25f, 1.5f);
                        ob.Scale = Clamp(us, 0.05f, LevelSerializer.MaxScale);
                        if (!e.SpikeShape) report.Approx("vật nguy hiểm khác (vẽ thành gai, giữ hitbox)");
                        SetBox(ob, w * sx / ob.Scale, h * sy / ob.Scale, cx * sx / ob.Scale, cy * sy / ob.Scale);
                        return;
                    }
                }
                case 25: // dốc
                    ConvertSlope(e, x, y, fx, fy, rot, sx, sy, o, output, report);
                    return;
                default:
                    report.Skip("object GD loại " + e.Type + " (id " + id + ")");
                    return;
            }
        }

        static void ConvertSlope(TableEntry e, float x, float y, bool fx, bool fy, float rot, float sx, float sy,
                                 Dictionary<int, string> o, List<LevelObject> output, GdImportReport report)
        {
            bool wide = e.W > e.H * 1.5f;
            float nr = Norm(rot);
            int k = (int)Math.Round(nr / 90f) & 3;
            if (Math.Abs(nr - k * 90f) > 0.5f && Math.Abs(nr - 360f) > 0.5f) report.Approx("dốc xoay góc lẻ (làm tròn về bội 90°)");
            if (Math.Abs(sx - sy) > 0.01f) report.Approx("dốc co giãn không đều");

            // Dốc mặc định của GD và của game: đi lên sang phải, góc vuông ở dưới-phải.
            // Lật trong hệ cục bộ rồi xoay theo chiều kim đồng hồ: (x, y) → (y, -x).
            int cx = fx ? -1 : 1, cy = fy ? 1 : -1;
            for (int i = 0; i < k; i++) { int t = cx; cx = cy; cy = -t; }

            if (wide && (k & 1) == 1)
            {
                // Dốc đứng 1×2: giữ nguyên lật và xoay của GD, SlopeOf tự đổi chỗ rộng/cao.
                var tall = new LevelObject(ObjectType.SlopeWide, x, y, k * 90f)
                {
                    FlipX = fx,
                    FlipY = fy,
                    GroupIds = Groups(o),
                    Layer = Math.Max(0, Math.Min(LevelSerializer.MaxLayer, (int)F(o, 20, 0f))),
                };
                float ts = (float)Math.Sqrt(sx * sy);
                if (Math.Abs(ts - 1f) > 0.01f) tall.Scale = Clamp(ts, 0.1f, LevelSerializer.MaxScale);
                output.Add(tall);
                return;
            }
            var ob = new LevelObject(wide ? ObjectType.SlopeWide : ObjectType.Slope, x, y)
            {
                FlipX = cx < 0,
                FlipY = cy > 0,
                GroupIds = Groups(o),
                Layer = Math.Max(0, Math.Min(LevelSerializer.MaxLayer, (int)F(o, 20, 0f))),
            };
            float us = (float)Math.Sqrt(sx * sy);
            if (Math.Abs(us - 1f) > 0.01f) ob.Scale = Clamp(us, 0.1f, LevelSerializer.MaxScale);
            output.Add(ob);
        }

        // ------------------------------------------------------------------ Trigger

        /// <summary>Group đích của trigger GD (khóa 51).</summary>
        static double Target(Dictionary<int, string> o) => (int)F(o, 51, 0f);

        /// <summary>Easing (khóa 30: 0 không, 1 in-out, 2 in, 3 out) và rate (khóa 85) của GD → tham số easing, rate.</summary>
        static void Ease(Dictionary<string, object> p, Dictionary<int, string> o, GdImportReport report, string what)
        {
            int e = (int)F(o, 30, 0f);
            p["easing"] = e == 0 ? "linear" : e == 2 ? "easeIn" : e == 3 ? "easeOut" : "inOut";
            if (e > 3) report.Approx("easing " + what + " khác in-out/in/out (đổi thành in-out)");
            if (e != 0 && o.ContainsKey(85)) p["rate"] = (double)Clamp(F(o, 85, 2f), 0.1f, 20f);
        }

        /// <summary>Trigger GD → trigger của game. Trả false nếu id không phải trigger đã hỗ trợ.</summary>
        static bool TryTrigger(int id, Dictionary<int, string> o, float x, Func<ObjectType, LevelObject> make, GdImportReport report, Context ctx)
        {
            LevelObject t;
            bool positional = true; // false: chạy theo sự kiện (chạm, va chạm, chết, đếm), không theo vị trí x
            switch (id)
            {
                case 901: // Move
                    if (B(o, 100) && (int)F(o, 71, 0f) <= 0) { report.Skip("trigger Move tới group đích thiếu group đích"); return true; }
                    t = make(ObjectType.TriggerMove);
                    t.Params = new Dictionary<string, object>
                    {
                        { "target", Target(o) },
                        { "dx", (double)(F(o, 28, 0f) / Unit) },
                        { "dy", (double)(F(o, 29, 0f) / Unit) },
                        { "duration", (double)F(o, 10, 0.5f) },
                    };
                    if (B(o, 100)) // Move to target: group tâm (395) dời tới object của group đích (71)
                    {
                        t.Params["dest"] = (double)(int)F(o, 71, 0f);
                        int center = (int)F(o, 395, 0f);
                        if (center > 0) t.Params["center"] = (double)center;
                        int axis = (int)F(o, 101, 0f);
                        if (axis == 1) t.Params["destAxis"] = "x";
                        else if (axis == 2) t.Params["destAxis"] = "y";
                        report.Approx("trigger Move tới group đích (vị trí đích tính một lần lúc kích hoạt)");
                    }
                    if (B(o, 58)) t.Params["lockX"] = true; // khóa theo người chơi
                    if (B(o, 59)) t.Params["lockY"] = true;
                    Ease(t.Params, o, report, "Move");
                    break;
                case 1049: // Toggle
                    t = make(ObjectType.TriggerToggle);
                    t.Params = new Dictionary<string, object> { { "target", Target(o) }, { "on", B(o, 56) } };
                    break;
                case 1268: // Spawn
                    t = make(ObjectType.TriggerSpawn);
                    t.Params = new Dictionary<string, object> { { "target", Target(o) }, { "delay", (double)F(o, 63, 0f) } };
                    break;
                case 1616: // Stop
                    t = make(ObjectType.TriggerStop);
                    t.Params = new Dictionary<string, object> { { "target", Target(o) } };
                    // Chế độ (khóa 580 theo bộ nhớ, chưa đối chiếu): 0 dừng, 1 tạm dừng, 2 tiếp tục.
                    int stopMode = (int)F(o, 580, 0f);
                    if (stopMode == 1) t.Params["mode"] = "pause";
                    else if (stopMode == 2) t.Params["mode"] = "resume";
                    break;
                case 1811: // Instant Count: như Count nhưng kiểm tra một lần khi icon đi qua x
                    t = make(ObjectType.TriggerCount);
                    t.Params = new Dictionary<string, object>
                    {
                        { "item", (double)(int)Clamp(F(o, 80, 1f), 1f, ParamSchema.MaxItemId) },
                        { "target", Target(o) },
                        { "count", (double)(int)Clamp(F(o, 77, 1f), 1f, ParamSchema.MaxItemId) },
                        { "activate", B(o, 56) },
                        { "instant", true },
                    };
                    break;
                case 3609: // Instant Collision
                    t = make(ObjectType.TriggerCollision);
                    t.Params = new Dictionary<string, object>
                    {
                        { "blockA", (double)(int)Clamp(F(o, 80, 0f), 0f, ParamSchema.MaxBlockId) },
                        { "blockB", (double)(int)Clamp(F(o, 95, 0f), 0f, ParamSchema.MaxBlockId) },
                        { "target", Target(o) }, { "mode", "toggle" }, { "on", B(o, 56) }, { "instant", true },
                    };
                    if (B(o, 93)) t.Params["onExit"] = true;
                    break;
                case 1932: // Player Control: game chỉ có dừng nhảy và dừng chạy ngang, các cờ khác của GD (xoay, trượt) bị bỏ
                    report.Approx("trigger Player Control (dừng nhảy mặc định, bỏ cờ xoay và trượt)");
                    t = make(ObjectType.TriggerPlayerControl);
                    t.Params = new Dictionary<string, object> { { "stopJump", true }, { "stopMove", false } };
                    break;
                case 2066: // Gravity: hệ số = khóa 148 (theo bộ nhớ, chưa đối chiếu)
                    t = make(ObjectType.TriggerGravity);
                    t.Params = new Dictionary<string, object>
                    {
                        { "factor", (double)Clamp(F(o, 148, 1f), LevelBaker.MinScaleFactor, LevelBaker.MaxScaleFactor) },
                    };
                    break;
                case 1935: // Time Warp: hệ số = khóa 120 (theo bộ nhớ, chưa đối chiếu)
                    t = make(ObjectType.TriggerTimeWarp);
                    t.Params = new Dictionary<string, object>
                    {
                        { "factor", (double)Clamp(F(o, 120, 1f), LevelBaker.MinScaleFactor, LevelBaker.MaxScaleFactor) },
                    };
                    break;
                case 1817: // Pickup trigger: cộng giá trị (khóa 77) vào item (khóa 80), như Item Edit phép cộng
                case 3619: // Item Edit: game chỉ đọc item, giá trị và coi phép toán là cộng (chưa đọc khóa phép toán của GD)
                    if (id == 3619) report.Approx("trigger Item Edit (chỉ phép cộng)");
                    t = make(ObjectType.TriggerItemEdit);
                    t.Params = new Dictionary<string, object>
                    {
                        { "item", (double)(int)Clamp(F(o, 80, 1f), 1f, ParamSchema.MaxItemId) },
                        { "op", "add" },
                        { "value", (double)(int)Clamp(F(o, 77, 1f), -LevelBaker.MaxItemValue, LevelBaker.MaxItemValue) },
                    };
                    break;
                case 3620: // Item Compare: vế trái = khóa 80, vế phải = khóa 95 (item) hoặc khóa 77 (hằng số), đích đúng = 51, sai = 71
                    report.Approx("trigger Item Compare (so sánh >= mặc định)");
                    t = make(ObjectType.TriggerItemCompare);
                    t.Params = new Dictionary<string, object>
                    {
                        { "item", (double)(int)Clamp(F(o, 80, 1f), 1f, ParamSchema.MaxItemId) },
                        { "op", "ge" },
                        { "itemB", (double)(int)Clamp(F(o, 95, 0f), 0f, ParamSchema.MaxItemId) },
                        { "value", (double)(int)Clamp(F(o, 77, 1f), -LevelBaker.MaxItemValue, LevelBaker.MaxItemValue) },
                        { "target1", Target(o) }, { "target2", (double)(int)F(o, 71, 0f) },
                    };
                    break;
                case 3641: // Persistent Item: item = khóa 80
                    t = make(ObjectType.TriggerItemPersistent);
                    t.Params = new Dictionary<string, object>
                    {
                        { "item", (double)(int)Clamp(F(o, 80, 1f), 1f, ParamSchema.MaxItemId) }, { "persistent", true },
                    };
                    break;
                case 3618: // Reset Group
                    t = make(ObjectType.TriggerResetGroup);
                    t.Params = new Dictionary<string, object> { { "target", Target(o) } };
                    break;
                case 1814: // Follow Player Y: group đích theo độ dời dọc của icon (hệ số 1), thời gian = khóa 10
                    report.Approx("trigger Follow Player Y (theo độ dời dọc của icon, bỏ tốc độ và độ trễ)");
                    t = make(ObjectType.TriggerFollowPlayerY);
                    t.Params = new Dictionary<string, object>
                    {
                        { "target", Target(o) }, { "yMod", 1.0 }, { "duration", (double)F(o, 10, 0f) },
                    };
                    break;
                case 1346: // Rotate: góc = khóa 68 + 360 × số vòng (khóa 69), tâm quay = khóa 71, khóa 70 = không tự xoay
                {
                    t = make(ObjectType.TriggerRotate);
                    float deg = F(o, 68, 0f) + 360f * F(o, 69, 0f);
                    t.Params = new Dictionary<string, object>
                    {
                        { "target", Target(o) },
                        { "degrees", (double)Clamp(deg, -LevelBaker.MaxRotateDegrees, LevelBaker.MaxRotateDegrees) },
                        { "duration", (double)F(o, 10, 0.5f) },
                    };
                    Ease(t.Params, o, report, "Rotate");
                    int center = (int)F(o, 71, 0f);
                    if (center > 0) t.Params["center"] = (double)center;
                    if (B(o, 70)) t.Params["lockRot"] = true;
                    break;
                }
                case 2067: // Scale: game chỉ có một hệ số, lấy trung bình nhân của X (khóa 150) và Y (khóa 151)
                {
                    t = make(ObjectType.TriggerScale);
                    float fx = F(o, 150, 1f), fy = F(o, 151, 1f);
                    if (Math.Abs(fx - fy) > 0.01f) report.Approx("trigger Scale hệ số X khác Y (lấy trung bình nhân)");
                    t.Params = new Dictionary<string, object>
                    {
                        { "target", Target(o) },
                        { "factor", (double)Clamp((float)Math.Sqrt(Math.Max(0f, fx) * Math.Max(0f, fy)), LevelBaker.MinScaleFactor, LevelBaker.MaxScaleFactor) },
                        { "duration", (double)F(o, 10, 0.5f) },
                    };
                    Ease(t.Params, o, report, "Scale");
                    int center = (int)F(o, 71, 0f);
                    if (center > 0) t.Params["center"] = (double)center;
                    break;
                }
                case 1347: // Follow: group được theo = khóa 71, hệ số X/Y = khóa 72/73
                    t = make(ObjectType.TriggerFollow);
                    t.Params = new Dictionary<string, object>
                    {
                        { "target", Target(o) },
                        { "follow", (double)(int)F(o, 71, 0f) },
                        { "xMod", (double)Clamp(F(o, 72, 1f), -10f, 10f) },
                        { "yMod", (double)Clamp(F(o, 73, 1f), -10f, 10f) },
                        { "duration", (double)F(o, 10, 0f) },
                    };
                    break;
                // Khóa của Area Move / Area Rotate / Advanced Follow dưới đây lấy theo bộ nhớ, CHƯA đối chiếu với file thật:
                // dùng lại khóa của Move / Rotate / Follow, bỏ tầm ảnh hưởng và các tùy chọn riêng (nhập vào là "mọi nơi").
                case 3006: // Area Move: vận tốc = khóa 28/29 (px/s)
                    report.Approx("trigger Area Move (vận tốc theo khóa của Move, bỏ tầm ảnh hưởng và hiệu ứng theo khoảng cách)");
                    t = make(ObjectType.TriggerAreaMove);
                    t.Params = new Dictionary<string, object>
                    {
                        { "target", Target(o) },
                        { "dx", (double)Clamp(F(o, 28, 0f) / Unit, -LevelBaker.MaxMotionSpeed, LevelBaker.MaxMotionSpeed) },
                        { "dy", (double)Clamp(F(o, 29, 0f) / Unit, -LevelBaker.MaxMotionSpeed, LevelBaker.MaxMotionSpeed) },
                        { "duration", (double)F(o, 10, 0f) },
                    };
                    break;
                case 3007: // Area Rotate: tốc độ = khóa 68 (độ/s), tâm = khóa 71
                {
                    report.Approx("trigger Area Rotate (tốc độ theo khóa của Rotate, bỏ tầm ảnh hưởng và hiệu ứng theo khoảng cách)");
                    t = make(ObjectType.TriggerAreaRotate);
                    t.Params = new Dictionary<string, object>
                    {
                        { "target", Target(o) },
                        { "speed", (double)Clamp(F(o, 68, 0f), -LevelBaker.MaxMotionSpeed, LevelBaker.MaxMotionSpeed) },
                        { "duration", (double)F(o, 10, 0f) },
                    };
                    int center = (int)F(o, 71, 0f);
                    if (center > 0) t.Params["center"] = (double)center;
                    if (B(o, 70)) t.Params["lockRot"] = true;
                    break;
                }
                case 3016: // Advanced Follow: group được đuổi = khóa 71, tốc độ = khóa 72 (block/s)
                    report.Approx("trigger Advanced Follow (chỉ đuổi theo tốc độ tối đa, bỏ gia tốc, độ trễ và các chế độ riêng)");
                    t = make(ObjectType.TriggerAdvancedFollow);
                    t.Params = new Dictionary<string, object>
                    {
                        { "target", Target(o) },
                        { "follow", (double)(int)F(o, 71, 0f) },
                        { "speed", (double)Clamp(F(o, 72, 8f), 0f, LevelBaker.MaxMotionSpeed) },
                        { "duration", (double)F(o, 10, 0f) },
                    };
                    break;
                case 3033: // Keyframe: GD lấy đường đi từ các object keyframe (3032) trong group; game nhập điểm bằng tay
                    report.Skip("trigger Keyframe (đường đi nằm ở các object keyframe, hãy tạo lại bằng trigger Keyframe của game)");
                    return true;
                case 1520: // Shake: biên độ = khóa 75, chu kỳ = khóa 84
                    t = make(ObjectType.TriggerShake);
                    t.Params = new Dictionary<string, object>
                    {
                        { "strength", (double)Clamp(F(o, 75, 1f), 0f, LevelBaker.MaxShakeStrength) },
                        { "interval", (double)Clamp(F(o, 84, 0f), 0f, 5f) },
                        { "duration", (double)F(o, 10, 0.5f) },
                    };
                    break;
                case 1595: // Touch: khóa 81 = thả nút thì đảo lại, 82 = chỉ khi dual
                    positional = false;
                    t = make(ObjectType.TriggerTouch);
                    t.Params = new Dictionary<string, object> { { "target", Target(o) }, { "mode", "toggle" }, { "on", B(o, 56) } };
                    if (B(o, 81)) t.Params["holdMode"] = true;
                    if (B(o, 82)) t.Params["dualMode"] = true;
                    break;
                case 1815: // Collision: khối A = khóa 80, khối B = khóa 95, kích hoạt khi thôi chạm = khóa 93
                    positional = false;
                    t = make(ObjectType.TriggerCollision);
                    t.Params = new Dictionary<string, object>
                    {
                        { "blockA", (double)(int)Clamp(F(o, 80, 0f), 0f, ParamSchema.MaxBlockId) },
                        { "blockB", (double)(int)Clamp(F(o, 95, 0f), 0f, ParamSchema.MaxBlockId) },
                        { "target", Target(o) }, { "mode", "toggle" }, { "on", B(o, 56) },
                    };
                    if (B(o, 93)) t.Params["onExit"] = true;
                    break;
                case 1611: // Count: item = khóa 80, số cần đạt = khóa 77
                    positional = false;
                    t = make(ObjectType.TriggerCount);
                    t.Params = new Dictionary<string, object>
                    {
                        { "item", (double)(int)Clamp(F(o, 80, 1f), 1f, ParamSchema.MaxItemId) },
                        { "target", Target(o) },
                        { "count", (double)(int)Clamp(F(o, 77, 1f), 1f, ParamSchema.MaxItemId) },
                        { "activate", B(o, 56) },
                    };
                    break;
                case 1812: // On Death
                    positional = false;
                    t = make(ObjectType.TriggerOnDeath);
                    t.Params = new Dictionary<string, object> { { "target", Target(o) }, { "mode", "toggle" }, { "on", B(o, 56) } };
                    break;
                case 1912: // Random: xác suất = khóa 10 (≤ 1 coi là tỉ lệ), group khi trúng = khóa 51, khi trượt = khóa 71
                {
                    float chance = F(o, 10, 50f);
                    if (chance <= 1f) chance *= 100f;
                    t = make(ObjectType.TriggerRandom);
                    t.Params = new Dictionary<string, object>
                    {
                        { "chance", (double)Clamp(chance, 0f, 100f) },
                        { "target1", Target(o) },
                        { "target2", (double)(int)F(o, 71, 0f) },
                    };
                    break;
                }
                case 3614: // Time: mã timer = khóa 80, giờ bắt đầu = 467, hệ số tốc độ = 469, giờ dừng = 473 (bật bằng khóa 474)
                    report.Approx("trigger Time (bỏ cờ bỏ qua Time Warp)");
                    t = make(ObjectType.TriggerTime);
                    t.Params = new Dictionary<string, object>
                    {
                        { "timer", (double)(int)Clamp(F(o, 80, 1f), 1f, ParamSchema.MaxItemId) },
                        { "start", (double)Clamp(F(o, 467, 0f), 0f, LevelBaker.MaxTimerSeconds) },
                        { "mult", (double)Clamp(F(o, 469, 1f), 0.1f, 10f) },
                        { "stop", B(o, 474) ? (double)Clamp(F(o, 473, 0f), 0f, LevelBaker.MaxTimerSeconds) : 0.0 },
                    };
                    break;
                case 3615: // Time Event: mã timer = khóa 80, giờ chạy = 473, group đích = 51
                    positional = false;
                    t = make(ObjectType.TriggerTimeEvent);
                    t.Params = new Dictionary<string, object>
                    {
                        { "timer", (double)(int)Clamp(F(o, 80, 1f), 1f, ParamSchema.MaxItemId) },
                        { "time", (double)Clamp(F(o, 473, 0f), 0f, LevelBaker.MaxTimerSeconds) },
                        { "target", Target(o) }, { "activate", B(o, 56) },
                    };
                    break;
                case 3617: // Time Control: mã timer = khóa 80, khóa 472 = dừng (bật) hay chạy tiếp (tắt)
                    t = make(ObjectType.TriggerTimeControl);
                    t.Params = new Dictionary<string, object>
                    {
                        { "timer", (double)(int)Clamp(F(o, 80, 1f), 1f, ParamSchema.MaxItemId) },
                        { "pause", B(o, 472) },
                    };
                    break;
                case 3607: // Sequence: danh sách "group.số lần" ở khóa 436, kiểu hết dãy ở khóa 437 (0 dừng, 1 lặp, 2 giữ cuối)
                {
                    report.Approx("trigger Sequence (bỏ số lần lặp của từng bước)");
                    var steps = Pairs(o, 436, 1f);
                    t = make(ObjectType.TriggerSequence);
                    t.Params = new Dictionary<string, object>
                    {
                        { "mode", LevelBaker.SequenceModes[Math.Max(0, Math.Min(LevelBaker.SequenceModes.Length - 1, (int)F(o, 437, 0f)))] },
                    };
                    for (int k = 0; k < steps.Count; k++) t.Params["g" + (k + 1)] = (double)steps[k].Key;
                    break;
                }
                case 2068: // Advanced Random: danh sách "group.trọng số" ở khóa 152
                {
                    var picks = Pairs(o, 152, 1f);
                    t = make(ObjectType.TriggerAdvancedRandom);
                    t.Params = new Dictionary<string, object>();
                    for (int k = 0; k < picks.Count; k++)
                    {
                        t.Params["g" + (k + 1)] = (double)picks[k].Key;
                        t.Params["w" + (k + 1)] = (double)Clamp(picks[k].Value, 0f, LevelBaker.MaxRandomWeight);
                    }
                    break;
                }
                case 1007: // Alpha
                    t = make(ObjectType.TriggerAlpha);
                    t.Params = new Dictionary<string, object>
                    {
                        { "target", Target(o) },
                        { "opacity", (double)Clamp(F(o, 35, 1f), 0f, 1f) },
                        { "duration", (double)F(o, 10, 0.5f) },
                    };
                    break;
                case 899: case 29: case 30: // Color
                {
                    int ch = id == 29 ? 1000 : id == 30 ? 1001 : (int)F(o, 23, 1f);
                    string channel = ChannelParam(ch, ctx);
                    if (channel == null) { report.Skip("trigger Color cho kênh đen/trắng cố định"); return true; }
                    t = make(ObjectType.TriggerColor);
                    t.Params = new Dictionary<string, object> { { "channel", channel }, { "color", Hex(o) }, { "duration", (double)F(o, 10, 0.5f) } };
                    break;
                }
                case 1006: // Pulse
                {
                    bool groupMode = F(o, 52, 0f) == 1f; // 1 = nhịp sáng lên group, 0 = lên kênh màu
                    string channel = groupMode ? null : ChannelParam((int)F(o, 51, 0f), ctx);
                    if (!groupMode && channel == null) { report.Skip("trigger Pulse cho kênh đen/trắng cố định"); return true; }
                    t = make(ObjectType.TriggerPulse);
                    t.Params = new Dictionary<string, object>
                    {
                        { "color", Hex(o) },
                        { "fadeIn", (double)F(o, 45, 0f) }, { "hold", (double)F(o, 46, 0f) }, { "fadeOut", (double)F(o, 47, 0f) },
                    };
                    if (groupMode) t.Params["group"] = (double)Target(o);
                    else t.Params["channel"] = channel;
                    break;
                }
                case 1913: // Camera Zoom: zoom GD > 1 là phóng to; game nhân độ rộng khung nhìn.
                {
                    float z = F(o, 371, 1f);
                    t = make(ObjectType.TriggerCamera);
                    t.Params = new Dictionary<string, object>
                    {
                        { "zoom", (double)Clamp(z > 0f ? 1f / z : 1f, 0.4f, 3f) }, { "duration", (double)F(o, 10, 0.5f) },
                    };
                    break;
                }
                case 1916: // Camera Offset: lệch khung nhìn theo px GD (khóa 28/29, thiếu = 0).
                    t = make(ObjectType.TriggerCameraOffset);
                    t.Params = new Dictionary<string, object>
                    {
                        { "offsetX", (double)(F(o, 28, 0f) / Unit) }, { "offsetY", (double)(F(o, 29, 0f) / Unit) },
                        { "duration", (double)F(o, 10, 0.5f) },
                    };
                    break;
                case 1914: // Camera Static: khóa 110 = thoát static (bám người chơi lại); 71 = group đích; 101 = 1 chỉ X, 2 chỉ Y.
                {
                    float axis = F(o, 101, 0f);
                    if (B(o, 110))
                    {
                        t = make(ObjectType.TriggerCameraFollow);
                        t.Params = new Dictionary<string, object> { { "duration", (double)F(o, 10, 0.5f) } };
                        break;
                    }
                    t = make(ObjectType.TriggerCameraStatic);
                    t.Params = new Dictionary<string, object>
                    {
                        { "target", (double)(int)F(o, 71, 0f) }, { "duration", (double)F(o, 10, 0.5f) },
                        { "follow", B(o, 212) }, { "xOnly", axis == 1f }, { "yOnly", axis == 2f },
                    };
                    break;
                }
                case 3600: // End: kết thúc level ngay khi chạm tới x của trigger
                    t = make(ObjectType.TriggerEnd);
                    t.Params = new Dictionary<string, object> { { "delay", 0.0 } };
                    break;
                case 1612: case 1613: // Hide / Show Player
                    t = make(ObjectType.TriggerPlayerVisible);
                    t.Params = new Dictionary<string, object> { { "on", id == 1613 } };
                    break;
                case 32: case 33: // Enable / Disable Trail
                    t = make(ObjectType.TriggerPlayerTrail);
                    t.Params = new Dictionary<string, object> { { "on", id == 32 } };
                    break;
                case 1917: // Reverse: đảo hướng chạy như portal đảo chiều
                    t = make(ObjectType.TriggerReverse);
                    t.Params = new Dictionary<string, object>();
                    break;
                case 3022: // Teleport: game chỉ dịch Y tới group đích (dịch X làm sai thứ tự trigger theo x)
                    report.Approx("trigger Teleport chỉ dịch Y tới group đích");
                    t = make(ObjectType.TriggerTeleport);
                    t.Params = new Dictionary<string, object> { { "target", Target(o) } };
                    break;
                default:
                    return false;
            }
            t.Rot = 0f;
            t.FlipX = t.FlipY = false;
            // Trigger theo sự kiện (chạm, va chạm, chết, đếm) không có spawnOnly / kích hoạt theo vị trí.
            bool touch = positional && !B(o, 62) && B(o, 11);
            // Trigger chỉ dùng x; GD hay giấu trigger dưới sàn, đưa lên cho dễ thấy trong editor.
            // Trigger kích hoạt khi chạm thì giữ nguyên y: vị trí là chỗ người chơi phải chạm vào.
            if (!touch && t.Y < 0.5f) t.Y = 0.5f;
            if (positional && B(o, 62)) t.Params["spawnOnly"] = true;
            if (touch) t.Params["touch"] = true;
            return true;
        }

        /// <summary>Tên kênh màu của game cho kênh GD (null: đen/trắng cố định, game không có). Đánh dấu kênh để ghi màu gốc.</summary>
        static string ChannelParam(int gdChannel, Context ctx)
        {
            int g = GameChannel(gdChannel);
            if (g == 0) return null;
            ctx.UsedChannels.Add(g);
            return ColorChannel.NameOf(g);
        }

        // ------------------------------------------------------------------ Object tiện ích (xu, toggle orb, collision block, item)

        /// <summary>Object GD không đi qua bảng hitbox: xu, toggle orb, collision block, item.</summary>
        static bool TryUtility(int id, Dictionary<int, string> o, float scale, Func<ObjectType, LevelObject> make, GdImportReport report)
        {
            LevelObject ob;
            switch (id)
            {
                case 142: // Xu bí mật (bảng GD là hộp 40×40 px, không dùng cho xu của game: xu game tròn bán kính 0.5)
                    ob = make(ObjectType.Coin);
                    break;
                case 1329: // Xu người dùng
                    ob = make(ObjectType.CoinUser);
                    break;
                case 1594: // Toggle orb: group đích = khóa 51, bật = khóa 56, multi = khóa 99
                    ob = make(ObjectType.OrbToggle);
                    ob.Params = new Dictionary<string, object> { { "target", Target(o) }, { "mode", "toggle" }, { "on", B(o, 56) } };
                    if (B(o, 99)) ob.Params["multi"] = true;
                    break;
                case 3027: // Orb teleport: group đích = khóa 51, multi = khóa 99, reverse = khóa 117
                    ob = make(ObjectType.OrbTeleport);
                    ob.Params = new Dictionary<string, object> { { "target", Target(o) } };
                    if (B(o, 99)) ob.Params["multi"] = true;
                    if (B(o, 117)) ob.Params["reverse"] = true;
                    break;
                case 2069: // Force block (vuông) và Force circle: chưa đọc tham số lực của GD, dùng lực mặc định
                case 3645:
                    report.Approx("khối lực (dùng lực mặc định)");
                    ob = make(id == 2069 ? ObjectType.ForceBlock : ObjectType.ForceCircle);
                    break;
                case 3610: // Damage block (vuông) và Damage circle
                case 3611:
                    ob = make(id == 3610 ? ObjectType.DamageBlock : ObjectType.DamageCircle);
                    break;
                case 3643: // Khối Toggle khi chạm: group đích = khóa 51, bật = khóa 56, multi = khóa 99
                    ob = make(ObjectType.ToggleBlock);
                    ob.Params = new Dictionary<string, object> { { "target", Target(o) }, { "mode", "toggle" }, { "on", B(o, 56) } };
                    if (B(o, 99)) ob.Params["multi"] = true;
                    break;
                case 1816: // Collision block
                case 3640: // Collision state block: cùng công dụng, đo va chạm theo mã khối
                    ob = make(ObjectType.CollisionBlock);
                    ob.Params = new Dictionary<string, object> { { "blockId", (double)(int)Clamp(F(o, 80, 1f), 1f, ParamSchema.MaxBlockId) } };
                    break;
                case 1614: // Item (Pickup)
                case 1275: // Chìa khóa, tim, bình thuốc, đầu lâu, đồng hồ: cùng công dụng với Item, cùng khóa 80 (item) và 77 (amount)
                case 1587:
                case 1589:
                case 1598:
                case 3601:
                    ob = make(ObjectType.ItemPickup);
                    ob.Params = new Dictionary<string, object> { { "item", (double)(int)Clamp(F(o, 80, 1f), 1f, ParamSchema.MaxItemId) } };
                    if (F(o, 77, 1f) != 1f) ob.Params["amount"] = (double)(int)Clamp(F(o, 77, 1f), 1f, ParamSchema.MaxItemId);
                    break;
                default:
                    return false;
            }
            if (Math.Abs(scale - 1f) > 0.01f) ob.Scale = Clamp(scale, 0.1f, LevelSerializer.MaxScale);
            return true;
        }

        // ------------------------------------------------------------------ Tiện ích

        static int[] Groups(Dictionary<int, string> o)
        {
            if (!o.TryGetValue(57, out var g) || g.Length == 0) return Array.Empty<int>();
            var list = new List<int>();
            foreach (var p in g.Split('.'))
                if (int.TryParse(p, NumberStyles.Integer, Inv, out int id) && id >= 1 && id <= ParamSchema.MaxGroupId && !list.Contains(id))
                    list.Add(id);
            return list.ToArray();
        }

        static void SetBox(LevelObject ob, float w, float h, float x, float y)
        {
            Param(ob, LevelBaker.HitboxWidthParam, Round(w));
            Param(ob, LevelBaker.HitboxHeightParam, Round(h));
            if (Math.Abs(x) > 0.0001f) Param(ob, LevelBaker.HitboxOffsetXParam, Round(x));
            if (Math.Abs(y) > 0.0001f) Param(ob, LevelBaker.HitboxOffsetYParam, Round(y));
        }

        static double Round(float v) => Math.Round(v, 4);

        static void Param(LevelObject ob, string key, object value)
        {
            if (ob.Params == null) ob.Params = new Dictionary<string, object>();
            ob.Params[key] = value is double d ? Math.Round(d, 4) : value;
        }

        static float Norm(float deg)
        {
            float r = deg % 360f;
            if (r < 0f) r += 360f;
            return Math.Abs(r) < 0.0001f || Math.Abs(r - 360f) < 0.0001f ? 0f : r;
        }

        static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
    }
}
