using System;

namespace DashClone.Core
{
    /// <summary>
    /// Vùng nhìn của editor trong game (FDD F6): tâm, độ rộng theo block, kéo, zoom quanh con trỏ, giới hạn.
    /// Toán thuần để test bằng dotnet; lớp Game chỉ chép kết quả sang Camera.
    /// </summary>
    public sealed class EditorViewport
    {
        public const float MinWidth = 6f;
        public const float MaxWidth = 160f;
        public const float DefaultWidth = 32f;
        /// <summary>Cho phép thấy dưới sàn tối đa bấy nhiêu block.</summary>
        public const float BelowGround = 4f;
        public const float MaxCenterY = 200f;

        public float CenterX;
        public float CenterY;
        public float Width = DefaultWidth;
        /// <summary>Rộng chia cao của màn hình.</summary>
        public float Aspect = 16f / 9f;
        /// <summary>Giới hạn phải của vùng sửa (chiều dài level người dùng).</summary>
        public float MaxX = EditorToolController.MaxUserLength;

        public float Height => Width / Math.Max(0.1f, Aspect);
        public float LeftX => CenterX - Width * 0.5f;
        public float RightX => CenterX + Width * 0.5f;
        public float BottomY => CenterY - Height * 0.5f;
        public float TopY => CenterY + Height * 0.5f;

        /// <summary>Vùng nhìn dưới dạng hình chữ nhật thế giới, dùng cắt object ngoài màn hình.</summary>
        public ViewRange Range => new ViewRange(LeftX, BottomY, RightX, TopY);

        public EditorViewport() { FocusX(0f); }

        /// <summary>Điểm thế giới tại tọa độ chuẩn hóa (0..1, gốc dưới-trái) của màn hình.</summary>
        public void ToWorld(float u, float v, out float x, out float y)
        {
            x = LeftX + u * Width;
            y = BottomY + v * Height;
        }

        /// <summary>Số block ứng với một pixel khi màn hình rộng <paramref name="screenWidthPx"/>.</summary>
        public float BlocksPerPixel(float screenWidthPx) => Width / Math.Max(1f, screenWidthPx);

        public void Pan(float dx, float dy)
        {
            CenterX += dx;
            CenterY += dy;
            Clamp();
        }

        /// <summary>Đổi độ rộng theo hệ số (nhỏ hơn 1 là phóng to), giữ điểm (x, y) đứng yên trên màn hình.</summary>
        public void ZoomAt(float factor, float x, float y)
        {
            if (!(factor > 0f) || float.IsInfinity(factor)) return;
            float w = Math.Min(MaxWidth, Math.Max(MinWidth, Width * factor));
            float k = w / Width;
            CenterX = x - (x - CenterX) * k;
            CenterY = y - (y - CenterY) * k;
            Width = w;
            Clamp();
        }

        /// <summary>Đưa x vào khoảng 1/4 bên trái màn hình, sàn ở phần dưới.</summary>
        public void FocusX(float x)
        {
            CenterX = x + Width * 0.25f;
            CenterY = Height * 0.5f - 2f;
            Clamp();
        }

        public void Clamp()
        {
            if (float.IsNaN(Width) || float.IsInfinity(Width)) Width = DefaultWidth;
            Width = Math.Min(MaxWidth, Math.Max(MinWidth, Width));
            if (float.IsNaN(CenterX) || float.IsInfinity(CenterX)) CenterX = 0f;
            if (float.IsNaN(CenterY) || float.IsInfinity(CenterY)) CenterY = 0f;
            float halfW = Width * 0.5f;
            CenterX = Math.Min(MaxX + halfW, Math.Max(-halfW * 0.5f, CenterX));
            float minY = Height * 0.5f - BelowGround;
            CenterY = Math.Min(MaxCenterY, Math.Max(minY, CenterY));
        }
    }
}
