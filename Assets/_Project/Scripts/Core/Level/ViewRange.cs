using System;

namespace DashClone.Core
{
    /// <summary>Hình chữ nhật thế giới mà camera đang nhìn thấy (block), dùng để cắt object ngoài màn hình.</summary>
    public readonly struct ViewRange : IEquatable<ViewRange>
    {
        public readonly float MinX;
        public readonly float MinY;
        public readonly float MaxX;
        public readonly float MaxY;

        public ViewRange(float minX, float minY, float maxX, float maxY)
        {
            MinX = minX;
            MinY = minY;
            MaxX = maxX;
            MaxY = maxY;
        }

        public ViewRange Expanded(float m) => new ViewRange(MinX - m, MinY - m, MaxX + m, MaxY + m);

        /// <summary>Hình tròn tâm (x, y) bán kính r có chạm vùng này không (chạm mép tính là có).</summary>
        public bool Overlaps(float x, float y, float r)
            => x + r >= MinX && x - r <= MaxX && y + r >= MinY && y - r <= MaxY;

        public bool Equals(ViewRange o) => MinX == o.MinX && MinY == o.MinY && MaxX == o.MaxX && MaxY == o.MaxY;
        public override bool Equals(object obj) => obj is ViewRange o && Equals(o);
        public override int GetHashCode()
        {
            unchecked
            {
                int h = MinX.GetHashCode();
                h = h * 31 + MinY.GetHashCode();
                h = h * 31 + MaxX.GetHashCode();
                return h * 31 + MaxY.GetHashCode();
            }
        }
        public override string ToString() => $"[{MinX:0.##},{MinY:0.##} → {MaxX:0.##},{MaxY:0.##}]";
    }
}
