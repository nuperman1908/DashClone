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

namespace DashClone.Core
{
    /// <summary>
    /// Dốc tam giác vuông có hai cạnh góc vuông song song trục (GDD 5.1). Mặt dốc là cạnh huyền.
    /// </summary>
    [System.Serializable]
    public struct SlopeTriangle
    {
        public float Left;
        public float Right;
        public float Bottom;
        public float Top;
        /// <summary>Mặt dốc đi lên khi x tăng.</summary>
        public bool Rising;
        /// <summary>Khối nằm dưới mặt dốc (dốc sàn); false là dốc trần, khối nằm trên.</summary>
        public bool SolidBelow;

        public float Width => Right - Left;
        public float Height => Top - Bottom;

        /// <summary>dy/dx của mặt dốc.</summary>
        public float Gradient => (Rising ? 1f : -1f) * Height / Width;

        public bool ContainsX(float x) => x >= Left && x <= Right;

        /// <summary>Độ cao mặt dốc tại x (kẹp trong khoảng của dốc).</summary>
        public float SurfaceY(float x)
        {
            float t = (x - Left) / Width;
            if (t < 0f) t = 0f;
            else if (t > 1f) t = 1f;
            return Rising ? Bottom + t * Height : Top - t * Height;
        }

        public Aabb Bounds => new Aabb(Left, Bottom, Right, Top);

        /// <summary>Ba đỉnh: hai đầu cạnh huyền rồi đỉnh góc vuông.</summary>
        public void Vertices(out Vec2 a, out Vec2 b, out Vec2 corner)
        {
            a = new Vec2(Left, Rising ? Bottom : Top);
            b = new Vec2(Right, Rising ? Top : Bottom);
            bool cornerRight = Rising == SolidBelow;
            corner = new Vec2(cornerRight ? Right : Left, SolidBelow ? Bottom : Top);
        }

        /// <summary>Giao nhau thật sự với AABB (SAT: hai trục tọa độ và pháp tuyến cạnh huyền).</summary>
        public bool Overlaps(in Aabb box, float epsilon = 0f)
        {
            if (!Bounds.Overlaps(box, epsilon))
                return false;
            Vertices(out var a, out var b, out var c);
            // Pháp tuyến cạnh huyền, hướng về phía đỉnh góc vuông.
            var n = new Vec2(-(b.Y - a.Y), b.X - a.X);
            if (Vec2.Dot(n, c - a) < 0f) n = new Vec2(-n.X, -n.Y);
            float len = (float)Math.Sqrt(n.X * n.X + n.Y * n.Y);
            n = new Vec2(n.X / len, n.Y / len);
            float triMin = Vec2.Dot(n, a);
            // Điểm của hộp xa nhất về phía tam giác (ngược pháp tuyến... tức theo n).
            float boxMax = Math.Max(Math.Max(Vec2.Dot(n, new Vec2(box.MinX, box.MinY)), Vec2.Dot(n, new Vec2(box.MaxX, box.MinY))),
                                    Math.Max(Vec2.Dot(n, new Vec2(box.MinX, box.MaxY)), Vec2.Dot(n, new Vec2(box.MaxX, box.MaxY))));
            return boxMax > triMin + epsilon;
        }
    }
}
