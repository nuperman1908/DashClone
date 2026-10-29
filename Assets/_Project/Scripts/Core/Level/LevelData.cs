using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>Một object trong file level, theo schema GDD 8.2.</summary>
    [Serializable]
    public sealed class LevelObject
    {
        public ObjectType Type;
        public float X;
        public float Y;
        public float Rot;
        public bool FlipX;
        public bool FlipY;
        public float Scale = 1f;
        public int[] GroupIds = Array.Empty<int>();
        /// <summary>Lớp chỉnh sửa (FDD F25). Chỉ editor dùng, không ảnh hưởng mô phỏng, loại khỏi băm xác minh.</summary>
        public int Layer;
        /// <summary>Tham số riêng. Giá trị là double, bool hoặc string như trong JSON.</summary>
        public Dictionary<string, object> Params;

        public LevelObject() { }

        public LevelObject(ObjectType type, float x, float y, float rot = 0f)
        {
            Type = type;
            X = x;
            Y = y;
            Rot = rot;
        }

        public float GetFloat(string key, float fallback)
        {
            if (Params != null && Params.TryGetValue(key, out var v))
            {
                if (v is double d) return (float)d;
                if (v is bool b) return b ? 1f : 0f;
            }
            return fallback;
        }

        public bool GetBool(string key, bool fallback)
        {
            if (Params != null && Params.TryGetValue(key, out var v))
            {
                if (v is bool b) return b;
                if (v is double d) return d != 0d;
            }
            return fallback;
        }

        public string GetString(string key, string fallback)
            => Params != null && Params.TryGetValue(key, out var v) && v is string s ? s : fallback;

        public bool HasParam(string key) => Params != null && Params.ContainsKey(key);

        public LevelObject Clone()
        {
            var o = (LevelObject)MemberwiseClone();
            o.GroupIds = (int[])GroupIds.Clone();
            if (Params != null)
                o.Params = new Dictionary<string, object>(Params);
            return o;
        }

        public void CopyFrom(LevelObject s)
        {
            Type = s.Type; X = s.X; Y = s.Y; Rot = s.Rot; FlipX = s.FlipX; FlipY = s.FlipY; Scale = s.Scale; Layer = s.Layer;
            GroupIds = (int[])s.GroupIds.Clone();
            Params = s.Params == null ? null : new Dictionary<string, object>(s.Params);
        }
    }

    /// <summary>Level nguồn: metadata và danh sách object (GDD 8.1).</summary>
    [Serializable]
    public sealed class LevelData
    {
        public const int FormatVersion = 1;
        public const float MaxLength = 20000f;

        public string Name = "Untitled";
        /// <summary>GUID do game sinh, rỗng với level đi kèm game. Cũng là tên file của level người dùng.</summary>
        public string Id = "";
        public string Author = "";
        /// <summary>Giây Unix (UTC); 0 = chưa biết.</summary>
        public long CreatedUtc, ModifiedUtc;
        public string Song = "";
        /// <summary>Giây của bài nhạc tại thời điểm 0 của level: dương = bỏ qua phần đầu bài, âm = trì hoãn nhạc.</summary>
        public float SongOffset;
        public string BackgroundColor = "#287DFF";
        public string GroundColor = "#0047C2";
        /// <summary>
        /// Màu gốc của kênh màu người dùng (1..999) và kênh line/object, dạng "#RRGGBB". Kênh không có ở đây là trắng;
        /// bg và ground dùng <see cref="BackgroundColor"/> / <see cref="GroundColor"/>.
        /// </summary>
        public Dictionary<int, string> ChannelColors = new Dictionary<int, string>();
        /// <summary>Chỉ số tốc độ ban đầu: 0 = 0.5x, 1 = 1x, 2 = 2x, 3 = 3x, 4 = 4x.</summary>
        public int StartSpeed = 1;
        public FormKind StartForm = FormKind.Cube;
        public bool StartMini;
        public bool StartGravityFlipped;
        /// <summary>Nhịp nhạc (BPM) cho nhạc tự sinh, chỉ là đầu ra.</summary>
        public float Bpm = 128f;
        /// <summary>Nhạc người chơi (<see cref="Song"/> = <see cref="UserSong"/>): SHA-256 (hex) và tên file gốc.</summary>
        public string MusicHash = "";
        public string MusicName = "";
        /// <summary>Id gốc khi nhập từ gói zip (FDD 9.2), để phát hiện nhập trùng. Rỗng = chính là <see cref="Id"/>.</summary>
        public string OriginId = "";
        /// <summary>Dữ liệu chỉ editor dùng (điểm xuất phát, vạch nhịp, vị trí camera); không ảnh hưởng mô phỏng.</summary>
        public EditorMeta Editor = new EditorMeta();
        public List<LevelObject> Objects = new List<LevelObject>();

        /// <summary>Giá trị <see cref="Song"/> cho nhạc người chơi chèn vào (FDD 9.3).</summary>
        public const string UserSong = "user";

        public bool HasUserSong => Song == UserSong;

        /// <summary>Màu gốc "#RRGGBB" của kênh màu (lúc chưa có trigger nào chạy).</summary>
        public string BaseColorOf(int channel)
        {
            if (channel == ColorChannel.Bg) return BackgroundColor;
            if (channel == ColorChannel.Ground) return GroundColor;
            return ChannelColors.TryGetValue(channel, out var hex) ? hex : "#FFFFFF";
        }

        /// <summary>Đặt màu gốc của kênh; trắng với kênh người dùng thì xóa mục cho file gọn.</summary>
        public void SetBaseColor(int channel, string hex)
        {
            if (channel == ColorChannel.Bg) BackgroundColor = hex;
            else if (channel == ColorChannel.Ground) GroundColor = hex;
            else if (string.Equals(hex, "#FFFFFF", StringComparison.OrdinalIgnoreCase)) ChannelColors.Remove(channel);
            else ChannelColors[channel] = hex;
        }

        public LevelData Clone()
        {
            var l = (LevelData)MemberwiseClone();
            l.Editor = Editor.Clone();
            l.ChannelColors = new Dictionary<int, string>(ChannelColors);
            l.Objects = new List<LevelObject>(Objects.Count);
            for (int i = 0; i < Objects.Count; i++)
                l.Objects.Add(Objects[i].Clone());
            return l;
        }

        /// <summary>Chép các trường chỉnh được (kể cả tác giả), trừ danh sách object và định danh (Id, thời gian, Id gốc) do kho lưu quản lý.</summary>
        public void CopyMetaFrom(LevelData s)
        {
            Name = s.Name; Song = s.Song; SongOffset = s.SongOffset;
            BackgroundColor = s.BackgroundColor; GroundColor = s.GroundColor;
            ChannelColors = new Dictionary<int, string>(s.ChannelColors);
            StartSpeed = s.StartSpeed; StartForm = s.StartForm; StartMini = s.StartMini;
            StartGravityFlipped = s.StartGravityFlipped; Bpm = s.Bpm;
            MusicHash = s.MusicHash; MusicName = s.MusicName; Author = s.Author;
            Editor.CopyUndoableFrom(s.Editor);
        }
    }

    /// <summary>
    /// Khối "editor" trong JSON (FDD câu hỏi 9, 10): điểm xuất phát chơi thử, vạch hướng dẫn nhịp, vị trí camera đã lưu.
    /// Không bake, không ảnh hưởng mô phỏng, loại khỏi băm xác minh.
    /// </summary>
    [Serializable]
    public sealed class EditorMeta
    {
        public const int BookmarkCount = 10;
        public const int MaxGuidelines = 5000;

        public bool HasStartPos;
        public float StartPosX;
        /// <summary>Thời điểm (giây, tính từ đầu level) của các vạch hướng dẫn, tăng dần.</summary>
        public List<float> Guidelines = new List<float>();
        /// <summary>Vị trí camera đã lưu: mỗi ô 3 số (tâm x, tâm y, độ rộng); NaN = trống.</summary>
        public float[] Bookmarks = NewBookmarks();

        static float[] NewBookmarks()
        {
            var b = new float[BookmarkCount * 3];
            for (int i = 0; i < b.Length; i++) b[i] = float.NaN;
            return b;
        }

        public bool HasBookmark(int slot) => slot >= 0 && slot < BookmarkCount && !float.IsNaN(Bookmarks[slot * 3]);

        public bool IsEmpty
        {
            get
            {
                if (HasStartPos || Guidelines.Count > 0) return false;
                for (int i = 0; i < BookmarkCount; i++) if (HasBookmark(i)) return false;
                return true;
            }
        }

        public EditorMeta Clone()
        {
            var m = (EditorMeta)MemberwiseClone();
            m.Guidelines = new List<float>(Guidelines);
            m.Bookmarks = (float[])Bookmarks.Clone();
            return m;
        }

        /// <summary>Chép phần đi qua hoàn tác (điểm xuất phát, vạch nhịp). Vị trí camera không thuộc lịch sử hoàn tác.</summary>
        public void CopyUndoableFrom(EditorMeta s)
        {
            HasStartPos = s.HasStartPos;
            StartPosX = s.StartPosX;
            Guidelines = new List<float>(s.Guidelines);
        }
    }
}
