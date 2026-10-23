using System;

namespace DashClone.Core
{
    public enum ShapeKind : byte
    {
        Box,       // AABB (object không xoay hoặc xoay bội số 90°)
        Oriented,  // OBB (object xoay góc bất kỳ)
        Circle,
    }

    /// <summary>Hình va chạm của một object trong không gian thế giới, tính sẵn khi bake.</summary>
    [Serializable]
    public struct Shape
    {
        public ShapeKind Kind;
        /// <summary>Luôn có: AABB bao quanh, dùng cho lưới không gian và kiểm tra nhanh.</summary>
        public Aabb Bounds;
        public float CenterX;
        public float CenterY;
        public float HalfW;
        public float HalfH;
        /// <summary>Cos/sin của góc xoay (chỉ dùng với Oriented).</summary>
        public float Cos;
        public float Sin;
        public float Radius;

        public static Shape Box(in Aabb box) => new Shape
        {
            Kind = ShapeKind.Box,
            Bounds = box,
            CenterX = box.CenterX,
            CenterY = box.CenterY,
            HalfW = box.Width * 0.5f,
            HalfH = box.Height * 0.5f,
            Cos = 1f,
        };

        public static Shape Oriented(float cx, float cy, float halfW, float halfH, float radians)
        {
            float c = (float)Math.Cos(radians);
            float s = (float)Math.Sin(radians);
            float ex = Math.Abs(c) * halfW + Math.Abs(s) * halfH;
            float ey = Math.Abs(s) * halfW + Math.Abs(c) * halfH;
            return new Shape
            {
                Kind = ShapeKind.Oriented,
                Bounds = Aabb.FromCenter(cx, cy, ex, ey),
                CenterX = cx,
                CenterY = cy,
                HalfW = halfW,
                HalfH = halfH,
                Cos = c,
                Sin = s,
            };
        }

        public static Shape CircleShape(float cx, float cy, float radius) => new Shape
        {
            Kind = ShapeKind.Circle,
            Bounds = Aabb.FromCenter(cx, cy, radius, radius),
            CenterX = cx,
            CenterY = cy,
            Radius = radius,
            Cos = 1f,
        };

        /// <summary>Hình này có giao với hộp người chơi không.</summary>
        public bool Intersects(in Aabb box)
        {
            if (!Bounds.Overlaps(box))
                return false;
            switch (Kind)
            {
                case ShapeKind.Box:
                    return true;
                case ShapeKind.Circle:
                    return CircleVsAabb(CenterX, CenterY, Radius, box);
                default:
                    return ObbVsAabb(box);
            }
        }

        static bool CircleVsAabb(float cx, float cy, float r, in Aabb b)
        {
            float nx = Math.Max(b.MinX, Math.Min(cx, b.MaxX));
            float ny = Math.Max(b.MinY, Math.Min(cy, b.MaxY));
            float dx = cx - nx;
            float dy = cy - ny;
            return dx * dx + dy * dy < r * r;
        }

        /// <summary>SAT giữa OBB này và một AABB: 4 trục (2 của AABB đã kiểm bằng Bounds, 2 của OBB).</summary>
        bool ObbVsAabb(in Aabb b)
        {
            float bhx = b.Width * 0.5f;
            float bhy = b.Height * 0.5f;
            float dx = b.CenterX - CenterX;
            float dy = b.CenterY - CenterY;

            // Trục u = (cos, sin)
            float distU = Math.Abs(dx * Cos + dy * Sin);
            float rU = HalfW + bhx * Math.Abs(Cos) + bhy * Math.Abs(Sin);
            if (distU >= rU)
                return false;

            // Trục v = (-sin, cos)
            float distV = Math.Abs(-dx * Sin + dy * Cos);
            float rV = HalfH + bhx * Math.Abs(Sin) + bhy * Math.Abs(Cos);
            return distV < rV;
        }
    }
}
