using System;
using System.Collections.Generic;
using DashClone.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DashClone.Game
{
    /// <summary>
    /// Phần vẽ của editor trong game (FDD 5.2): object thật qua <see cref="LevelView"/> (thấy gì chơi nấy, kể cả khối ẩn),
    /// lưới dạng mesh (trên hoặc dưới object, F26), lớp phủ GL (F10, F11: hitbox, vạch trigger, nối trigger → group,
    /// viền theo group, vùng chọn, khung chọn, biên level, điểm xuất phát, đường đi và điểm chết của lượt thử, vạch nhịp,
    /// dạng sóng) và bản mờ 45% của cọ dưới con trỏ.
    /// </summary>
    public sealed class EditorCanvasView : IDisposable
    {
        static readonly Color GridMinor = new Color(1f, 1f, 1f, 0.07f);
        static readonly Color GridMajor = new Color(1f, 1f, 1f, 0.16f);
        static readonly Color SelectColor = new Color(0.49f, 1f, 0.31f, 1f);
        static readonly Color BoxFill = new Color(0.49f, 1f, 0.31f, 0.12f);
        static readonly Color TriggerLine = new Color(0.3f, 1f, 0.4f, 0.35f);
        static readonly Color LinkColor = new Color(0.3f, 1f, 1f, 0.9f);
        static readonly Color BoundColor = new Color(1f, 0.35f, 0.3f, 0.7f);
        static readonly Color EraseColor = new Color(1f, 0.3f, 0.3f, 0.9f);
        static readonly Color StartColor = new Color(0.4f, 1f, 0.5f, 0.9f);
        static readonly Color PathColor = new Color(1f, 1f, 1f, 0.35f);
        static readonly Color ClickColor = new Color(1f, 0.9f, 0.3f, 0.9f);
        static readonly Color DeathColor = new Color(1f, 0.3f, 0.3f, 0.75f);
        static readonly Color GuideColor = new Color(1f, 0.85f, 0.2f, 0.75f);
        static readonly Color BeatColor = new Color(1f, 1f, 1f, 0.12f);
        static readonly Color WaveColor = new Color(0.5f, 0.8f, 1f, 0.35f);
        static readonly Color PlayheadColor = new Color(1f, 0.4f, 0.8f, 0.9f);
        const float GhostAlpha = 0.45f;

        readonly LevelView _levelView;
        readonly ObjectVisuals _visuals;
        readonly Material _material;
        readonly SpriteRenderer _ghost;
        readonly LevelObject _ghostObj = new LevelObject(ObjectType.Block, 0f, 0f);
        readonly MeshRenderer _gridRenderer;
        readonly Mesh _gridMesh;
        readonly List<Vector3> _gridVerts = new List<Vector3>();
        readonly List<Color> _gridColors = new List<Color>();
        readonly List<int> _gridIdx = new List<int>();
        (int, int, int, int, int) _gridKey;

        EditorToolController _tools;
        EditorCamera _camera;
        PhysicsConfig _config;
        BakedLevel _baked;
        int _bakedRevision = -1;
        bool _bakedHideZones, _bakedHideTriggers;

        /// <summary>Con trỏ đang nằm trên canvas (không trên UI); tắt bản mờ khi ra ngoài.</summary>
        public bool PointerOnCanvas;
        public int BakeFailures { get; private set; }
        public int BakeCount { get; private set; }
        /// <summary>Dấu vết lượt thử gần nhất (E5).</summary>
        public PlaytestTrace Trace;
        /// <summary>x của vạch nhịp người chơi gõ và của nhịp theo BPM (E9, F24); null = không vẽ.</summary>
        public float[] GuideXs, BeatXs;
        /// <summary>Dạng sóng (E11): x và biên độ 0..1 từng mẫu; null = không vẽ.</summary>
        public float[] WaveXs, WaveAmps;
        /// <summary>Vạch đang phát nhạc theo camera; NaN = không vẽ.</summary>
        public float PlayheadX = float.NaN;
        /// <summary>Đặt lại khi tắt overlay (ẩn lưới/UI khi chơi thử...).</summary>
        public bool OverlaysEnabled = true;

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

            var grid = new GameObject("EditorGrid");
            grid.transform.SetParent(parent, false);
            _gridMesh = new Mesh { name = "EditorGrid" };
            _gridMesh.MarkDynamic();
            grid.AddComponent<MeshFilter>().sharedMesh = _gridMesh;
            _gridRenderer = grid.AddComponent<MeshRenderer>();
            if (material != null) _gridRenderer.sharedMaterial = material;
            _gridRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _gridRenderer.receiveShadows = false;
            grid.SetActive(false);

            RenderPipelineManager.endCameraRendering += OnEndCamera;
        }

        public void Dispose()
        {
            RenderPipelineManager.endCameraRendering -= OnEndCamera;
            if (_gridMesh != null) UnityEngine.Object.Destroy(_gridMesh);
        }

        public BakedLevel Baked => _baked;

        public void Bind(EditorToolController tools, EditorCamera camera, PhysicsConfig config)
        {
            _tools = tools;
            _camera = camera;
            _config = config;
            _bakedRevision = -1;
            _levelView.ShowEditorOnly = true;
        }

        public void Unbind()
        {
            _tools = null;
            _camera = null;
            _baked = null;
            _ghost.gameObject.SetActive(false);
            _gridRenderer.gameObject.SetActive(false);
            _levelView.ReleaseAll();
        }

        /// <summary>Buộc bake lại ở frame tới (đổi cài đặt hiển thị).</summary>
        public void Invalidate() => _bakedRevision = -1;

        public void Render(float time)
        {
            if (_tools == null) return;
            var model = _tools.Model;
            bool hideZones = !EditorSettings.ShowHiddenBlocks, hideTriggers = !EditorSettings.ShowTriggers;
            if (model.ContentRevision != _bakedRevision || hideZones != _bakedHideZones || hideTriggers != _bakedHideTriggers)
            {
                _bakedRevision = model.ContentRevision;
                _bakedHideZones = hideZones;
                _bakedHideTriggers = hideTriggers;
                Rebake(model, hideZones, hideTriggers);
            }
            _levelView.ShowEditorOnly = true;
            var v = _camera.View;
            _levelView.UpdateWindow(v.LeftX, v.RightX, null, time);
            UpdateGrid(v);
            UpdateGhost();
        }

        /// <summary>Bake lại khi level đổi. Level đang sửa dở có thể có dữ liệu lạ; lỗi bake thì giữ hình cũ.</summary>
        void Rebake(LevelEditModel model, bool hideZones, bool hideTriggers)
        {
            var level = model.Level;
            bool filter = hideZones || hideTriggers || model.HiddenLayers.Count > 0;
            if (filter)
            {
                var shown = new LevelData();
                shown.CopyMetaFrom(level);
                shown.Objects = level.Objects.FindAll(o =>
                {
                    var c = ObjectRegistry.CategoryOf(o.Type);
                    if (hideZones && c == ObjectCategory.Zone) return false;
                    if (hideTriggers && c == ObjectCategory.Script) return false;
                    return !model.IsLayerHidden(o.Layer);
                });
                level = shown;
            }
            try
            {
                _baked = LevelBaker.Bake(level, _config);
                _levelView.Bind(_baked, _camera.View.Width);
                BakeCount++;
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is FormatException || e is IndexOutOfRangeException)
            {
                BakeFailures++;
                Debug.LogWarning("Không vẽ được level đang sửa: " + e.Message);
            }
        }

        void UpdateGhost()
        {
            bool show = PointerOnCanvas && OverlaysEnabled && _tools.ShowGhost && !_tools.PickArmed && _visuals.Has(_tools.Brush);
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
            _ghostObj.Scale = ParamSchema.SupportsScale(_tools.Brush) ? _tools.BrushScale : 1f;
            _ghost.sprite = def.Sprite;
            _ghost.color = def.Color.WithAlpha(Mathf.Max(0.2f, def.Color.a) * GhostAlpha);
            LevelView.Pose(_ghost.transform, def, _ghostObj);
        }

        // ------------------------------------------------------------ Lưới (mesh)

        void UpdateGrid(EditorViewport v)
        {
            bool show = EditorSettings.ShowGrid && OverlaysEnabled;
            if (_gridRenderer.gameObject.activeSelf != show) _gridRenderer.gameObject.SetActive(show);
            if (!show) return;
            _gridRenderer.sortingOrder = EditorSettings.GridOnTop ? 100 : 4;
            // Zoom xa thì chỉ vẽ mỗi 5 block để lưới không thành mảng xám.
            int step = v.Width > 64f ? 5 : 1;
            float bottom = Mathf.Max(0f, v.BottomY);
            int x0 = Mathf.FloorToInt(v.LeftX / step) * step - step, x1 = Mathf.CeilToInt(v.RightX) + step;
            int y0 = Mathf.Max(0, Mathf.FloorToInt(bottom / step) * step), y1 = Mathf.CeilToInt(v.TopY) + step;
            var key = (x0, x1, y0, y1, step);
            if (key.Equals(_gridKey)) return;
            _gridKey = key;
            _gridVerts.Clear();
            _gridColors.Clear();
            _gridIdx.Clear();
            for (int x = x0; x <= x1; x += step) GridLine(new Vector3(x, y0, 0f), new Vector3(x, y1, 0f), x % 10 == 0 ? GridMajor : GridMinor);
            for (int y = y0; y <= y1; y += step) GridLine(new Vector3(x0, y, 0f), new Vector3(x1, y, 0f), y % 10 == 0 ? GridMajor : GridMinor);
            _gridMesh.Clear();
            _gridMesh.SetVertices(_gridVerts);
            _gridMesh.SetColors(_gridColors);
            _gridMesh.SetIndices(_gridIdx, MeshTopology.Lines, 0);
        }

        void GridLine(Vector3 a, Vector3 b, Color c)
        {
            _gridIdx.Add(_gridVerts.Count);
            _gridVerts.Add(a);
            _gridColors.Add(c);
            _gridIdx.Add(_gridVerts.Count);
            _gridVerts.Add(b);
            _gridColors.Add(c);
        }

        // ------------------------------------------------------------ Lớp phủ GL

        void OnEndCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (_tools == null || _material == null || _camera == null || cam != _camera.Camera || !OverlaysEnabled) return;
            var v = _camera.View;
            _material.SetPass(0);
            GL.PushMatrix();
            GL.LoadProjectionMatrix(cam.projectionMatrix);
            GL.modelview = cam.worldToCameraMatrix;

            if (WaveXs != null && WaveAmps != null) DrawWave(v);

            GL.Begin(GL.LINES);
            DrawBounds(v);
            DrawBeats(v);
            if (EditorSettings.ShowTriggerLines) DrawTriggerLines(v);
            if (EditorSettings.ShowHitboxes && _baked != null) HitboxView.DrawObjects(_baked.Objects, v.LeftX - 2f, v.RightX + 2f);
            if (EditorSettings.ShowGroupColors) DrawGroupColors(v);
            DrawStartPos(v);
            if (Trace != null && EditorSettings.ShowPath) DrawTrace(v);
            DrawSelection(v);
            if (EditorSettings.ShowGroupLinks) DrawGroupLinks();
            if (_tools.BoxActive) Rect(_tools.BoxMinX, _tools.BoxMinY, _tools.BoxMaxX, _tools.BoxMaxY, SelectColor);
            if (PointerOnCanvas && (_tools.Tool == EditorTool.Erase || _tools.PickArmed))
                Rect(_tools.CursorX - 0.5f, _tools.CursorY - 0.5f, _tools.CursorX + 0.5f, _tools.CursorY + 0.5f, _tools.PickArmed ? LinkColor : EraseColor);
            if (!float.IsNaN(PlayheadX)) VLine(PlayheadX, v, PlayheadColor);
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

        static void VLine(float x, EditorViewport v, Color c)
        {
            if (x < v.LeftX || x > v.RightX) return;
            GL.Color(c);
            GL.Vertex3(x, Mathf.Max(0f, v.BottomY), 0f);
            GL.Vertex3(x, v.TopY, 0f);
        }

        void DrawBounds(EditorViewport v)
        {
            VLine(0f, v, BoundColor);
            VLine(EditorToolController.MaxUserLength, v, BoundColor);
        }

        void DrawBeats(EditorViewport v)
        {
            if (BeatXs != null && v.Width < 120f)
                foreach (float x in BeatXs) VLine(x, v, BeatColor);
            if (GuideXs != null)
                foreach (float x in GuideXs) VLine(x, v, GuideColor);
        }

        void DrawWave(EditorViewport v)
        {
            float baseY = Mathf.Max(0f, v.BottomY) + 0.2f;
            float h = Mathf.Min(3f, v.Height * 0.15f);
            GL.Begin(GL.QUADS);
            GL.Color(WaveColor);
            int n = Mathf.Min(WaveXs.Length, WaveAmps.Length);
            int i = LowerBound(WaveXs, n, v.LeftX - 1f);
            float stepX = Mathf.Max(0.02f, v.Width / 1200f);
            float lastX = float.NegativeInfinity;
            for (; i < n - 1 && WaveXs[i] <= v.RightX + 1f; i++)
            {
                float x = WaveXs[i];
                if (x - lastX < stepX) continue; // zoom xa: bớt cột
                lastX = x;
                float a = Mathf.Clamp01(WaveAmps[i]) * h;
                float w = Mathf.Max(stepX, WaveXs[i + 1] - x);
                GL.Vertex3(x, baseY, 0f);
                GL.Vertex3(x, baseY + a, 0f);
                GL.Vertex3(x + w, baseY + a, 0f);
                GL.Vertex3(x + w, baseY, 0f);
            }
            GL.End();
        }

        static int LowerBound(float[] a, int n, float x)
        {
            int lo = 0, hi = n;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (a[mid] < x) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        void DrawTriggerLines(EditorViewport v)
        {
            if (!EditorSettings.ShowTriggers) return;
            var objs = _tools.Model.Level.Objects;
            for (int i = 0; i < objs.Count; i++)
            {
                var o = objs[i];
                if (o.X < v.LeftX || o.X > v.RightX || ObjectRegistry.CategoryOf(o.Type) != ObjectCategory.Script) continue;
                VLine(o.X, v, TriggerLine);
            }
        }

        static Color GroupColor(int g) => Color.HSVToRGB(Mathf.Repeat(g * 0.618034f, 1f), 0.75f, 1f);

        void DrawGroupColors(EditorViewport v)
        {
            var objs = _tools.Model.Level.Objects;
            for (int i = 0; i < objs.Count; i++)
            {
                var o = objs[i];
                if (o.GroupIds == null || o.GroupIds.Length == 0 || o.X < v.LeftX - 2f || o.X > v.RightX + 2f) continue;
                HalfSize(o, out float hw, out float hh);
                for (int k = 0; k < o.GroupIds.Length && k < 3; k++)
                {
                    float pad = 0.06f * (k + 1);
                    Rect(o.X - hw - pad, o.Y - hh - pad, o.X + hw + pad, o.Y + hh + pad, GroupColor(o.GroupIds[k]));
                }
            }
        }

        /// <summary>Trigger đang chọn: nét đứt tới mọi object trong group đích (FDD 4.3, F10).</summary>
        void DrawGroupLinks()
        {
            var sel = _tools.Model.Selection;
            int drawn = 0;
            for (int i = 0; i < sel.Count && drawn < 2000; i++)
            {
                var t = sel[i];
                int g = EditorQueries.TargetOf(t);
                if (g <= 0) continue;
                foreach (var m in EditorQueries.InGroup(_tools.Model.Level, g))
                {
                    if (++drawn > 2000) break;
                    Dashed(new Vector2(t.X, t.Y), new Vector2(m.X, m.Y), LinkColor);
                }
            }
        }

        static void Dashed(Vector2 a, Vector2 b, Color c)
        {
            GL.Color(c);
            float len = Vector2.Distance(a, b);
            int n = Mathf.Clamp(Mathf.CeilToInt(len / 0.5f), 1, 400);
            for (int k = 0; k < n; k += 2)
            {
                var p = Vector2.Lerp(a, b, k / (float)n);
                var q = Vector2.Lerp(a, b, Mathf.Min(1f, (k + 1) / (float)n));
                GL.Vertex3(p.x, p.y, 0f);
                GL.Vertex3(q.x, q.y, 0f);
            }
        }

        void DrawStartPos(EditorViewport v)
        {
            var ed = _tools.Model.Level.Editor;
            if (!ed.HasStartPos) return;
            float x = ed.StartPosX;
            if (x < v.LeftX - 1f || x > v.RightX + 1f) return;
            VLine(x, v, StartColor);
            // Mũi tên nhỏ trên sàn.
            GL.Color(StartColor);
            GL.Vertex3(x, 0.2f, 0f); GL.Vertex3(x + 0.8f, 0.6f, 0f);
            GL.Vertex3(x + 0.8f, 0.6f, 0f); GL.Vertex3(x, 1f, 0f);
        }

        void DrawTrace(EditorViewport v)
        {
            var path = Trace.Path;
            GL.Color(PathColor);
            for (int i = 1; i < path.Count; i++)
            {
                var a = path[i - 1];
                var b = path[i];
                if (b.x < v.LeftX - 1f || a.x > v.RightX + 1f) continue;
                if (Mathf.Abs(b.x - a.x) > 6f) continue; // dịch chuyển: không nối
                GL.Vertex3(a.x, a.y, 0f);
                GL.Vertex3(b.x, b.y, 0f);
            }
            foreach (var c in Trace.Clicks)
            {
                if (c.x < v.LeftX - 1f || c.x > v.RightX + 1f) continue;
                Rect(c.x - 0.15f, c.y - 0.15f, c.x + 0.15f, c.y + 0.15f, ClickColor);
            }
            if (Trace.HasDeath)
            {
                var d = Trace.Death;
                GL.Color(DeathColor);
                // Cờ: cột và lá cờ tam giác tại điểm chết gần nhất (FDD 5.4).
                GL.Vertex3(d.x, d.y - 0.5f, 0f); GL.Vertex3(d.x, d.y + 1.5f, 0f);
                GL.Vertex3(d.x, d.y + 1.5f, 0f); GL.Vertex3(d.x + 0.9f, d.y + 1.15f, 0f);
                GL.Vertex3(d.x + 0.9f, d.y + 1.15f, 0f); GL.Vertex3(d.x, d.y + 0.8f, 0f);
                GL.Vertex3(d.x - 0.4f, d.y - 0.4f, 0f); GL.Vertex3(d.x + 0.4f, d.y + 0.4f, 0f);
                GL.Vertex3(d.x - 0.4f, d.y + 0.4f, 0f); GL.Vertex3(d.x + 0.4f, d.y - 0.4f, 0f);
            }
        }

        void HalfSize(LevelObject o, out float hw, out float hh)
        {
            hw = hh = 0.5f;
            if (_visuals.Has(o.Type))
            {
                var size = _visuals.Get(o.Type).Size;
                bool swap = Mathf.Abs(Mathf.Repeat(o.Rot, 180f) - 90f) < 1f;
                hw = Mathf.Max(0.5f, (swap ? size.y : size.x) * 0.5f);
                hh = Mathf.Max(0.5f, (swap ? size.x : size.y) * 0.5f);
            }
            float s = o.Scale <= 0f ? 1f : o.Scale;
            hw *= s;
            hh *= s;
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
                HalfSize(o, out float hw, out float hh);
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
