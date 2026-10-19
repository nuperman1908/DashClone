using System;
using DashClone.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DashClone.Game
{
    /// <summary>
    /// Phần vẽ của editor trong game (FDD 5.2): object thật qua <see cref="LevelView"/> (thấy gì chơi nấy, kể cả khối ẩn),
    /// lớp phủ GL (lưới, vùng chọn, khung chọn, vạch trigger, biên level) và bản mờ 45% của cọ dưới con trỏ.
    /// </summary>
    public sealed class EditorCanvasView : IDisposable
    {
        static readonly Color GridMinor = new Color(1f, 1f, 1f, 0.07f);
        static readonly Color GridMajor = new Color(1f, 1f, 1f, 0.16f);
        static readonly Color SelectColor = new Color(0.49f, 1f, 0.31f, 1f);
        static readonly Color BoxFill = new Color(0.49f, 1f, 0.31f, 0.12f);
        static readonly Color TriggerLine = new Color(0.3f, 1f, 0.4f, 0.35f);
        static readonly Color BoundColor = new Color(1f, 0.35f, 0.3f, 0.7f);
        static readonly Color EraseColor = new Color(1f, 0.3f, 0.3f, 0.9f);
        const float GhostAlpha = 0.45f;

        readonly LevelView _levelView;
        readonly ObjectVisuals _visuals;
        readonly Material _material;
        readonly SpriteRenderer _ghost;
        readonly LevelObject _ghostObj = new LevelObject(ObjectType.Block, 0f, 0f);

        EditorToolController _tools;
        EditorCamera _camera;
        PhysicsConfig _config;
        int _boundRevision = -1;

        /// <summary>Con trỏ đang nằm trên canvas (không trên UI); tắt bản mờ khi ra ngoài.</summary>
        public bool PointerOnCanvas;
        public bool ShowGrid = true;
        public int BakeFailures { get; private set; }

        public EditorCanvasView(Transform parent, LevelView levelView, ObjectVisuals visuals, Material material)
        {
            _levelView = levelView;
            _visuals = visuals;
            _material = material;
            var go = new GameObject("EditorGhost");
            go.transform.SetParent(parent, false);
            _ghost = go.AddComponent<SpriteRenderer>();
            if (material != null) _ghost.sharedMaterial = material;
            _ghost.sortingOrder = 60;
            go.SetActive(false);
            RenderPipelineManager.endCameraRendering += OnEndCamera;
        }

        public void Dispose() => RenderPipelineManager.endCameraRendering -= OnEndCamera;

        public void Bind(EditorToolController tools, EditorCamera camera, PhysicsConfig config)
        {
            _tools = tools;
            _camera = camera;
            _config = config;
            _boundRevision = -1;
            _levelView.ShowEditorOnly = true;
        }

        public void Unbind()
        {
            _tools = null;
            _camera = null;
            _ghost.gameObject.SetActive(false);
            _levelView.ReleaseAll();
        }

        public void Render(float time)
        {
            if (_tools == null) return;
            var model = _tools.Model;
            if (model.Revision != _boundRevision)
            {
                _boundRevision = model.Revision;
                Rebake(model.Level);
            }
            var v = _camera.View;
            _levelView.UpdateWindow(v.LeftX, v.RightX, null, time);
            UpdateGhost();
        }

        /// <summary>Bake lại khi level đổi. Level đang sửa dở có thể có dữ liệu lạ; lỗi bake thì giữ hình cũ.</summary>
        void Rebake(LevelData level)
        {
            try
            {
                var baked = LevelBaker.Bake(level, _config);
                _levelView.Bind(baked, _camera.View.Width);
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is FormatException || e is IndexOutOfRangeException)
            {
                BakeFailures++;
                Debug.LogWarning("Không vẽ được level đang sửa: " + e.Message);
            }
        }

        void UpdateGhost()
        {
            bool show = PointerOnCanvas && _tools.ShowGhost && _visuals.Has(_tools.Brush);
            if (_ghost.gameObject.activeSelf != show) _ghost.gameObject.SetActive(show);
            if (!show) return;
            ref readonly var def = ref _visuals.Get(_tools.Brush);
            _ghostObj.Type = _tools.Brush;
            _ghostObj.X = _tools.GhostX;
            _ghostObj.Y = _tools.GhostY;
            float rot = _tools.BrushRot;
            bool fx = _tools.BrushFlipX, fy = _tools.BrushFlipY;
            if (EditorQueries.IsSlope(_tools.Brush)) EditorQueries.NormalizeSlope(ref rot, ref fx, ref fy);
            _ghostObj.Rot = rot;
            _ghostObj.FlipX = fx;
            _ghostObj.FlipY = fy;
            _ghostObj.Scale = _tools.BrushScale;
            _ghost.sprite = def.Sprite;
            _ghost.color = def.Color.WithAlpha(def.Color.a * GhostAlpha);
            LevelView.Pose(_ghost.transform, def, _ghostObj);
        }

        // ------------------------------------------------------------ Lớp phủ GL

        void OnEndCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (_tools == null || _material == null || cam != _camera.Camera) return;
            var v = _camera.View;
            _material.SetPass(0);
            GL.PushMatrix();
            GL.LoadProjectionMatrix(cam.projectionMatrix);
            GL.modelview = cam.worldToCameraMatrix;

            GL.Begin(GL.LINES);
            if (ShowGrid) DrawGrid(v);
            DrawBounds(v);
            DrawTriggerLines(v);
            DrawSelection(v);
            if (_tools.BoxActive) Rect(_tools.BoxMinX, _tools.BoxMinY, _tools.BoxMaxX, _tools.BoxMaxY, SelectColor);
            if (PointerOnCanvas && _tools.Tool == EditorTool.Erase)
                Rect(_tools.CursorX - 0.5f, _tools.CursorY - 0.5f, _tools.CursorX + 0.5f, _tools.CursorY + 0.5f, EraseColor);
            GL.End();

            if (_tools.BoxActive)
            {
                GL.Begin(GL.QUADS);
                GL.Color(BoxFill);
                GL.Vertex3(_tools.BoxMinX, _tools.BoxMinY, 0f);
                GL.Vertex3(_tools.BoxMinX, _tools.BoxMaxY, 0f);
                GL.Vertex3(_tools.BoxMaxX, _tools.BoxMaxY, 0f);
                GL.Vertex3(_tools.BoxMaxX, _tools.BoxMinY, 0f);
                GL.End();
            }
            GL.PopMatrix();
        }

        void DrawGrid(EditorViewport v)
        {
            // Zoom xa thì chỉ vẽ mỗi 5 block để lưới không thành mảng xám.
            int step = v.Width > 64f ? 5 : 1;
            float bottom = Mathf.Max(0f, v.BottomY);
            int x0 = Mathf.FloorToInt(v.LeftX / step) * step, x1 = Mathf.CeilToInt(v.RightX);
            for (int x = x0; x <= x1; x += step)
            {
                GL.Color(x % 10 == 0 ? GridMajor : GridMinor);
                GL.Vertex3(x, bottom, 0f);
                GL.Vertex3(x, v.TopY, 0f);
            }
            int y0 = Mathf.Max(0, Mathf.FloorToInt(bottom / step) * step), y1 = Mathf.CeilToInt(v.TopY);
            for (int y = y0; y <= y1; y += step)
            {
                GL.Color(y % 10 == 0 ? GridMajor : GridMinor);
                GL.Vertex3(v.LeftX, y, 0f);
                GL.Vertex3(v.RightX, y, 0f);
            }
        }

        void DrawBounds(EditorViewport v)
        {
            GL.Color(BoundColor);
            float max = EditorToolController.MaxUserLength;
            if (v.LeftX <= 0f && v.RightX >= 0f) { GL.Vertex3(0f, v.BottomY, 0f); GL.Vertex3(0f, v.TopY, 0f); }
            if (v.LeftX <= max && v.RightX >= max) { GL.Vertex3(max, v.BottomY, 0f); GL.Vertex3(max, v.TopY, 0f); }
        }

        void DrawTriggerLines(EditorViewport v)
        {
            var objs = _tools.Model.Level.Objects;
            GL.Color(TriggerLine);
            for (int i = 0; i < objs.Count; i++)
            {
                var o = objs[i];
                if (o.X < v.LeftX || o.X > v.RightX || ObjectRegistry.CategoryOf(o.Type) != ObjectCategory.Script) continue;
                GL.Vertex3(o.X, Mathf.Max(0f, v.BottomY), 0f);
                GL.Vertex3(o.X, v.TopY, 0f);
            }
        }

        void DrawSelection(EditorViewport v)
        {
            var sel = _tools.Model.Selection;
            for (int i = 0; i < sel.Count; i++)
            {
                var o = sel[i];
                if (o.Type == ObjectType.FinishLine)
                {
                    if (o.X < v.LeftX - 1f || o.X > v.RightX + 1f) continue;
                    Rect(o.X - 0.5f, 0f, o.X + 0.5f, v.TopY, SelectColor);
                    continue;
                }
                float hw = 0.5f, hh = 0.5f;
                if (_visuals.Has(o.Type))
                {
                    var size = _visuals.Get(o.Type).Size;
                    bool swap = Mathf.Abs(Mathf.Repeat(o.Rot, 180f) - 90f) < 1f;
                    hw = Mathf.Max(0.5f, (swap ? size.y : size.x) * 0.5f);
                    hh = Mathf.Max(0.5f, (swap ? size.x : size.y) * 0.5f);
                }
                float s = o.Scale <= 0f ? 1f : o.Scale;
                hw *= s; hh *= s;
                if (o.X + hw < v.LeftX || o.X - hw > v.RightX) continue;
                Rect(o.X - hw, o.Y - hh, o.X + hw, o.Y + hh, SelectColor);
            }
        }

        static void Rect(float x0, float y0, float x1, float y1, Color c)
        {
            GL.Color(c);
            GL.Vertex3(x0, y0, 0f); GL.Vertex3(x1, y0, 0f);
            GL.Vertex3(x1, y0, 0f); GL.Vertex3(x1, y1, 0f);
            GL.Vertex3(x1, y1, 0f); GL.Vertex3(x0, y1, 0f);
            GL.Vertex3(x0, y1, 0f); GL.Vertex3(x0, y0, 0f);
        }
    }
}
