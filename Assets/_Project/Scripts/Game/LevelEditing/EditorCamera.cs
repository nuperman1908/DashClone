using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>Camera tự do của editor (FDD F6): chép <see cref="EditorViewport"/> sang Camera, đổi pixel ↔ thế giới.</summary>
    public sealed class EditorCamera
    {
        /// <summary>Mỗi nấc lăn chuột đổi độ rộng theo hệ số này.</summary>
        public const float ZoomPerNotch = 0.85f;

        readonly CameraRig _rig;

        public EditorViewport View { get; } = new EditorViewport();
        public Camera Camera => _rig.Camera;

        public EditorCamera(CameraRig rig) { _rig = rig; }

        Rect PixelRect => _rig.Camera.pixelRect;

        public void Apply()
        {
            var cam = _rig.Camera;
            View.Aspect = Mathf.Max(0.1f, cam.aspect);
            View.Clamp();
            cam.orthographic = true;
            cam.ResetProjectionMatrix();
            cam.orthographicSize = View.Height * 0.5f;
            cam.transform.position = new Vector3(View.CenterX, View.CenterY, -10f);
            // WorldView đọc độ rộng từ CameraRig.
            _rig.ViewWidth = View.Width;
            _rig.ExtraOffsetY = 0f;
        }

        public Vector2 ScreenToWorld(Vector2 screen)
        {
            var r = PixelRect;
            View.ToWorld((screen.x - r.x) / Mathf.Max(1f, r.width), (screen.y - r.y) / Mathf.Max(1f, r.height), out float x, out float y);
            return new Vector2(x, y);
        }

        /// <summary>Kéo nội dung theo con trỏ: con trỏ đi sang phải thì camera lùi sang trái.</summary>
        public void PanPixels(Vector2 deltaPx)
        {
            float k = View.BlocksPerPixel(PixelRect.width);
            View.Pan(-deltaPx.x * k, -deltaPx.y * k);
        }

        public void ZoomAtScreen(float notches, Vector2 screen)
        {
            var w = ScreenToWorld(screen);
            View.ZoomAt(Mathf.Pow(ZoomPerNotch, notches), w.x, w.y);
        }
    }
}
