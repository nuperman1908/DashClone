using System;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Sinh sprite hình học đơn giản lúc chạy (GDD 11: tự tạo, không dùng art gốc).
    /// Mỗi sprite rộng 1 unit = 1 block. Màu trắng để tô bằng SpriteRenderer.color, trừ khi ghi khác.
    /// </summary>
    public sealed class SpriteFactory
    {
        const int Res = 64;

        public Sprite White { get; }
        public Sprite Block { get; }
        public Sprite Spike { get; }
        public Sprite Slope { get; }
        public Sprite Saw { get; }
        public Sprite Circle { get; }
        public Sprite Ring { get; }
        public Sprite Portal { get; }
        public Sprite Pad { get; }
        public Sprite Arrow { get; }
        public Sprite Glow { get; }
        public Sprite[] Forms { get; }

        public SpriteFactory()
        {
            White = Make("White", Res, Res, (x, y) => Color.white);
            Block = Make("Block", Res, Res, BlockPixel);
            Spike = Make("Spike", Res, Res, SpikePixel);
            Slope = Make("Slope", Res, Res, SlopePixel);
            Saw = Make("Saw", Res * 2, Res * 2, SawPixel);
            Circle = Make("Circle", Res, Res, (x, y) => Disc(x, y, 0.5f));
            Ring = Make("Ring", Res, Res, (x, y) => RingPixel(x, y, 0.5f, 0.12f));
            Portal = Make("Portal", Res, Res * 3, PortalPixel);
            Pad = Make("Pad", Res, Res / 4, PadPixel);
            Arrow = Make("Arrow", Res, Res, ArrowPixel);
            Glow = Make("Glow", Res, Res, (x, y) =>
            {
                float d = Mathf.Clamp01(1f - Dist(x, y) / 0.5f);
                return new Color(1, 1, 1, d * d);
            });

            Forms = new Sprite[8];
            Forms[0] = Make("Cube", Res, Res, CubePixel);
            Forms[1] = Make("Ship", Res, Res, ShipPixel);
            Forms[2] = Make("Ball", Res, Res, BallPixel);
            Forms[3] = Make("Ufo", Res, Res, UfoPixel);
            Forms[4] = Make("Wave", Res, Res, WavePixel);
            Forms[5] = Make("Robot", Res, Res, RobotPixel);
            Forms[6] = Make("Spider", Res, Res, SpiderPixel);
            Forms[7] = Make("Swing", Res, Res, SwingPixel);
        }

        // Tọa độ chuẩn hóa: u, v trong [0,1], gốc ở góc dưới trái.
        delegate Color PixelFn(float u, float v);

        static Sprite Make(string name, int w, int h, PixelFn fn)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                // Siêu lấy mẫu 2×2 để mép mượt.
                Color c = default;
                for (int sy = 0; sy < 2; sy++)
                for (int sx = 0; sx < 2; sx++)
                    c += fn((x + 0.25f + sx * 0.5f) / w, (y + 0.25f + sy * 0.5f) / h);
                px[y * w + x] = c * 0.25f;
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), w);
            s.name = name;
            return s;
        }

        static float Dist(float u, float v) => Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f));
        static Color Disc(float u, float v, float r) => Dist(u, v) <= r ? Color.white : Color.clear;

        static Color RingPixel(float u, float v, float r, float t)
        {
            float d = Dist(u, v);
            return d <= r && d >= r - t ? Color.white : Color.clear;
        }

        static bool InBox(float u, float v, float x0, float y0, float x1, float y1) => u >= x0 && u <= x1 && v >= y0 && v <= y1;

        static Color BlockPixel(float u, float v)
        {
            const float b = 0.07f;
            bool border = u < b || v < b || u > 1 - b || v > 1 - b;
            if (border) return Color.white;
            // Ruột tối, có vệt sáng chéo nhẹ.
            float g = 0.08f + 0.06f * v;
            return new Color(g, g, g * 1.3f, 1f);
        }

        static Color SpikePixel(float u, float v)
        {
            // Tam giác đáy rộng 1, đỉnh ở giữa trên. Viền trắng, ruột tối.
            float half = 0.5f * (1f - v);
            float dx = Mathf.Abs(u - 0.5f);
            if (dx > half) return Color.clear;
            bool edge = half - dx < 0.07f || v < 0.06f;
            return edge ? Color.white : new Color(0.1f, 0.1f, 0.12f, 1f);
        }

        static Color SlopePixel(float u, float v)
        {
            // Tam giác vuông: cạnh huyền từ góc dưới trái lên góc trên phải, khối nằm dưới.
            if (v > u) return Color.clear;
            bool edge = u - v < 0.07f * 1.414f || v < 0.07f || u > 0.93f;
            if (edge) return Color.white;
            float g = 0.08f + 0.06f * v;
            return new Color(g, g, g * 1.3f, 1f);
        }

        static Color SawPixel(float u, float v)
        {
            float dx = u - 0.5f, dy = v - 0.5f;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Atan2(dy, dx);
            float teeth = 0.42f + 0.08f * Mathf.Abs(Mathf.Sin(a * 6f));
            if (d > teeth) return Color.clear;
            if (d < 0.08f) return Color.clear;
            if (d > teeth - 0.04f || d < 0.12f) return Color.white;
            return new Color(0.15f, 0.15f, 0.18f, 1f);
        }

        static Color PortalPixel(float u, float v)
        {
            // Hình elip đứng dạng vòng.
            float x = (u - 0.5f) / 0.5f;
            float y = (v - 0.5f) / 0.5f;
            float d = x * x + y * y;
            if (d > 1f) return Color.clear;
            float inner = (x / 0.62f) * (x / 0.62f) + (y / 0.9f) * (y / 0.9f);
            if (inner < 1f) return new Color(1, 1, 1, 0.15f);
            return Color.white;
        }

        static Color PadPixel(float u, float v)
        {
            float x = (u - 0.5f) / 0.5f;
            float d = x * x + v * v;
            return d <= 1f ? Color.white : Color.clear;
        }

        static Color ArrowPixel(float u, float v)
        {
            // Mũi tên chỉ sang phải trong vòng tròn.
            if (Dist(u, v) > 0.5f) return Color.clear;
            bool shaft = InBox(u, v, 0.2f, 0.42f, 0.6f, 0.58f);
            bool head = u >= 0.55f && u <= 0.85f && Mathf.Abs(v - 0.5f) <= (0.85f - u) * 0.9f;
            return shaft || head ? Color.white : new Color(1, 1, 1, 0.35f);
        }

        // ---- Icon người chơi: trắng = màu chính, xám = màu phụ (tô qua 2 lớp) ----

        static readonly Color Secondary = new Color(0.55f, 0.55f, 0.55f, 1f);

        static Color CubePixel(float u, float v)
        {
            if (u < 0.06f || v < 0.06f || u > 0.94f || v > 0.94f) return Color.black;
            if (InBox(u, v, 0.28f, 0.28f, 0.72f, 0.72f))
                return InBox(u, v, 0.34f, 0.34f, 0.66f, 0.66f) ? Secondary : Color.black;
            return Color.white;
        }

        static Color ShipPixel(float u, float v)
        {
            // Buồng lái: khối vuông nhỏ phía trên thân.
            if (InBox(u, v, 0.22f, 0.52f, 0.52f, 0.82f))
                return InBox(u, v, 0.27f, 0.57f, 0.47f, 0.77f) ? Secondary : Color.black;
            // Thân hình nêm hướng phải.
            if (u < 0.04f || u > 0.97f) return Color.clear;
            float top = Mathf.Lerp(0.56f, 0.4f, u);
            float bottom = Mathf.Lerp(0.14f, 0.3f, u);
            if (v < bottom || v > top) return Color.clear;
            if (v < bottom + 0.05f || v > top - 0.05f || u < 0.09f || u > 0.92f) return Color.black;
            return u > 0.6f ? Secondary : Color.white;
        }

        static Color BallPixel(float u, float v)
        {
            float d = Dist(u, v);
            if (d > 0.48f) return Color.clear;
            if (d > 0.43f) return Color.black;
            float a = Mathf.Atan2(v - 0.5f, u - 0.5f);
            return Mathf.Sin(a * 4f) > 0f ? Color.white : Secondary;
        }

        static Color UfoPixel(float u, float v)
        {
            float dome = Dist(u, (v - 0.15f));
            if (v > 0.5f && dome < 0.28f) return new Color(0.8f, 0.95f, 1f, 0.9f);
            float x = (u - 0.5f) / 0.5f;
            float y = (v - 0.4f) / 0.16f;
            if (x * x + y * y <= 1f) return x * x + y * y > 0.75f ? Color.black : Color.white;
            if (InBox(u, v, 0.3f, 0.12f, 0.7f, 0.28f)) return Secondary;
            return Color.clear;
        }

        static Color WavePixel(float u, float v)
        {
            // Tam giác nhọn hướng phải.
            float half = 0.45f * (1f - u);
            float dy = Mathf.Abs(v - 0.5f);
            if (dy > half || u < 0.05f) return Color.clear;
            if (half - dy < 0.07f) return Color.black;
            return u < 0.45f ? Color.white : Secondary;
        }

        static Color RobotPixel(float u, float v)
        {
            if (InBox(u, v, 0.2f, 0.4f, 0.8f, 0.95f))
            {
                if (InBox(u, v, 0.55f, 0.65f, 0.72f, 0.8f)) return Color.black;
                return InBox(u, v, 0.25f, 0.45f, 0.75f, 0.9f) ? Color.white : Color.black;
            }
            if (InBox(u, v, 0.25f, 0.05f, 0.4f, 0.4f) || InBox(u, v, 0.6f, 0.05f, 0.75f, 0.4f)) return Secondary;
            return Color.clear;
        }

        static Color SpiderPixel(float u, float v)
        {
            float d = Dist(u, v - 0.12f);
            if (d < 0.26f) return d > 0.22f ? Color.black : Color.white;
            // Chân
            for (int i = 0; i < 3; i++)
            {
                float lx = 0.15f + i * 0.35f;
                if (Mathf.Abs(u - lx) < 0.05f && v < 0.45f && v > 0.05f) return Secondary;
            }
            return Color.clear;
        }

        static Color SwingPixel(float u, float v)
        {
            float d = Dist(u, v);
            if (d < 0.3f) return d > 0.25f ? Color.black : Color.white;
            // Cánh trên dưới
            if (Mathf.Abs(u - 0.5f) < 0.3f && (Mathf.Abs(v - 0.88f) < 0.06f || Mathf.Abs(v - 0.12f) < 0.06f)) return Secondary;
            return Color.clear;
        }

        public Sprite FormSprite(Core.FormKind form) => Forms[Math.Min((int)form, Forms.Length - 1)];
    }
}
