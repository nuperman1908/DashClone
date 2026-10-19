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
            Type = s.Type; X = s.X; Y = s.Y; Rot = s.Rot; FlipX = s.FlipX; FlipY = s.FlipY; Scale = s.Scale;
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
        /// <summary>Chỉ số tốc độ ban đầu: 0 = 0.5x, 1 = 1x, 2 = 2x, 3 = 3x, 4 = 4x.</summary>
        public int StartSpeed = 1;
        public FormKind StartForm = FormKind.Cube;
        public bool StartMini;
        public bool StartGravityFlipped;
        /// <summary>Nhịp nhạc (BPM) cho nhạc tự sinh, chỉ là đầu ra.</summary>
        public float Bpm = 128f;
        public List<LevelObject> Objects = new List<LevelObject>();

        public LevelData Clone()
        {
            var l = (LevelData)MemberwiseClone();
            l.Objects = new List<LevelObject>(Objects.Count);
            for (int i = 0; i < Objects.Count; i++)
                l.Objects.Add(Objects[i].Clone());
            return l;
        }

        /// <summary>Chép các trường chỉnh được, trừ danh sách object và định danh (Id, tác giả, thời gian) do kho lưu quản lý.</summary>
        public void CopyMetaFrom(LevelData s)
        {
            Name = s.Name; Song = s.Song; SongOffset = s.SongOffset;
            BackgroundColor = s.BackgroundColor; GroundColor = s.GroundColor;
            StartSpeed = s.StartSpeed; StartForm = s.StartForm; StartMini = s.StartMini;
            StartGravityFlipped = s.StartGravityFlipped; Bpm = s.Bpm;
        }
    }
}
