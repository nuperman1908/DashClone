using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DashClone.Core;
using DashClone.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace DashClone.EditorTools
{
    /// <summary>
    /// Level editor cơ bản (TECH_PLAN 6, M6): đặt object trên lưới trong Scene view (snap 1 / 0.5 / 0.25 block),
    /// xóa, xoay, lật; sửa metadata; kiểm tra hợp lệ; lưu JSON; "Test từ đây" vào Play mode tại vị trí camera.
    /// Object chỉ được vẽ bằng Handles, không tạo GameObject trong scene.
    /// </summary>
    public sealed class LevelEditorWindow : EditorWindow
    {
        const string LevelsDir = "Assets/_Project/Data/Levels";
        const int MaxUndo = 100;

        enum Tool { Place, Erase }

        LevelData _level = NewLevel();
        string _path;
        bool _dirty;
        Tool _tool = Tool.Place;
        ObjectType _brush = ObjectType.Block;
        float _snap = 1f;
        float _rotation;
        bool _flipX, _flipY;
        float _scale = 1f;
        bool _practice;
        bool _editing = true;
        readonly List<string> _undo = new List<string>();
        readonly List<string> _redo = new List<string>();
        Vector2 _hover;
        bool _hoverValid;

        Label _status;
        Label _issues;
        Label _brushLabel;
        VisualElement _metaBox;
        DropdownField _fileField;

        [MenuItem("DashClone/Level Editor %#l", priority = 10)]
        public static void Open()
        {
            var w = GetWindow<LevelEditorWindow>();
            w.titleContent = new GUIContent("DashClone Level Editor");
            w.minSize = new Vector2(320, 480);
            w.Show();
        }

        static LevelData NewLevel()
        {
            var l = new LevelData { Name = "Level mới" };
            l.Objects.Add(new LevelObject(ObjectType.FinishLine, 100f, 0f));
            return l;
        }

        void OnEnable()
        {
            SceneView.duringSceneGui += OnSceneGUI;
            if (string.IsNullOrEmpty(_path))
            {
                var first = LevelFiles().FirstOrDefault();
                if (first != null) Load(first);
            }
        }

        void OnDisable() => SceneView.duringSceneGui -= OnSceneGUI;

        static string[] LevelFiles()
            => Directory.Exists(LevelsDir)
                ? Directory.GetFiles(LevelsDir, "*.json").Select(p => p.Replace('\\', '/')).OrderBy(p => p, StringComparer.Ordinal).ToArray()
                : Array.Empty<string>();

        // ------------------------------------------------------------------ Bảng điều khiển (UI Toolkit)

        void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();
            var scroll = new ScrollView();
            root.Add(scroll);

            scroll.Add(Header("File"));
            var files = LevelFiles().ToList();
            _fileField = new DropdownField("Level", files, Math.Max(0, files.IndexOf(_path)));
            _fileField.RegisterValueChangedCallback(e =>
            {
                if (e.newValue == _path) return;
                if (!ConfirmDiscard()) { _fileField.SetValueWithoutNotify(_path); return; }
                Load(e.newValue);
            });
            scroll.Add(_fileField);
            scroll.Add(Row(
                Btn("Mới", () => { if (ConfirmDiscard()) { _level = NewLevel(); _path = null; _dirty = true; ClearHistory(); RefreshAll(); } }),
                Btn("Lưu", Save),
                Btn("Lưu thành...", SaveAs)));
            scroll.Add(Row(Btn("Hoàn tác (Ctrl+Z)", Undo), Btn("Làm lại", Redo)));

            scroll.Add(Header("Thông tin level"));
            _metaBox = new VisualElement();
            scroll.Add(_metaBox);

            scroll.Add(Header("Công cụ"));
            var editing = new Toggle("Chỉnh sửa trong Scene view") { value = _editing };
            editing.RegisterValueChangedCallback(e => { _editing = e.newValue; SceneView.RepaintAll(); });
            scroll.Add(editing);
            var tool = new RadioButtonGroup("Chế độ", new List<string> { "Đặt (chuột trái)", "Xóa" }) { value = (int)_tool };
            tool.RegisterValueChangedCallback(e => _tool = (Tool)e.newValue);
            scroll.Add(tool);
            var snaps = new List<string> { "1", "0.5", "0.25" };
            var snap = new DropdownField("Snap (block)", snaps, snaps.IndexOf(_snap.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            snap.RegisterValueChangedCallback(e => _snap = float.Parse(e.newValue, System.Globalization.CultureInfo.InvariantCulture));
            scroll.Add(snap);
            var rot = new FloatField("Góc xoay (°, chiều kim đồng hồ)") { value = _rotation };
            rot.RegisterValueChangedCallback(e => _rotation = e.newValue);
            scroll.Add(rot);
            scroll.Add(Row(Btn("Xoay 90° (R)", () => { _rotation = (_rotation + 90f) % 360f; rot.SetValueWithoutNotify(_rotation); })));
            var fx = new Toggle("Lật X") { value = _flipX };
            fx.RegisterValueChangedCallback(e => _flipX = e.newValue);
            var fy = new Toggle("Lật Y (gai trần)") { value = _flipY };
            fy.RegisterValueChangedCallback(e => _flipY = e.newValue);
            var sc = new FloatField("Scale") { value = _scale };
            sc.RegisterValueChangedCallback(e => _scale = Mathf.Max(0.1f, e.newValue));
            scroll.Add(fx);
            scroll.Add(fy);
            scroll.Add(sc);
            _brushLabel = new Label();
            scroll.Add(_brushLabel);

            scroll.Add(Header("Palette"));
            AddPalette(scroll, "Khối và hazard", ObjectType.Block, ObjectType.Slab, ObjectType.Slope, ObjectType.SlopeWide, ObjectType.Spike, ObjectType.SpikeSmall, ObjectType.Saw, ObjectType.FinishLine);
            AddPalette(scroll, "Portal form", ObjectType.PortalCube, ObjectType.PortalShip, ObjectType.PortalBall, ObjectType.PortalUfo,
                ObjectType.PortalWave, ObjectType.PortalRobot, ObjectType.PortalSpider, ObjectType.PortalSwing);
            AddPalette(scroll, "Portal trạng thái", ObjectType.PortalGravityNormal, ObjectType.PortalGravityFlip, ObjectType.PortalGravityToggle,
                ObjectType.PortalSizeMini, ObjectType.PortalSizeNormal, ObjectType.PortalMirrorOn, ObjectType.PortalMirrorOff,
                ObjectType.PortalDualOn, ObjectType.PortalDualOff, ObjectType.PortalTeleportIn, ObjectType.PortalTeleportOut);
            AddPalette(scroll, "Tốc độ", ObjectType.SpeedHalf, ObjectType.Speed1x, ObjectType.Speed2x, ObjectType.Speed3x, ObjectType.Speed4x);
            AddPalette(scroll, "Pad và orb", ObjectType.PadPink, ObjectType.PadYellow, ObjectType.PadRed, ObjectType.PadBlue,
                ObjectType.OrbPink, ObjectType.OrbYellow, ObjectType.OrbRed, ObjectType.OrbBlue, ObjectType.OrbGreen, ObjectType.OrbBlack,
                ObjectType.OrbDashGreen, ObjectType.OrbDashPink);
            AddPalette(scroll, "Khối đặc biệt (ẩn khi chơi)", ObjectType.BlockD, ObjectType.BlockJ, ObjectType.BlockS, ObjectType.BlockH, ObjectType.BlockF);

            scroll.Add(Header("Chơi thử"));
            var pr = new Toggle("Practice") { value = _practice };
            pr.RegisterValueChangedCallback(e => _practice = e.newValue);
            scroll.Add(pr);
            scroll.Add(Row(Btn("Test từ đầu", () => Playtest(0f)), Btn("Test từ đây", () => Playtest(CameraStartX()))));
            scroll.Add(Row(Btn("Kiểm tra hợp lệ", Validate), Btn("Thử giải tự động", SolveCheck)));
            _issues = new Label { style = { whiteSpace = WhiteSpace.Normal } };
            scroll.Add(_issues);

            _status = new Label { style = { marginTop = 8, unityFontStyleAndWeight = FontStyle.Italic, whiteSpace = WhiteSpace.Normal } };
            scroll.Add(_status);
            scroll.Add(new HelpBox("Scene view: chuột trái đặt (kéo để vẽ), Shift + chuột trái hoặc chế độ Xóa để xóa, " +
                                   "R xoay 90°, Ctrl+Z hoàn tác. Bật chế độ 2D của Scene view để dễ thao tác.", HelpBoxMessageType.Info));
            RefreshAll();
        }

        static Label Header(string text)
            => new Label(text) { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 10, marginBottom = 2, fontSize = 13 } };

        static Button Btn(string text, Action a) => new Button(a) { text = text, style = { flexGrow = 1 } };

        static VisualElement Row(params VisualElement[] items)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            foreach (var i in items) row.Add(i);
            return row;
        }

        void AddPalette(VisualElement parent, string title, params ObjectType[] types)
        {
            var fold = new Foldout { text = title, value = title.StartsWith("Khối và") };
            var wrap = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            foreach (var t in types)
            {
                var type = t;
                var c = EditorColor(t);
                var b = new Button(() => { _brush = type; _tool = Tool.Place; RefreshBrush(); })
                {
                    text = Short(t),
                    tooltip = t.ToString(),
                    style = { width = 92, height = 24, borderLeftWidth = 4, borderLeftColor = new Color(c.r, c.g, c.b, 1f) },
                };
                wrap.Add(b);
            }
            fold.Add(wrap);
            parent.Add(fold);
        }

        static string Short(ObjectType t)
        {
            string s = t.ToString();
            foreach (var prefix in new[] { "Portal", "Orb", "Pad", "Speed" })
                if (s.StartsWith(prefix) && s.Length > prefix.Length)
                    return (prefix == "Speed" ? "Speed " : prefix + " ") + s.Substring(prefix.Length);
            return s;
        }

        void RefreshAll()
        {
            if (_metaBox == null) return;
            _metaBox.Clear();
            var name = new TextField("Tên") { value = _level.Name };
            name.RegisterValueChangedCallback(e => { Record(); _level.Name = e.newValue; });
            var bg = new ColorField("Màu nền") { value = Palette.Hex(_level.BackgroundColor), showAlpha = false };
            bg.RegisterValueChangedCallback(e => { Record(); _level.BackgroundColor = "#" + ColorUtility.ToHtmlStringRGB(e.newValue); });
            var gr = new ColorField("Màu sàn") { value = Palette.Hex(_level.GroundColor), showAlpha = false };
            gr.RegisterValueChangedCallback(e => { Record(); _level.GroundColor = "#" + ColorUtility.ToHtmlStringRGB(e.newValue); });
            var speeds = new List<string> { "0.5x", "1x", "2x", "3x", "4x" };
            var sp = new DropdownField("Tốc độ đầu", speeds, Mathf.Clamp(_level.StartSpeed, 0, 4));
            sp.RegisterValueChangedCallback(e => { Record(); _level.StartSpeed = speeds.IndexOf(e.newValue); });
            var form = new EnumField("Form đầu", _level.StartForm);
            form.RegisterValueChangedCallback(e => { Record(); _level.StartForm = (FormKind)e.newValue; });
            var mini = new Toggle("Bắt đầu mini") { value = _level.StartMini };
            mini.RegisterValueChangedCallback(e => { Record(); _level.StartMini = e.newValue; });
            var bpm = new FloatField("BPM nhạc") { value = _level.Bpm };
            bpm.RegisterValueChangedCallback(e => { Record(); _level.Bpm = Mathf.Clamp(e.newValue, 60f, 220f); });
            _metaBox.Add(name);
            _metaBox.Add(bg);
            _metaBox.Add(gr);
            _metaBox.Add(sp);
            _metaBox.Add(form);
            _metaBox.Add(mini);
            _metaBox.Add(bpm);
            RefreshBrush();
            UpdateStatus();
            SceneView.RepaintAll();
        }

        void RefreshBrush()
        {
            if (_brushLabel != null) _brushLabel.text = "Đang chọn: " + _brush;
        }

        void UpdateStatus()
        {
            if (_status == null) return;
            string file = string.IsNullOrEmpty(_path) ? "(chưa lưu)" : Path.GetFileName(_path);
            _status.text = $"{file}{(_dirty ? " *" : "")} · {_level.Objects.Count} object";
            titleContent = new GUIContent("Level Editor" + (_dirty ? " *" : ""));
        }

        // ------------------------------------------------------------------ File

        void Load(string path)
        {
            try
            {
                _level = LevelSerializer.FromJson(File.ReadAllText(path));
                _path = path;
                _dirty = false;
                ClearHistory();
                RefreshAll();
                FrameStart();
            }
            catch (FormatException e)
            {
                EditorUtility.DisplayDialog("Không mở được level", e.Message, "OK");
            }
        }

        void Save()
        {
            if (string.IsNullOrEmpty(_path)) { SaveAs(); return; }
            var issues = LevelValidator.Validate(_level);
            if (issues.Count > 0 && !EditorUtility.DisplayDialog("Level có vấn đề",
                    string.Join("\n", issues.Take(10)) + "\n\nVẫn lưu?", "Lưu", "Hủy"))
                return;
            File.WriteAllText(_path, LevelSerializer.ToJson(_level));
            AssetDatabase.ImportAsset(_path);
            _dirty = false;
            UpdateStatus();
        }

        void SaveAs()
        {
            var path = EditorUtility.SaveFilePanelInProject("Lưu level", "level_new", "json", "Chọn nơi lưu level", LevelsDir);
            if (string.IsNullOrEmpty(path)) return;
            _path = path;
            Save();
            if (_fileField != null)
            {
                _fileField.choices = LevelFiles().ToList();
                _fileField.SetValueWithoutNotify(_path);
            }
        }

        bool ConfirmDiscard()
            => !_dirty || EditorUtility.DisplayDialog("Bỏ thay đổi?", "Level hiện tại có thay đổi chưa lưu.", "Bỏ", "Hủy");

        // ------------------------------------------------------------------ Hoàn tác

        void Record()
        {
            _undo.Add(LevelSerializer.ToJson(_level));
            if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
            _redo.Clear();
            _dirty = true;
            UpdateStatus();
        }

        void Undo()
        {
            if (_undo.Count == 0) return;
            _redo.Add(LevelSerializer.ToJson(_level));
            _level = LevelSerializer.FromJson(_undo[_undo.Count - 1]);
            _undo.RemoveAt(_undo.Count - 1);
            _dirty = true;
            RefreshAll();
        }

        void Redo()
        {
            if (_redo.Count == 0) return;
            _undo.Add(LevelSerializer.ToJson(_level));
            _level = LevelSerializer.FromJson(_redo[_redo.Count - 1]);
            _redo.RemoveAt(_redo.Count - 1);
            _dirty = true;
            RefreshAll();
        }

        void ClearHistory()
        {
            _undo.Clear();
            _redo.Clear();
        }

        // ------------------------------------------------------------------ Kiểm tra, chơi thử

        void Validate()
        {
            var issues = LevelValidator.Validate(_level);
            _issues.text = issues.Count == 0 ? "✔ Hợp lệ" : "• " + string.Join("\n• ", issues.Take(20));
        }

        void SolveCheck()
        {
            var cfg = LoadConfig();
            var sim = new GameSimulation(LevelBaker.Bake(_level, cfg), cfg);
            var solver = new LevelSolver { MaxNodes = 1_000_000 };
            var replay = solver.Solve(sim);
            _issues.text = replay != null
                ? $"✔ Bộ giải tìm được đường thắng ({replay.Length / (float)PhysicsConfig.TickRate:0.0} s, {replay.Toggles.Count} lần đổi nút)."
                : $"✘ Bộ giải không tìm được đường thắng sau {solver.NodesExplored} nút. Level có thể quá khó hoặc bất khả thi.";
        }

        static PhysicsConfig LoadConfig()
        {
            var a = AssetDatabase.LoadAssetAtPath<PhysicsConfigAsset>("Assets/_Project/Data/Physics/PhysicsConfig.asset");
            return a != null ? a.CreateRuntimeCopy() : new PhysicsConfig();
        }

        static float CameraStartX()
        {
            var sv = SceneView.lastActiveSceneView;
            return sv != null ? Mathf.Max(0f, Mathf.Floor(sv.pivot.x - 4f)) : 0f;
        }

        void Playtest(float startX)
        {
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (EditorSceneManager.GetActiveScene().path != ProjectSetup.ScenePath)
                EditorSceneManager.OpenScene(ProjectSetup.ScenePath);

            var sb = new System.Text.StringBuilder();
            sb.Append("{\"startX\": ");
            MiniJson.WriteNumber(sb, startX);
            sb.Append(", \"practice\": ").Append(_practice ? "true" : "false");
            sb.Append(", \"level\": ");
            MiniJson.WriteString(sb, LevelSerializer.ToJson(_level));
            sb.Append('}');
            Directory.CreateDirectory(Path.GetDirectoryName(GameApp.PlaytestPath));
            File.WriteAllText(GameApp.PlaytestPath, sb.ToString());
            EditorApplication.EnterPlaymode();
        }

        void FrameStart()
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv == null) return;
            sv.in2DMode = true;
            sv.LookAt(new Vector3(10f, 4f, 0f), Quaternion.identity, 8f, true, false);
        }

        // ------------------------------------------------------------------ Scene view

        void OnSceneGUI(SceneView sv)
        {
            if (_level == null) return;
            var e = Event.current;
            var cam = sv.camera;
            Vector3 lo = cam.ViewportToWorldPoint(new Vector3(0, 0, cam.nearClipPlane));
            Vector3 hi = cam.ViewportToWorldPoint(new Vector3(1, 1, cam.nearClipPlane));
            float minX = Mathf.Min(lo.x, hi.x) - 3f, maxX = Mathf.Max(lo.x, hi.x) + 3f;

            if (e.type == EventType.Repaint)
            {
                DrawGrid(minX, maxX, Mathf.Min(lo.y, hi.y), Mathf.Max(lo.y, hi.y));
                var cfg = LoadConfigCached();
                foreach (var o in _level.Objects)
                    if (o.X >= minX && o.X <= maxX)
                        DrawObject(o, cfg, 1f);
                if (_hoverValid && _tool == Tool.Place)
                    DrawObject(new LevelObject(_brush, _hover.x, _hover.y, _rotation) { FlipX = _flipX, FlipY = _flipY, Scale = _scale }, cfg, 0.45f);
            }

            // Chỉ nhận chuột khi bật chỉnh sửa và không giữ Alt (Alt để kéo view).
            if (!_editing || e.alt) { _hoverValid = false; return; }
            int id = GUIUtility.GetControlID(FocusType.Passive);
            if (e.type == EventType.Layout)
                HandleUtility.AddDefaultControl(id);

            Vector2 world = HandleUtility.GUIPointToWorldRay(e.mousePosition).origin;
            _hover = Snap(world);
            _hoverValid = true;

            switch (e.type)
            {
                case EventType.MouseMove:
                    sv.Repaint();
                    break;
                case EventType.MouseDown when e.button == 0:
                case EventType.MouseDrag when e.button == 0:
                    if (e.shift || _tool == Tool.Erase) EraseAt(world);
                    else PlaceAt(_hover, e.type == EventType.MouseDown);
                    e.Use();
                    break;
                case EventType.KeyDown when e.keyCode == KeyCode.R:
                    _rotation = (_rotation + 90f) % 360f;
                    e.Use();
                    break;
                case EventType.KeyDown when e.keyCode == KeyCode.Z && (e.control || e.command):
                    if (e.shift) Redo(); else Undo();
                    e.Use();
                    break;
            }
        }

        PhysicsConfig _cfgCache;
        double _cfgTime;

        PhysicsConfig LoadConfigCached()
        {
            if (_cfgCache == null || EditorApplication.timeSinceStartup - _cfgTime > 2.0)
            {
                _cfgCache = LoadConfig();
                _cfgTime = EditorApplication.timeSinceStartup;
            }
            return _cfgCache;
        }

        Vector2 Snap(Vector2 w)
        {
            if (_snap >= 1f)
                return new Vector2(Mathf.Floor(w.x) + 0.5f, Mathf.Max(0.5f, Mathf.Floor(w.y) + 0.5f));
            return new Vector2(Mathf.Round(w.x / _snap) * _snap, Mathf.Max(0f, Mathf.Round(w.y / _snap) * _snap));
        }

        void PlaceAt(Vector2 p, bool recordUndo)
        {
            bool exists = _level.Objects.Any(o => o.Type == _brush && Mathf.Approximately(o.X, p.x) && Mathf.Approximately(o.Y, p.y));
            if (exists) return;
            if (_brush == ObjectType.FinishLine)
            {
                Record();
                _level.Objects.RemoveAll(o => o.Type == ObjectType.FinishLine);
                _level.Objects.Add(new LevelObject(ObjectType.FinishLine, Mathf.Round(p.x), 0f));
            }
            else
            {
                if (recordUndo || _undo.Count == 0) Record();
                else _dirty = true;
                _level.Objects.Add(new LevelObject(_brush, p.x, p.y, _rotation) { FlipX = _flipX, FlipY = _flipY, Scale = _scale });
            }
            UpdateStatus();
            SceneView.RepaintAll();
        }

        void EraseAt(Vector2 w)
        {
            for (int i = _level.Objects.Count - 1; i >= 0; i--)
            {
                var o = _level.Objects[i];
                float half = 0.5f * Mathf.Max(1f, o.Scale);
                if (o.Type == ObjectType.FinishLine ? Mathf.Abs(w.x - o.X) < 0.5f
                    : Mathf.Abs(w.x - o.X) <= half && Mathf.Abs(w.y - o.Y) <= half)
                {
                    Record();
                    _level.Objects.RemoveAt(i);
                    UpdateStatus();
                    SceneView.RepaintAll();
                    return;
                }
            }
        }

        static void DrawGrid(float minX, float maxX, float minY, float maxY)
        {
            float span = maxX - minX;
            if (span > 200f) return;
            Handles.color = new Color(1f, 1f, 1f, 0.06f);
            for (float x = Mathf.Floor(minX); x <= maxX; x += 1f)
                Handles.DrawLine(new Vector3(x, Mathf.Max(0f, minY)), new Vector3(x, maxY));
            for (float y = Mathf.Max(0f, Mathf.Floor(minY)); y <= maxY; y += 1f)
                Handles.DrawLine(new Vector3(minX, y), new Vector3(maxX, y));
            Handles.color = new Color(1f, 1f, 1f, 0.8f);
            Handles.DrawLine(new Vector3(minX, 0f), new Vector3(maxX, 0f));
        }

        static Color EditorColor(ObjectType t)
        {
            switch (ObjectRegistry.CategoryOf(t))
            {
                case ObjectCategory.Solid:
                case ObjectCategory.Slope: return new Color(0.85f, 0.9f, 1f, 1f);
                case ObjectCategory.Hazard: return new Color(1f, 0.35f, 0.35f, 1f);
                case ObjectCategory.Zone: return new Color(1f, 0.9f, 0.2f, 1f);
                case ObjectCategory.Finish: return Color.white;
            }
            if (ObjectRegistry.IsOrb(t)) return new Color(1f, 0.85f, 0.3f, 1f);
            if (ObjectRegistry.IsPad(t)) return new Color(1f, 0.5f, 0.9f, 1f);
            if ((int)t >= 31 && (int)t <= 35) return new Color(0.4f, 1f, 0.5f, 1f);
            return new Color(0.4f, 0.8f, 1f, 1f);
        }

        /// <summary>Vẽ object theo hitbox thật (cùng hàm bake với mô phỏng) để thấy đúng vùng va chạm.</summary>
        static void DrawObject(LevelObject o, PhysicsConfig cfg, float alpha)
        {
            var c = EditorColor(o.Type);
            var fill = new Color(c.r, c.g, c.b, 0.18f * alpha);
            var line = new Color(c.r, c.g, c.b, 0.95f * alpha);

            if (o.Type == ObjectType.FinishLine)
            {
                Handles.color = line;
                Handles.DrawAAPolyLine(4f, new Vector3(o.X, 0f), new Vector3(o.X, 30f));
                Handles.Label(new Vector3(o.X, 1f), "  FINISH");
                return;
            }

            // Khung ô 1×1 (hoặc theo scale) để thấy vị trí, rồi hitbox thật bên trong.
            float s = Mathf.Max(0.1f, o.Scale);
            var shapeRot = Quaternion.Euler(0, 0, -o.Rot);
            if (o.Type == ObjectType.Spike || o.Type == ObjectType.SpikeSmall)
            {
                float h = o.Type == ObjectType.Spike ? 1f : 0.5f;
                Vector3 b0 = new Vector3(-0.5f, -0.5f) * s, b1 = new Vector3(0.5f, -0.5f) * s, top = new Vector3(0f, -0.5f + h) * s;
                if (o.FlipY) { b0.y = -b0.y; b1.y = -b1.y; top.y = -top.y; }
                var pos = new Vector3(o.X, o.Y);
                Handles.color = fill;
                Handles.DrawAAConvexPolygon(pos + shapeRot * b0, pos + shapeRot * b1, pos + shapeRot * top);
                Handles.color = line;
                Handles.DrawAAPolyLine(2f, pos + shapeRot * b0, pos + shapeRot * b1, pos + shapeRot * top, pos + shapeRot * b0);
            }

            if (o.Type == ObjectType.Slope || o.Type == ObjectType.SlopeWide)
            {
                LevelBaker.SlopeOf(o).Vertices(out var va, out var vb, out var vc);
                Vector3 pa = new Vector3(va.X, va.Y), pb = new Vector3(vb.X, vb.Y), pc = new Vector3(vc.X, vc.Y);
                Handles.color = fill;
                Handles.DrawAAConvexPolygon(pa, pb, pc);
                Handles.color = line;
                Handles.DrawAAPolyLine(2f, pa, pb, pc, pa);
                return;
            }

            var shape = LevelBaker.WorldShape(o, ObjectRegistry.HitboxOf(o.Type, cfg.hitboxes));
            Handles.color = o.Type == ObjectType.Spike || o.Type == ObjectType.SpikeSmall ? new Color(1f, 0.2f, 0.2f, alpha) : line;
            switch (shape.Kind)
            {
                case ShapeKind.Circle:
                    Handles.color = fill;
                    Handles.DrawSolidDisc(new Vector3(shape.CenterX, shape.CenterY), Vector3.forward, 0.5f * s);
                    Handles.color = line;
                    Handles.DrawWireDisc(new Vector3(shape.CenterX, shape.CenterY), Vector3.forward, shape.Radius);
                    break;
                case ShapeKind.Box:
                {
                    var b = shape.Bounds;
                    var rect = new Rect(b.MinX, b.MinY, b.Width, b.Height);
                    Handles.DrawSolidRectangleWithOutline(rect, o.Type == ObjectType.Spike ? Color.clear : fill, Handles.color);
                    break;
                }
                default:
                {
                    var u = new Vector3(shape.Cos, shape.Sin) * shape.HalfW;
                    var v = new Vector3(-shape.Sin, shape.Cos) * shape.HalfH;
                    var ctr = new Vector3(shape.CenterX, shape.CenterY);
                    Handles.DrawAAPolyLine(2f, ctr - u - v, ctr + u - v, ctr + u + v, ctr - u + v, ctr - u - v);
                    break;
                }
            }

            if (ObjectRegistry.IsPortal(o.Type) || ObjectRegistry.IsOrb(o.Type) || ObjectRegistry.CategoryOf(o.Type) == ObjectCategory.Zone)
                Handles.Label(new Vector3(o.X - 0.45f, o.Y + 0.2f), Short(o.Type), EditorStyles.miniLabel);
        }
    }

    /// <summary>Nối nút "Level Editor" trong menu game (runtime) với cửa sổ editor.</summary>
    [InitializeOnLoad]
    static class LevelEditorHook
    {
        static LevelEditorHook()
        {
            GameApp.OpenLevelEditorHook = () =>
            {
                EditorApplication.isPlaying = false;
                EditorApplication.delayCall += LevelEditorWindow.Open;
            };
        }
    }
}
