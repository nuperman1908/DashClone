using System;

namespace DashClone.Core
{
    /// <summary>Phép tính hình học thuần cho editor: snap, chọn object tại điểm.</summary>
    public static class EditorQueries
    {
        public static readonly float[] SnapSteps = { 1f, 0.5f, 0.25f };

        /// <summary>Snap về ô lưới. Bước 1 khối snap vào tâm ô; bước nhỏ hơn snap vào bội số.</summary>
        public static void Snap(float x, float y, float step, out float sx, out float sy)
        {
            if (step >= 1f)
            {
                sx = (float)Math.Floor(x) + 0.5f;
                sy = Math.Max(0.5f, (float)Math.Floor(y) + 0.5f);
            }
            else
            {
                sx = (float)Math.Round(x / step) * step;
                sy = Math.Max(0f, (float)Math.Round(y / step) * step);
            }
        }

        public static bool Hits(LevelObject o, float x, float y)
        {
            float half = 0.5f * Math.Max(1f, o.Scale);
            if (o.Type == ObjectType.FinishLine) return Math.Abs(x - o.X) < 0.5f;
            return Math.Abs(x - o.X) <= half && Math.Abs(y - o.Y) <= half;
        }

        public static bool IsSlope(ObjectType t) => t == ObjectType.Slope || t == ObjectType.SlopeWide;

        /// <summary>
        /// Dốc chỉ nhận góc 0°; góc bội 90° được quy về lật (FDD 4.3). Mặc định góc vuông ở dưới-phải:
        /// xoay 90° (chiều kim đồng hồ) = lật X, 180° = lật X + Y, 270° = lật Y.
        /// </summary>
        public static void NormalizeSlope(ref float rot, ref bool flipX, ref bool flipY)
        {
            int quarter = (int)Math.Round((((rot % 360f) + 360f) % 360f) / 90f) % 4;
            if (quarter == 1 || quarter == 2) flipX = !flipX;
            if (quarter == 2 || quarter == 3) flipY = !flipY;
            rot = 0f;
        }

        /// <summary>Object trên cùng (thêm sau cùng) tại điểm, hoặc null.</summary>
        public static LevelObject HitTest(LevelData level, float x, float y)
        {
            for (int i = level.Objects.Count - 1; i >= 0; i--)
                if (Hits(level.Objects[i], x, y)) return level.Objects[i];
            return null;
        }
    }
}
