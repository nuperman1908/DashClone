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
    }

    /// <summary>Level nguồn: metadata và danh sách object (GDD 8.1).</summary>
    [Serializable]
    public sealed class LevelData
    {
        public const int FormatVersion = 1;
        public const float MaxLength = 20000f;

        public string Name = "Untitled";
        public string Song = "";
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
    }
}
