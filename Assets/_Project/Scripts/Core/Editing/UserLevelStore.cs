using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DashClone.Core
{
    /// <summary>Một dòng trong danh sách "Level của tôi".</summary>
    public sealed class UserLevelEntry
    {
        public string Id = "";
        public string Name = "";
        public string Author = "";
        public long ModifiedUtc;
        public int ObjectCount;
        public bool Verified;
        public int BestPercent;
    }

    /// <summary>
    /// Kho level người dùng trên đĩa: <c>{root}/{guid}.json</c>, <c>.replay.json</c>, <c>.music.*</c>, <c>.autosave.json</c>
    /// và <c>index.json</c>. Tên file luôn là GUID do game sinh. Không phụ thuộc UnityEngine.
    /// </summary>
    public sealed class UserLevelStore
    {
        public const int MaxFileBytes = 5 * 1024 * 1024;
        public const int MaxNameLength = 40;
        public static readonly string[] MusicExtensions = { "ogg", "mp3", "wav" };

        readonly string _root;
        readonly Func<long> _clock;
        List<UserLevelEntry> _index;

        public string Root => _root;

        public UserLevelStore(string root, Func<long> clockUtcSeconds = null)
        {
            _root = root;
            _clock = clockUtcSeconds ?? (() => DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            Directory.CreateDirectory(_root);
        }

        // ------------------------------------------------------------ Định danh và đường dẫn

        public static string NewId() => Guid.NewGuid().ToString("N");

        public static bool IsValidId(string id)
        {
            if (id == null || id.Length != 32) return false;
            foreach (char c in id)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }

        public static string Sanitize(string name, string fallback = "Level")
        {
            if (string.IsNullOrEmpty(name)) return fallback;
            var sb = new StringBuilder(Math.Min(name.Length, MaxNameLength));
            foreach (char c in name)
            {
                if (char.IsControl(c)) continue;
                sb.Append(c);
                if (sb.Length >= MaxNameLength) break;
            }
            string s = sb.ToString().Trim();
            return s.Length == 0 ? fallback : s;
        }

        string Path(string id, string suffix)
        {
            if (!IsValidId(id)) throw new ArgumentException("Id level không hợp lệ", nameof(id));
            return System.IO.Path.Combine(_root, id + suffix);
        }

        public string LevelPath(string id) => Path(id, ".json");
        string ReplayPath(string id) => Path(id, ".replay.json");
        string AutosavePath(string id) => Path(id, ".autosave.json");
        string IndexPath => System.IO.Path.Combine(_root, "index.json");

        public string MusicPath(string id, string ext)
        {
            if (Array.IndexOf(MusicExtensions, ext) < 0) throw new ArgumentException("Định dạng nhạc không hỗ trợ", nameof(ext));
            return Path(id, ".music." + ext);
        }

        /// <summary>Đường dẫn file nhạc của level, hoặc null nếu không có.</summary>
        public string FindMusic(string id)
        {
            foreach (var ext in MusicExtensions)
            {
                string p = MusicPath(id, ext);
                if (File.Exists(p)) return p;
            }
            return null;
        }

        // ------------------------------------------------------------ Ghi an toàn

        public static void WriteAtomic(string path, byte[] data)
        {
            string tmp = path + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(data, 0, data.Length);
                fs.Flush(true);
            }
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }

        static void WriteAtomic(string path, string text) => WriteAtomic(path, new UTF8Encoding(false).GetBytes(text));

        static string ReadText(string path)
        {
            if (new FileInfo(path).Length > MaxFileBytes)
                throw new InvalidDataException("File level quá lớn (tối đa 5 MB)");
            return File.ReadAllText(path, Encoding.UTF8);
        }

        // ------------------------------------------------------------ Danh sách

        /// <summary>Danh sách level, mới sửa nhất trước.</summary>
        public IReadOnlyList<UserLevelEntry> List()
        {
            EnsureIndex();
            var result = new List<UserLevelEntry>(_index);
            result.Sort((a, b) => b.ModifiedUtc.CompareTo(a.ModifiedUtc));
            return result;
        }

        public UserLevelEntry Find(string id)
        {
            EnsureIndex();
            return _index.Find(e => e.Id == id);
        }

        void EnsureIndex()
        {
            if (_index == null) _index = ReadIndex();
            bool changed = false;
            _index.RemoveAll(e => { bool gone = !IsValidId(e.Id) || !File.Exists(LevelPath(e.Id)); changed |= gone; return gone; });
            var known = new HashSet<string>();
            foreach (var e in _index) known.Add(e.Id);
            foreach (var file in Directory.GetFiles(_root, "*.json"))
            {
                string name = System.IO.Path.GetFileName(file);
                if (name.Length != 37 || name.EndsWith(".replay.json") || name.EndsWith(".autosave.json")) continue;
                string id = name.Substring(0, 32);
                if (!IsValidId(id) || known.Contains(id)) continue;
                try
                {
                    var level = LevelSerializer.FromJson(ReadText(file));
                    _index.Add(MakeEntry(id, level, File.GetLastWriteTimeUtc(file)));
                    changed = true;
                }
                catch (Exception) { /* file hỏng: bỏ qua, không xóa */ }
            }
            if (changed) WriteIndex();
        }

        static UserLevelEntry MakeEntry(string id, LevelData level, DateTime fallbackTime)
        {
            long modified = level.ModifiedUtc != 0 ? level.ModifiedUtc : new DateTimeOffset(fallbackTime, TimeSpan.Zero).ToUnixTimeSeconds();
            return new UserLevelEntry
            {
                Id = id, Name = Sanitize(level.Name), Author = level.Author ?? "",
                ModifiedUtc = modified, ObjectCount = level.Objects.Count,
            };
        }

        List<UserLevelEntry> ReadIndex()
        {
            var list = new List<UserLevelEntry>();
            try
            {
                if (!File.Exists(IndexPath)) return list;
                if (!(MiniJson.Parse(ReadText(IndexPath)) is Dictionary<string, object> root)) return list;
                if (!(root.TryGetValue("levels", out var raw) && raw is List<object> items)) return list;
                foreach (var item in items)
                {
                    if (!(item is Dictionary<string, object> d)) continue;
                    var e = new UserLevelEntry
                    {
                        Id = Str(d, "id"), Name = Str(d, "name"), Author = Str(d, "author"),
                        ModifiedUtc = (long)Num(d, "modifiedUtc"), ObjectCount = (int)Num(d, "objects"),
                        Verified = d.TryGetValue("verified", out var v) && v is bool b && b,
                        BestPercent = (int)Num(d, "best"),
                    };
                    if (IsValidId(e.Id)) list.Add(e);
                }
            }
            catch (Exception) { list.Clear(); }
            return list;
        }

        static string Str(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is string s ? s : "";
        static double Num(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is double n ? n : 0;

        void WriteIndex()
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"version\": 1,\n  \"levels\": [\n");
            for (int i = 0; i < _index.Count; i++)
            {
                var e = _index[i];
                sb.Append("    {\"id\": "); MiniJson.WriteString(sb, e.Id);
                sb.Append(", \"name\": "); MiniJson.WriteString(sb, e.Name);
                sb.Append(", \"author\": "); MiniJson.WriteString(sb, e.Author);
                sb.Append(", \"modifiedUtc\": "); MiniJson.WriteNumber(sb, e.ModifiedUtc);
                sb.Append(", \"objects\": "); MiniJson.WriteNumber(sb, e.ObjectCount);
                sb.Append(", \"verified\": ").Append(e.Verified ? "true" : "false");
                sb.Append(", \"best\": "); MiniJson.WriteNumber(sb, e.BestPercent);
                sb.Append(i + 1 < _index.Count ? "},\n" : "}\n");
            }
            sb.Append("  ]\n}\n");
            WriteAtomic(IndexPath, sb.ToString());
        }

        // ------------------------------------------------------------ Đọc, ghi, xóa

        /// <summary>Tạo level mới (đã có Id) và lưu ngay.</summary>
        public LevelData Create(string author)
        {
            var level = LevelEditModel.NewLevel();
            level.Author = Sanitize(author, "");
            Save(level);
            return level;
        }

        public LevelData Load(string id)
        {
            var level = LevelSerializer.FromJson(ReadText(LevelPath(id)));
            level.Id = id;
            return level;
        }

        /// <summary>Lưu level. Cấp Id nếu thiếu, cập nhật thời gian sửa và làm mất xác minh (nội dung đã đổi).</summary>
        public void Save(LevelData level)
        {
            EnsureIndex();
            long now = _clock();
            if (!IsValidId(level.Id)) level.Id = NewId();
            if (level.CreatedUtc == 0) level.CreatedUtc = now;
            level.ModifiedUtc = now;
            level.Name = Sanitize(level.Name);
            level.Author = Sanitize(level.Author, "");
            WriteAtomic(LevelPath(level.Id), LevelSerializer.ToJson(level));

            var entry = _index.Find(e => e.Id == level.Id);
            var fresh = MakeEntry(level.Id, level, DateTime.UtcNow);
            if (entry == null) _index.Add(fresh);
            else
            {
                entry.Name = fresh.Name; entry.Author = fresh.Author;
                entry.ModifiedUtc = fresh.ModifiedUtc; entry.ObjectCount = fresh.ObjectCount;
                entry.Verified = false;
            }
            DeleteIfExists(ReplayPath(level.Id));
            ClearAutosave(level.Id);
            WriteIndex();
        }

        public void Delete(string id)
        {
            EnsureIndex();
            DeleteIfExists(LevelPath(id));
            DeleteIfExists(ReplayPath(id));
            DeleteIfExists(AutosavePath(id));
            foreach (var ext in MusicExtensions) DeleteIfExists(MusicPath(id, ext));
            _index.RemoveAll(e => e.Id == id);
            WriteIndex();
        }

        /// <summary>Nhân bản level (kèm file nhạc). Bản sao có Id mới, chưa xác minh.</summary>
        public LevelData Duplicate(string id, string author = null)
        {
            var copy = Load(id);
            string music = FindMusic(id);
            copy.Id = NewId();
            copy.CreatedUtc = 0;
            copy.Name = Sanitize(copy.Name + " (bản sao)");
            if (author != null) copy.Author = Sanitize(author, "");
            if (music != null)
                File.Copy(music, MusicPath(copy.Id, System.IO.Path.GetExtension(music).Substring(1)), true);
            Save(copy);
            return copy;
        }

        static void DeleteIfExists(string path)
        {
            if (File.Exists(path)) File.Delete(path);
        }

        // ------------------------------------------------------------ Replay, xác minh, điểm cao

        public void SaveReplay(string id, string replayJson) => WriteAtomic(ReplayPath(id), replayJson);

        public string LoadReplay(string id) => File.Exists(ReplayPath(id)) ? ReadText(ReplayPath(id)) : null;

        public void SetVerified(string id, bool verified)
        {
            var e = Find(id);
            if (e == null || e.Verified == verified) return;
            e.Verified = verified;
            WriteIndex();
        }

        public void SetBestPercent(string id, int percent)
        {
            var e = Find(id);
            percent = Math.Max(0, Math.Min(100, percent));
            if (e == null || percent <= e.BestPercent) return;
            e.BestPercent = percent;
            WriteIndex();
        }

        // ------------------------------------------------------------ Autosave

        public void SaveAutosave(LevelData level)
        {
            if (!IsValidId(level.Id)) return;
            WriteAtomic(AutosavePath(level.Id), LevelSerializer.ToJson(level));
        }

        /// <summary>True nếu có autosave mới hơn bản đã lưu (lần trước thoát đột ngột).</summary>
        public bool HasNewerAutosave(string id)
        {
            string a = AutosavePath(id);
            return File.Exists(a) && (!File.Exists(LevelPath(id)) || File.GetLastWriteTimeUtc(a) > File.GetLastWriteTimeUtc(LevelPath(id)));
        }

        public LevelData LoadAutosave(string id)
        {
            var level = LevelSerializer.FromJson(ReadText(AutosavePath(id)));
            level.Id = id;
            return level;
        }

        public void ClearAutosave(string id) => DeleteIfExists(AutosavePath(id));
    }
}
