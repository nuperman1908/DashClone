using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Camera theo người chơi (GDD 7): x cố định ở 1/3 màn hình từ trái, y theo vùng đệm có làm mượt,
    /// khóa y vào vùng chơi khi form có biên, mirror portal đảo hình ảnh trái phải.
    /// </summary>
    public sealed class CameraRig
    {
        public float ViewWidth = 20f;
        /// <summary>Tâm camera không thấp hơn mức này (để sàn nằm ở phần dưới màn hình).</summary>
        public float MinCenterY = 4f;
        public float PaddingUp = 2f;
        public float PaddingDown = 2.5f;
        public float Easing = 6f;
        /// <summary>Độ lệch dọc thêm vào (trigger Camera).</summary>
        public float ExtraOffsetY;
        /// <summary>Độ lệch ngang thêm vào (trigger Camera Offset).</summary>
        public float ExtraOffsetX;
        /// <summary>
        /// Camera Static: tâm khung nhìn trộn từ vị trí bám người chơi sang (StaticX, StaticY) theo trọng số 0..1 từng trục.
        /// 0 là bám người chơi như thường; hai trục độc lập để khóa riêng X hoặc Y.
        /// </summary>
        public float StaticX, StaticY, StaticBlendX, StaticBlendY;
        /// <summary>Độ rung thêm vào vị trí camera (trigger Shake), đặt lại mỗi khung từ mô phỏng.</summary>
        public float ShakeX, ShakeY;

        readonly Camera _cam;
        float _y;
        float _mirror = 1f;

        public Camera Camera => _cam;
        /// <summary>Tâm khung nhìn khung hình trước, chưa cộng lệch và rung (trigger Camera Static lấy làm điểm đóng băng).</summary>
        public float CenterX { get; private set; }
        public float CenterY { get; private set; }

        public CameraRig(Camera cam)
        {
            _cam = cam;
            _cam.orthographic = true;
            _cam.transform.position = new Vector3(0f, MinCenterY, -10f);
            _y = MinCenterY;
        }

        public float HalfWidth => ViewWidth * 0.5f;
        public float HalfHeight => _cam.orthographicSize;
        public float LeftX => _cam.transform.position.x - HalfWidth;
        public float RightX => _cam.transform.position.x + HalfWidth;
        /// <summary>Chiều cao vùng nhìn theo tỉ lệ màn hình hiện tại (orthographicSize chỉ cập nhật sau lần Apply đầu).</summary>
        public float ViewHeight => ViewWidth / Mathf.Max(0.1f, _cam.aspect);

        /// <summary>Hình chữ nhật thế giới camera đang nhìn (dùng cắt object ngoài màn hình).</summary>
        public ViewRange Range
        {
            get
            {
                var p = _cam.transform.position;
                return new ViewRange(p.x - HalfWidth, p.y - HalfHeight, p.x + HalfWidth, p.y + HalfHeight);
            }
        }

        /// <summary>Đặt lại ngay (bắt đầu lượt, hồi sinh) không làm mượt.</summary>
        public void Snap(in PlayerState p, bool mirrored)
        {
            _y = TargetY(p, Mathf.Max(MinCenterY, p.Y));
            _mirror = mirrored ? -1f : 1f;
            Apply(p.X);
        }

        public void Follow(in PlayerState p, float renderX, float renderY, bool mirrored, int direction, float dt)
        {
            float target = TargetY(p, renderY);
            float k = 1f - Mathf.Exp(-Easing * dt);
            _y = Mathf.Lerp(_y, target, k);

            float m = mirrored ? -1f : 1f;
            _mirror = Mathf.MoveTowards(_mirror, m, dt * 5f);
            Apply(renderX, direction);
        }

        float TargetY(in PlayerState p, float y)
        {
            float half = _cam.orthographicSize;
            if (p.HasCorridor)
            {
                // Khóa vào vùng chơi; nếu vùng cao hơn màn hình thì vẫn theo người chơi trong vùng.
                float mid = (p.CorridorBottom + p.CorridorTop) * 0.5f;
                float span = (p.CorridorTop - p.CorridorBottom) * 0.5f;
                if (span + 0.5f <= half)
                    return mid;
                return Mathf.Clamp(y, p.CorridorBottom + half - 0.5f, p.CorridorTop - half + 0.5f);
            }
            float t = _y;
            if (y > t + PaddingUp) t = y - PaddingUp;
            if (y < t - PaddingDown) t = y + PaddingDown;
            return Mathf.Max(t, MinCenterY);
        }

        void Apply(float playerX, int direction = 1)
        {
            float aspect = Mathf.Max(0.1f, _cam.aspect);
            _cam.orthographicSize = ViewWidth / aspect * 0.5f;
            // Người chơi ở 1/3 màn hình phía sau hướng chạy.
            float lead = ViewWidth / 6f * direction;
            CenterX = Mathf.Lerp(playerX + lead, StaticX, StaticBlendX);
            CenterY = Mathf.Lerp(_y, StaticY, StaticBlendY);
            _cam.transform.position = new Vector3(CenterX + ExtraOffsetX + ShakeX, CenterY + ExtraOffsetY + ShakeY, -10f);

            _cam.ResetProjectionMatrix();
            if (Mathf.Abs(_mirror - 1f) > 0.001f)
            {
                float sx = Mathf.Abs(_mirror) < 0.05f ? 0.05f * Mathf.Sign(_mirror == 0 ? 1 : _mirror) : _mirror;
                _cam.projectionMatrix = Matrix4x4.Scale(new Vector3(sx, 1f, 1f)) * _cam.projectionMatrix;
            }
        }
    }
}
