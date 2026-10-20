using System.Security.Cryptography;
using System.Text;

namespace DashClone.Core
{
    /// <summary>
    /// Băm nội dung level cho xác minh (FDD 7.1) và gói zip (9.2): SHA-256 của <see cref="LevelSerializer.ToJson"/> sau khi bỏ
    /// mọi trường không ảnh hưởng mô phỏng — tên, tác giả, nhạc, lệch nhạc, BPM, Id, thời gian, dữ liệu editor (điểm xuất phát,
    /// vạch nhịp, vị trí camera) và lớp chỉnh sửa. Đổi tên hay đổi nhạc không làm mất huy hiệu Đã xác minh.
    /// </summary>
    public static class LevelHash
    {
        public static string Compute(LevelData level) => Sha256Hex(Encoding.UTF8.GetBytes(Canonical(level)));

        /// <summary>JSON đã bỏ trường chỉ phục vụ editor (để test so sánh).</summary>
        public static string Canonical(LevelData level)
        {
            var c = level.Clone();
            c.Name = "";
            c.Author = "";
            c.Id = "";
            c.OriginId = "";
            c.CreatedUtc = c.ModifiedUtc = 0;
            c.Song = "";
            c.SongOffset = 0f;
            c.Bpm = 0f;
            c.MusicHash = "";
            c.MusicName = "";
            c.Editor = new EditorMeta();
            foreach (var o in c.Objects) o.Layer = 0;
            return LevelSerializer.ToJson(c);
        }

        public static string Sha256Hex(byte[] data) => Sha256Hex(data, 0, data.Length);

        public static string Sha256Hex(byte[] data, int offset, int count)
        {
            using (var sha = SHA256.Create())
                return Hex(sha.ComputeHash(data, offset, count));
        }

        public static string Hex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    /// <summary>Xác minh bằng replay (FDD 7.1): chạy lại replay trên Core, không vẽ.</summary>
    public static class LevelVerifier
    {
        /// <summary>Số tick cho chạy thêm sau cuối replay (lượt thắng kết thúc đúng tick cuối, nhưng để dư phòng làm tròn).</summary>
        public const int ExtraTicks = 240;

        /// <summary>True nếu replay thắng level (từ đầu, không bất tử). Level lỗi bake thì false.</summary>
        public static bool Verify(LevelData level, Replay replay, PhysicsConfig config)
        {
            if (level == null || replay == null) return false;
            if (!string.IsNullOrEmpty(replay.LevelHash) && replay.LevelHash != LevelHash.Compute(level)) return false;
            try
            {
                var sim = new GameSimulation(LevelBaker.Bake(level, config), config);
                sim.Reset();
                return Replay.Run(sim, replay, ExtraTicks) == SimStatus.Completed;
            }
            catch (System.Exception e) when (e is System.ArgumentException || e is System.InvalidOperationException || e is System.IndexOutOfRangeException)
            {
                return false;
            }
        }
    }
}
