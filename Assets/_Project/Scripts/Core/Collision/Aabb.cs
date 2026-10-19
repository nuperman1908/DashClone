using System;

namespace DashClone.Core
{
    /// <summary>Hộp chữ nhật thẳng trục, lưu theo min/max.</summary>
    [Serializable]
    public struct Aabb
    {
        public float MinX;
        public float MinY;
        public float MaxX;
        public float MaxY;

        public Aabb(float minX, float minY, float maxX, float maxY)
        {
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }

        public static Aabb FromCenter(float cx, float cy, float halfW, float halfH)
            => new Aabb(cx - halfW, cy - halfH, cx + halfW, cy + halfH);

        public float CenterX => (MinX + MaxX) * 0.5f;
        public float CenterY => (MinY + MaxY) * 0.5f;
        public float Width => MaxX - MinX;
        public float Height => MaxY - MinY;

        /// <summary>Giao nhau thực sự (chạm mép không tính). <paramref name="epsilon"/> bỏ qua phần chồng quá mỏng.</summary>
        public bool Overlaps(in Aabb o, float epsilon = 0f)
            => MinX < o.MaxX - epsilon && o.MinX < MaxX - epsilon
            && MinY < o.MaxY - epsilon && o.MinY < MaxY - epsilon;

        public float OverlapX(in Aabb o) => Math.Min(MaxX, o.MaxX) - Math.Max(MinX, o.MinX);

        public Aabb Expanded(float m) => new Aabb(MinX - m, MinY - m, MaxX + m, MaxY + m);

        public override string ToString() => $"[{MinX:0.###},{MinY:0.###} → {MaxX:0.###},{MaxY:0.###}]";
    }
}
