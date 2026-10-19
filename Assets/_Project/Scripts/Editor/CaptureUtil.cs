using System.IO;
using DashClone.Game;
using UnityEngine;

namespace DashClone.EditorTools
{
    /// <summary>
    /// Chụp khung hình game (cả UI) ra PNG mà không cần Game view đang được focus.
    /// Dùng cho kiểm tra trực quan tự động và tài liệu.
    /// </summary>
    public static class CaptureUtil
    {
        public static string Capture(string path, int width = 1280, int height = 720)
        {
            var app = GameApp.Instance;
            var cam = Camera.main;
            if (cam == null) return "Không có camera";

            var canvas = app != null ? app.GetComponentInChildren<Canvas>(true) : null;
            var prevMode = canvas != null ? canvas.renderMode : RenderMode.ScreenSpaceOverlay;
            if (canvas != null)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 1f;
            }

            var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            cam.targetTexture = rt;
            if (app != null) app.AdvanceFrame(0f); // tính lại camera theo tỉ lệ ảnh
            Canvas.ForceUpdateCanvases();
            cam.Render();

            var prevActive = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = prevActive;

            cam.targetTexture = prevTarget;
            RenderTexture.ReleaseTemporary(rt);
            if (canvas != null) canvas.renderMode = prevMode;

            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return path;
        }
    }
}
