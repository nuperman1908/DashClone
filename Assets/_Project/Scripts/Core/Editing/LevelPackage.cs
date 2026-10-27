using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace DashClone.Core
{
    /// <summary>Gói zip bị từ chối; <see cref="Exception.Message"/> là lý do hiển thị cho người chơi.</summary>
    public sealed class PackageException : Exception
    {
        public PackageException(string message) : base(message) { }
    }

    public sealed class PackageMusicInfo
    {
        public string File = "";
        public string Sha256 = "";
        public long Bytes;
        public string OriginalName = "";
        public float DurationSec;
    }

    /// <summary><c>manifest.json</c> của gói (FDD 9.2).</summary>
    public sealed class PackageManifest
    {
        public int PackageVersion = LevelPackage.PackageVersion;
        public int LevelFormatVersion = LevelData.FormatVersion;
        public string LevelId = "";
        public string Name = "";
        public string Author = "";
        public long ExportedUtc;
        public string LevelSha256 = "";
        /// <summary>Null nếu level không dùng nhạc người chơi. Có nhưng gói không kèm file = "cần nhạc này".</summary>
        public PackageMusicInfo Music;
        public bool HasReplay;
    }

    /// <summary>Kết quả mở gói đã qua mọi bước kiểm tra (chưa ghi gì ra đĩa).</summary>
    public sealed class PackageContents
    {
        public PackageManifest Manifest;
        public LevelData Level;
        public byte[] Music;
        public AudioFormat MusicFormat;
        public Replay Replay;
        /// <summary>Replay chạy lại trên Core và thắng (chỉ khi gọi <see cref="LevelPackage.Open"/> có PhysicsConfig).</summary>
        public bool ReplayVerified;
        /// <summary>Gói ghi là cần nhạc nhưng không kèm file.</summary>
        public bool MusicMissing => Manifest.Music != null && Music == null;
        public int IgnoredEntries;
        public readonly List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// Đóng / mở gói level dạng zip (FDD 9.2): <c>manifest.json</c>, <c>level.json</c>, <c>music.ogg|mp3|wav</c>, <c>replay.json</c>.
    /// Làm việc trên mảng byte trong bộ nhớ, không đụng đĩa, không đụng Unity. Gói từ người khác là dữ liệu không tin cậy:
    /// chỉ nhận tên entry trong whitelist, đếm byte thực khi giải nén, kiểm tra băm, mọi lỗi thành <see cref="PackageException"/>.
    /// </summary>
    public static class LevelPackage
    {
        public const int PackageVersion = 1;
        public const int MaxZipBytes = 64 * 1024 * 1024;
        public const int MaxEntries = 8;
        public const int MaxJsonBytes = UserLevelStore.MaxFileBytes;
        public const int MaxMusicBytes = AudioSniffer.MaxMusicBytes;
        public const int MaxTotalBytes = 96 * 1024 * 1024;

        public const string ManifestEntry = "manifest.json";
        public const string LevelEntry = "level.json";
        public const string ReplayEntry = "replay.json";
        static readonly string[] MusicEntries = { "music.ogg", "music.mp3", "music.wav" };

        // ------------------------------------------------------------ Đóng gói

        /// <summary>
        /// Tạo gói. <paramref name="music"/> null = không kèm file (manifest vẫn ghi tên và băm nếu có <paramref name="musicInfo"/>).
        /// </summary>
        public static byte[] Build(LevelData level, byte[] music, AudioFormat musicFormat, PackageMusicInfo musicInfo, Replay replay, long exportedUtc)
        {
            var copy = level.Clone();
            string levelId = string.IsNullOrEmpty(copy.OriginId) ? copy.Id : copy.OriginId;
            copy.Id = "";
            copy.OriginId = "";
            if (musicInfo != null) copy.Song = LevelData.UserSong;
            string levelJson = LevelSerializer.ToJson(copy);

            var manifest = new PackageManifest
            {
                LevelId = levelId ?? "",
                Name = copy.Name,
                Author = copy.Author,
                ExportedUtc = exportedUtc,
                LevelSha256 = LevelHash.Compute(copy),
                HasReplay = replay != null,
            };
            if (musicInfo != null)
            {
                manifest.Music = new PackageMusicInfo
                {
                    File = music != null ? "music." + AudioSniffer.Extension(musicFormat) : "",
                    Sha256 = music != null ? LevelHash.Sha256Hex(music) : musicInfo.Sha256,
                    Bytes = music?.Length ?? musicInfo.Bytes,
                    OriginalName = musicInfo.OriginalName ?? "",
                    DurationSec = musicInfo.DurationSec,
                };
            }

            var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                Write(zip, ManifestEntry, Encoding.UTF8.GetBytes(ManifestJson(manifest)), CompressionLevel.Optimal);
                Write(zip, LevelEntry, Encoding.UTF8.GetBytes(levelJson), CompressionLevel.Optimal);
                // Nhạc đã nén sẵn: lưu kiểu Stored thay vì deflate lần nữa.
                if (music != null) Write(zip, manifest.Music.File, music, CompressionLevel.NoCompression);
                if (replay != null) Write(zip, ReplayEntry, Encoding.UTF8.GetBytes(replay.ToJson()), CompressionLevel.Optimal);
            }
            return ms.ToArray();
        }

        static void Write(ZipArchive zip, string name, byte[] data, CompressionLevel level)
        {
            var e = zip.CreateEntry(name, level);
            using (var s = e.Open()) s.Write(data, 0, data.Length);
        }

        public static string ManifestJson(PackageManifest m)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"packageVersion\": ").Append(m.PackageVersion);
            sb.Append(",\n  \"levelFormatVersion\": ").Append(m.LevelFormatVersion);
            sb.Append(",\n  \"levelId\": "); MiniJson.WriteString(sb, m.LevelId);
            sb.Append(",\n  \"name\": "); MiniJson.WriteString(sb, m.Name);
            sb.Append(",\n  \"author\": "); MiniJson.WriteString(sb, m.Author);
            sb.Append(",\n  \"exportedUtc\": "); MiniJson.WriteNumber(sb, m.ExportedUtc);
            sb.Append(",\n  \"levelSha256\": "); MiniJson.WriteString(sb, m.LevelSha256);
            sb.Append(",\n  \"music\": ");
            if (m.Music == null) sb.Append("null");
            else
            {
                sb.Append("{\"file\": "); MiniJson.WriteString(sb, m.Music.File);
                sb.Append(", \"sha256\": "); MiniJson.WriteString(sb, m.Music.Sha256);
                sb.Append(", \"bytes\": "); MiniJson.WriteNumber(sb, m.Music.Bytes);
                sb.Append(", \"originalName\": "); MiniJson.WriteString(sb, m.Music.OriginalName);
                sb.Append(", \"durationSec\": "); MiniJson.WriteNumber(sb, m.Music.DurationSec);
                sb.Append('}');
            }
            sb.Append(",\n  \"hasReplay\": ").Append(m.HasReplay ? "true" : "false");
            sb.Append("\n}\n");
            return sb.ToString();
        }

        /// <summary>Tên file zip gợi ý: bỏ ký tự cấm của hệ điều hành, cắt 40 ký tự, rỗng thì "level".</summary>
        public static string SafeFileName(string name)
        {
            var sb = new StringBuilder();
            var bad = "<>:\"/\\|?*";
            foreach (char c in name ?? "")
            {
                if (char.IsControl(c) || bad.IndexOf(c) >= 0) continue;
                sb.Append(c);
                if (sb.Length >= UserLevelStore.MaxNameLength) break;
            }
            string s = sb.ToString().Trim().TrimEnd('.');
            // Tên thiết bị của Windows.
            string upper = s.ToUpperInvariant();
            if (upper == "CON" || upper == "PRN" || upper == "AUX" || upper == "NUL" || (upper.Length == 4 && (upper.StartsWith("COM") || upper.StartsWith("LPT")) && char.IsDigit(upper[3])))
                s = "_" + s;
            return (s.Length == 0 ? "level" : s) + ".zip";
        }

        // ------------------------------------------------------------ Mở gói

        /// <summary>
        /// Mở và kiểm tra gói theo thứ tự FDD 9.2 bước 2. Có <paramref name="config"/> thì chạy lại replay để cấp xác minh.
        /// Chỉ ném <see cref="PackageException"/>.
        /// </summary>
        public static PackageContents Open(byte[] zipBytes, PhysicsConfig config = null, LevelLimits limits = null)
        {
            if (zipBytes == null || zipBytes.Length == 0) throw new PackageException("File rỗng");
            if (zipBytes.Length > MaxZipBytes) throw new PackageException($"File zip lớn hơn {MaxZipBytes / (1024 * 1024)} MB");
            limits = limits ?? LevelLimits.User;
            try
            {
                return OpenChecked(zipBytes, config, limits);
            }
            catch (PackageException) { throw; }
            catch (Exception e) when (e is InvalidDataException || e is IOException || e is NotSupportedException || e is ArgumentException
                                      || e is FormatException || e is InvalidOperationException || e is IndexOutOfRangeException || e is OverflowException)
            {
                throw new PackageException("File không phải gói level hợp lệ (" + e.Message + ")");
            }
        }

        static PackageContents OpenChecked(byte[] zipBytes, PhysicsConfig config, LevelLimits limits)
        {
            var result = new PackageContents();
            var data = new Dictionary<string, byte[]>();
            long total = 0;
            using (var zip = new ZipArchive(new MemoryStream(zipBytes, false), ZipArchiveMode.Read))
            {
                // 1. Zip hợp lệ, số entry có giới hạn.
                if (zip.Entries.Count > MaxEntries) throw new PackageException($"Gói có {zip.Entries.Count} file, tối đa {MaxEntries}");
                foreach (var entry in zip.Entries)
                {
                    string name = entry.FullName;
                    // 2. Chỉ nhận tên trong whitelist; tên có đường dẫn là dấu hiệu gói độc (zip-slip).
                    if (name.Contains("..") || name.Contains("/") || name.Contains("\\") || name.Contains(":"))
                        throw new PackageException("Gói chứa đường dẫn không an toàn: " + Short(name));
                    bool isMusic = Array.IndexOf(MusicEntries, name) >= 0;
                    if (name != ManifestEntry && name != LevelEntry && name != ReplayEntry && !isMusic)
                    {
                        result.IgnoredEntries++;
                        continue;
                    }
                    if (data.ContainsKey(name)) throw new PackageException("Gói có hai file cùng tên " + name);
                    if (isMusic && HasMusic(data)) throw new PackageException("Gói có nhiều hơn một file nhạc");
                    // 3. Đọc với trần theo loại, đếm byte thực (không tin Length trong header).
                    int cap = isMusic ? MaxMusicBytes : MaxJsonBytes;
                    var bytes = ReadCapped(entry, cap, MaxTotalBytes - total);
                    total += bytes.Length;
                    data[name] = bytes;
                }
            }
            if (result.IgnoredEntries > 0) result.Warnings.Add($"Bỏ qua {result.IgnoredEntries} file lạ trong gói");

            // 4. manifest và level đọc được; version không mới hơn bản game hiểu.
            if (!data.TryGetValue(ManifestEntry, out var manifestBytes)) throw new PackageException("Gói thiếu manifest.json");
            if (!data.TryGetValue(LevelEntry, out var levelBytes)) throw new PackageException("Gói thiếu level.json");
            var manifest = ParseManifest(Utf8(manifestBytes));
            if (manifest.PackageVersion > PackageVersion) throw new PackageException($"Gói phiên bản {manifest.PackageVersion}, game này đọc được tới {PackageVersion}. Hãy cập nhật game.");
            if (manifest.LevelFormatVersion > LevelData.FormatVersion) throw new PackageException($"Level định dạng phiên bản {manifest.LevelFormatVersion}, game này đọc được tới {LevelData.FormatVersion}. Hãy cập nhật game.");
            result.Manifest = manifest;

            // 5. level.json qua serializer, validator và giới hạn của level người dùng.
            LevelData level;
            try { level = LevelSerializer.FromJson(Utf8(levelBytes)); }
            catch (FormatException e) { throw new PackageException("level.json hỏng: " + e.Message); }
            if (level.Objects.Count > limits.MaxObjects) throw new PackageException($"Level có {level.Objects.Count} object, tối đa {limits.MaxObjects}");
            foreach (var o in level.Objects)
                if (o.X > limits.MaxLength) throw new PackageException($"Level dài hơn {limits.MaxLength} block");
            if (!string.IsNullOrEmpty(manifest.LevelSha256) && manifest.LevelSha256 != LevelHash.Compute(level))
                throw new PackageException("Băm level không khớp manifest (gói bị sửa hoặc hỏng)");
            level.Name = UserLevelStore.Sanitize(level.Name);
            level.Author = UserLevelStore.Sanitize(level.Author, "");
            level.Id = "";
            level.OriginId = "";
            foreach (var issue in LevelValidator.Check(level, limits))
                if (issue.Severity == IssueSeverity.Error) result.Warnings.Add("Level: " + issue.Message);
            result.Level = level;

            // 6. Nhạc: băm khớp manifest, định dạng theo magic bytes (giải mã thử do lớp Game làm).
            foreach (var name in MusicEntries)
            {
                if (!data.TryGetValue(name, out var music)) continue;
                var fmt = AudioSniffer.Detect(music);
                if (fmt == AudioFormat.Unknown || "music." + AudioSniffer.Extension(fmt) != name)
                    throw new PackageException($"{name} không phải file nhạc {name.Substring(6)} thật");
                if (manifest.Music == null) throw new PackageException("Gói có file nhạc nhưng manifest không khai báo");
                if (!string.IsNullOrEmpty(manifest.Music.Sha256) && manifest.Music.Sha256 != LevelHash.Sha256Hex(music))
                    throw new PackageException("Băm nhạc không khớp manifest");
                result.Music = music;
                result.MusicFormat = fmt;
            }
            if (result.Music != null || manifest.Music != null)
            {
                level.Song = LevelData.UserSong;
                level.MusicHash = result.Music != null ? LevelHash.Sha256Hex(result.Music) : manifest.Music.Sha256 ?? "";
                level.MusicName = UserLevelStore.Sanitize(manifest.Music?.OriginalName, "");
            }
            if (result.MusicMissing)
                result.Warnings.Add($"Level này dùng nhạc \"{Short(manifest.Music.OriginalName)}\" nhưng gói không kèm; có thể gắn nhạc sau trong editor");

            // 7. Replay: chạy lại bằng Core. Thua thì bỏ replay, không coi gói là lỗi.
            if (data.TryGetValue(ReplayEntry, out var replayBytes))
            {
                try
                {
                    var replay = Replay.FromJson(Utf8(replayBytes));
                    replay.LevelHash = LevelHash.Compute(level);
                    result.Replay = replay;
                    if (config != null) result.ReplayVerified = LevelVerifier.Verify(level, replay, config);
                    if (config != null && !result.ReplayVerified)
                    {
                        result.Replay = null;
                        result.Warnings.Add("Replay xác minh kèm gói không thắng được level trên máy này");
                    }
                }
                catch (FormatException)
                {
                    result.Warnings.Add("replay.json hỏng, bỏ qua");
                }
            }
            return result;
        }

        static bool HasMusic(Dictionary<string, byte[]> d)
        {
            foreach (var m in MusicEntries) if (d.ContainsKey(m)) return true;
            return false;
        }

        static string Short(string s) => s == null ? "" : s.Length > 60 ? s.Substring(0, 60) + "…" : s;

        static string Utf8(byte[] b)
        {
            try { return new UTF8Encoding(false, true).GetString(b); }
            catch (ArgumentException) { throw new PackageException("File JSON trong gói không phải UTF-8"); }
        }

        static byte[] ReadCapped(ZipArchiveEntry entry, int cap, long remainingTotal)
        {
            var ms = new MemoryStream();
            var buf = new byte[81920];
            using (var s = entry.Open())
            {
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    if (ms.Length + n > cap || ms.Length + n > remainingTotal)
                        throw new PackageException("Gói vượt giới hạn kích thước (" + entry.FullName + ")");
                    ms.Write(buf, 0, n);
                }
            }
            return ms.ToArray();
        }

        static PackageManifest ParseManifest(string json)
        {
            Dictionary<string, object> d;
            try { d = MiniJson.Parse(json) as Dictionary<string, object>; }
            catch (FormatException e) { throw new PackageException("manifest.json hỏng: " + e.Message); }
            if (d == null) throw new PackageException("manifest.json phải là object JSON");
            var m = new PackageManifest
            {
                PackageVersion = (int)Num(d, "packageVersion", 0),
                LevelFormatVersion = (int)Num(d, "levelFormatVersion", 1),
                LevelId = Str(d, "levelId"),
                Name = Str(d, "name"),
                Author = Str(d, "author"),
                ExportedUtc = (long)Num(d, "exportedUtc", 0),
                LevelSha256 = Str(d, "levelSha256"),
                HasReplay = d.TryGetValue("hasReplay", out var hr) && hr is bool b && b,
            };
            if (m.PackageVersion < 1) throw new PackageException("manifest.json thiếu packageVersion");
            if (!UserLevelStore.IsValidId(m.LevelId)) m.LevelId = "";
            if (d.TryGetValue("music", out var mu) && mu is Dictionary<string, object> md)
                m.Music = new PackageMusicInfo
                {
                    File = Str(md, "file"),
                    Sha256 = Str(md, "sha256").ToLowerInvariant(),
                    Bytes = (long)Num(md, "bytes", 0),
                    OriginalName = Str(md, "originalName"),
                    DurationSec = (float)Num(md, "durationSec", 0),
                };
            return m;
        }

        static string Str(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is string s ? s : "";
        static double Num(Dictionary<string, object> d, string k, double def) => d.TryGetValue(k, out var v) && v is double n ? n : def;
    }
}
