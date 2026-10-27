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
        /// <summary>Đã xác minh: có replay thắng cho đúng nội dung hiện tại (<see cref="VerifiedHash"/> = <see cref="Hash"/>).</summary>
        public bool Verified;
        public int BestPercent;
        /// <summary><see cref="LevelHash"/> của bản đã lưu.</summary>
        public string Hash = "";
        /// <summary>Băm của nội dung mà replay xác minh đã thắng; rỗng nếu chưa có.</summary>
        public string VerifiedHash = "";
        /// <summary>Id gốc (level nhập từ gói zip giữ Id của máy tạo ra nó, FDD 9.2); rỗng = chính Id.</summary>
        public string OriginId = "";
        /// <summary>Nhãn "Nhập từ ngoài".</summary>
        public bool Imported;

        public string EffectiveOrigin => string.IsNullOrEmpty(OriginId) ? Id : OriginId;
    }

    /// <summary>
    /// Kho level người dùng trên đĩa: <c>{root}/{guid}.json</c>, <c>.replay.json</c>, <c>.music.*</c>, <c>.autosave.json</c>
    /// và <c>index.json</c>. Tên file luôn là GUID do game sinh. Không phụ thuộc UnityEngine.
    /// Nhạc người chơi mới chèn nằm ở file tạm <c>{guid}.music-{băm}.{đuôi}</c> cho tới khi lưu level, để Undo còn quay về
    /// được nhạc cũ (FDD 9.3).
    /// </summary>
    public sealed class UserLevelStore
    {
        public const int MaxFileBytes = 32 * 1024 * 1024;
        public const int MaxNameLength = 40;
        public static readonly string[] MusicExtensions = { "ogg", "mp3", "wav" };

        readonly string _root;
        readonly Func<long> _clock;
        List<UserLevelEntry> _index;
        bool _cleaned;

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

        static bool IsHexHash(string h)
        {
            if (h == null || h.Length != 64) return false;
            foreach (char c in h)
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

        string StagedMusicPath(string id, string hash, string ext)
        {
            if (!IsHexHash(hash)) throw new ArgumentException("Băm nhạc không hợp lệ", nameof(hash));
            if (Array.IndexOf(MusicExtensions, ext) < 0) throw new ArgumentException("Định dạng nhạc không hỗ trợ", nameof(ext));
            return Path(id, ".music-" + hash.Substring(0, 16) + "." + ext);
        }

        /// <summary>Đường dẫn file nhạc đã lưu của level, hoặc null nếu không có.</summary>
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
            try
            {
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(data, 0, data.Length);
                    fs.Flush(true);
                }
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        static void WriteAtomic(string path, string text) => WriteAtomic(path, new UTF8Encoding(false).GetBytes(text));

        static string ReadText(string path)
        {
            if (new FileInfo(path).Length > MaxFileBytes)
                throw new InvalidDataException($"File level quá lớn (tối đa {MaxFileBytes / (1024 * 1024)} MB)");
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

        /// <summary>Level có cùng Id gốc (phát hiện nhập trùng, FDD 9.2 bước 5).</summary>
        public List<UserLevelEntry> FindByOrigin(string originId)
        {
            EnsureIndex();
            return _index.FindAll(e => e.EffectiveOrigin == originId);
        }

        void EnsureIndex()
        {
            if (_index == null) _index = ReadIndex();
            if (!_cleaned)
            {
                _cleaned = true;
                CleanOrphans();
            }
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
                    var entry = MakeEntry(id, level, File.GetLastWriteTimeUtc(file));
                    // Mất index: tin replay cục bộ nếu băm khớp (replay do chính máy này ghi).
                    var replay = TryLoadReplay(id);
                    if (replay != null && replay.LevelHash == entry.Hash) entry.VerifiedHash = entry.Hash;
                    entry.Verified = IsVerifiedEntry(entry);
                    _index.Add(entry);
                    changed = true;
                }
                catch (Exception) { /* file hỏng: bỏ qua, không xóa */ }
            }
            if (changed) WriteIndex();
        }

        /// <summary>
        /// Lần mở đầu: xóa file phụ (replay, nhạc, tự lưu, file tạm) của level không còn file chính — dấu vết của lần xóa
        /// hoặc nhập bị ngắt giữa chừng (FDD 9.2 bước 6).
        /// </summary>
        void CleanOrphans()
        {
            foreach (var file in Directory.GetFiles(_root))
            {
                string name = System.IO.Path.GetFileName(file);
                if (name.Length < 33 || name[32] != '.') continue;
                string id = name.Substring(0, 32);
                if (!IsValidId(id)) continue;
                bool tmp = name.EndsWith(".tmp");
                if (!tmp && name == id + ".json") continue;
                if (tmp || !File.Exists(LevelPath(id)))
                {
                    try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
            }
        }

        static UserLevelEntry MakeEntry(string id, LevelData level, DateTime fallbackTime)
        {
            long modified = level.ModifiedUtc != 0 ? level.ModifiedUtc : new DateTimeOffset(fallbackTime, TimeSpan.Zero).ToUnixTimeSeconds();
            return new UserLevelEntry
            {
                Id = id, Name = Sanitize(level.Name), Author = level.Author ?? "",
                ModifiedUtc = modified, ObjectCount = level.Objects.Count,
                Hash = LevelHash.Compute(level), OriginId = level.OriginId ?? "",
            };
        }

        static bool IsVerifiedEntry(UserLevelEntry e) => e.VerifiedHash.Length > 0 && e.VerifiedHash == e.Hash;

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
                        BestPercent = (int)Num(d, "best"),
                        Hash = Str(d, "hash"), VerifiedHash = Str(d, "verifiedHash"), OriginId = Str(d, "originId"),
                        Imported = d.TryGetValue("imported", out var im) && im is bool ib && ib,
                    };
                    e.Verified = IsVerifiedEntry(e);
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
            sb.Append("{\n  \"version\": 2,\n  \"levels\": [\n");
            for (int i = 0; i < _index.Count; i++)
            {
                var e = _index[i];
                sb.Append("    {\"id\": "); MiniJson.WriteString(sb, e.Id);
                sb.Append(", \"name\": "); MiniJson.WriteString(sb, e.Name);
                sb.Append(", \"author\": "); MiniJson.WriteString(sb, e.Author);
                sb.Append(", \"modifiedUtc\": "); MiniJson.WriteNumber(sb, e.ModifiedUtc);
                sb.Append(", \"objects\": "); MiniJson.WriteNumber(sb, e.ObjectCount);
                sb.Append(", \"best\": "); MiniJson.WriteNumber(sb, e.BestPercent);
                sb.Append(", \"hash\": "); MiniJson.WriteString(sb, e.Hash);
                if (e.VerifiedHash.Length > 0) { sb.Append(", \"verifiedHash\": "); MiniJson.WriteString(sb, e.VerifiedHash); }
                if (e.OriginId.Length > 0) { sb.Append(", \"originId\": "); MiniJson.WriteString(sb, e.OriginId); }
                if (e.Imported) sb.Append(", \"imported\": true");
                sb.Append(i + 1 < _index.Count ? "},\n" : "}\n");
            }
            sb.Append("  ]\n}\n");
            WriteAtomic(IndexPath, sb.ToString());
        }

        // ------------------------------------------------------------ Đọc, ghi, xóa

        /// <summary>Tạo level mới (đã có Id) và lưu ngay. <paramref name="template"/> null = level trống.</summary>
        public LevelData Create(string author, LevelData template = null)
        {
            var level = template ?? LevelEditModel.NewLevel();
            level.Id = "";
            level.CreatedUtc = 0;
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

        /// <summary>
        /// Lưu level. Cấp Id nếu thiếu, cập nhật thời gian sửa. Nội dung mô phỏng đổi (băm khác) thì mất xác minh và
        /// điểm cao cũ (FDD 7.1, 9.4); đổi tên, nhạc, nhịp thì giữ. Nhạc người chơi đang chờ được chốt vào <c>.music.*</c>.
        /// </summary>
        public void Save(LevelData level)
        {
            EnsureIndex();
            long now = _clock();
            if (!IsValidId(level.Id)) level.Id = NewId();
            if (level.CreatedUtc == 0) level.CreatedUtc = now;
            level.ModifiedUtc = now;
            level.Name = Sanitize(level.Name);
            level.Author = Sanitize(level.Author, "");
            CommitMusic(level);
            WriteAtomic(LevelPath(level.Id), LevelSerializer.ToJson(level));

            var entry = _index.Find(e => e.Id == level.Id);
            var fresh = MakeEntry(level.Id, level, DateTime.UtcNow);
            if (entry == null) _index.Add(entry = fresh);
            else
            {
                if (entry.Hash != fresh.Hash) entry.BestPercent = 0;
                entry.Name = fresh.Name; entry.Author = fresh.Author;
                entry.ModifiedUtc = fresh.ModifiedUtc; entry.ObjectCount = fresh.ObjectCount;
                entry.Hash = fresh.Hash; entry.OriginId = fresh.OriginId;
            }
            entry.Verified = IsVerifiedEntry(entry) && File.Exists(ReplayPath(level.Id));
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
            DiscardStagedMusic(id, null);
            _index.RemoveAll(e => e.Id == id);
            WriteIndex();
        }

        /// <summary>Nhân bản level (kèm file nhạc). Bản sao có Id mới, chưa xác minh.</summary>
        public LevelData Duplicate(string id, string author = null)
        {
            var copy = Load(id);
            string music = FindMusic(id);
            copy.Id = NewId();
            copy.OriginId = "";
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

        // ------------------------------------------------------------ Nhạc người chơi (FDD 9.3)

        /// <summary>
        /// Chép file nhạc (đã kiểm tra định dạng) vào chỗ chờ của level; trả về SHA-256 để gán vào <see cref="LevelData.MusicHash"/>.
        /// File đã lưu cũ chỉ bị thay khi lưu level.
        /// </summary>
        public string StageMusic(string id, byte[] data, string ext)
        {
            string hash = LevelHash.Sha256Hex(data);
            string path = StagedMusicPath(id, hash, ext);
            if (!File.Exists(path)) WriteAtomic(path, data);
            return hash;
        }

        /// <summary>File nhạc ứng với <see cref="LevelData.MusicHash"/> của level: bản đang chờ nếu có, không thì bản đã lưu.</summary>
        public string ResolveMusic(LevelData level)
        {
            if (!level.HasUserSong || !IsValidId(level.Id)) return null;
            if (IsHexHash(level.MusicHash))
                foreach (var ext in MusicExtensions)
                {
                    string staged = StagedMusicPath(level.Id, level.MusicHash, ext);
                    if (File.Exists(staged)) return staged;
                }
            return FindMusic(level.Id);
        }

        void CommitMusic(LevelData level)
        {
            string id = level.Id;
            if (!level.HasUserSong)
            {
                foreach (var ext in MusicExtensions) DeleteIfExists(MusicPath(id, ext));
                DiscardStagedMusic(id, null);
                return;
            }
            string keep = null;
            if (IsHexHash(level.MusicHash))
                foreach (var ext in MusicExtensions)
                {
                    string staged = StagedMusicPath(id, level.MusicHash, ext);
                    if (!File.Exists(staged)) continue;
                    foreach (var e in MusicExtensions) DeleteIfExists(MusicPath(id, e));
                    File.Move(staged, MusicPath(id, ext));
                    keep = staged;
                    break;
                }
            DiscardStagedMusic(id, keep);
        }

        /// <summary>Xóa mọi file nhạc đang chờ của level (đóng editor không lưu), trừ <paramref name="except"/>.</summary>
        public void DiscardStagedMusic(string id, string except)
        {
            if (!IsValidId(id)) return;
            foreach (var file in Directory.GetFiles(_root, id + ".music-*"))
                if (file != except) DeleteIfExists(file);
        }

        // ------------------------------------------------------------ Replay, xác minh, điểm cao

        public void SaveReplay(string id, string replayJson) => WriteAtomic(ReplayPath(id), replayJson);

        public string LoadReplay(string id) => File.Exists(ReplayPath(id)) ? ReadText(ReplayPath(id)) : null;

        Replay TryLoadReplay(string id)
        {
            try
            {
                string json = LoadReplay(id);
                return json != null ? Replay.FromJson(json) : null;
            }
            catch (Exception e) when (e is FormatException || e is IOException || e is InvalidDataException) { return null; }
        }

        /// <summary>
        /// Ghi replay thắng làm bằng chứng xác minh cho bản đã lưu (FDD 7.1). Chỉ nhận khi băm của replay khớp nội dung đã lưu;
        /// trả về false nếu không khớp (level đã sửa sau lượt thắng).
        /// </summary>
        public bool SaveVerification(string id, Replay replay)
        {
            var e = Find(id);
            if (e == null || replay == null || string.IsNullOrEmpty(replay.LevelHash) || replay.LevelHash != e.Hash) return false;
            SaveReplay(id, replay.ToJson());
            e.VerifiedHash = e.Hash;
            e.Verified = true;
            WriteIndex();
            return true;
        }

        /// <summary>Replay xác minh của bản đã lưu, hoặc null nếu chưa xác minh.</summary>
        public Replay LoadVerification(string id)
        {
            var e = Find(id);
            if (e == null || !e.Verified) return null;
            var r = TryLoadReplay(id);
            return r != null && r.LevelHash == e.Hash ? r : null;
        }

        public void ClearVerification(string id)
        {
            var e = Find(id);
            if (e == null || e.VerifiedHash.Length == 0) return;
            e.VerifiedHash = "";
            e.Verified = false;
            DeleteIfExists(ReplayPath(id));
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

        // ------------------------------------------------------------ Nhập gói (FDD 9.2)

        /// <summary>
        /// Ghi một level nhập từ gói đã kiểm tra: GUID mới, nhãn "Nhập từ ngoài", giữ Id gốc. Thứ tự ghi: nhạc, level, replay,
        /// index cuối cùng (ngắt giữa chừng thì lần mở sau dọn file mồ côi). <paramref name="replaceId"/> khác null thì
        /// thay level đó (xóa bản cũ sau khi ghi xong bản mới).
        /// </summary>
        public LevelData Import(LevelData level, string originId, byte[] music, string musicExt, Replay verifiedReplay, string replaceId = null)
        {
            EnsureIndex();
            string id = NewId();
            level.Id = id;
            level.OriginId = originId ?? "";
            level.CreatedUtc = 0;
            if (music != null && musicExt != null)
            {
                level.Song = LevelData.UserSong;
                WriteAtomic(MusicPath(id, musicExt), music);
            }
            Save(level);
            var entry = Find(id);
            entry.Imported = true;
            if (verifiedReplay != null && verifiedReplay.LevelHash == entry.Hash)
            {
                SaveReplay(id, verifiedReplay.ToJson());
                entry.VerifiedHash = entry.Hash;
                entry.Verified = true;
            }
            WriteIndex();
            if (replaceId != null && replaceId != id && Find(replaceId) != null) Delete(replaceId);
            return level;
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
