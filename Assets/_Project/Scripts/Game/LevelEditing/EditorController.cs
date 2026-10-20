using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using DashClone.Core;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace DashClone.Game
{
    /// <summary>Yêu cầu chơi thử gửi cho GameApp (FDD 5.4, F23).</summary>
    public sealed class PlaytestRequest
    {
        /// <summary>Bản chụp level đã qua JSON (giống hệt bản sẽ lưu, kể cả làm tròn số).</summary>
        public LevelData Level;
        public float StartX;
        public StartState Start;
        public bool Invincible;
        public bool Music;
        public bool ShowClicks;
        public bool HideUi;
        /// <summary>Replay phát thay người chơi (xem lời giải của bộ giải).</summary>
        public Replay Autoplay;
        /// <summary>Lượt thắng được dùng để xác minh: từ đầu level, không bất tử, không phát replay.</summary>
        public bool CanVerify;
        public string LevelHash;
        /// <summary>Nhạc người chơi đã nạp (Song = "user"); null thì GameApp dùng nhạc đi kèm hoặc nhạc tự sinh.</summary>
        public AudioClip UserSong;
    }

    /// <summary>
    /// Vòng đời của editor trong game (FDD 5.2): mở level, input, camera, phần vẽ, lưu, tự lưu (E6), chơi thử (E5),
    /// bộ giải chia lát (E7), nhạc người chơi và vạch nhịp (E9). GameApp gọi <see cref="Tick"/> và <see cref="Render"/>
    /// thay cho vòng chơi khi <see cref="IsOpen"/> và không đang chơi thử.
    /// </summary>
    public sealed class EditorController : IDisposable
    {
        /// <summary>Tự lưu mỗi bấy nhiêu giây khi có thay đổi (FDD 5.1, [T]).</summary>
        public const float AutosaveSeconds = 30f;
        /// <summary>Thời gian tối đa mỗi frame cho bộ giải (FDD 7.2, [T]).</summary>
        public const double SolverBudgetMs = 4.0;
        const float IssuesDelay = 0.4f;

        /// <summary>Lưu level; trả về null nếu thành công, ngược lại là thông báo lỗi.</summary>
        public Func<LevelData, string> SaveHandler;
        /// <summary>Kho level người dùng (nhạc, tự lưu, xác minh).</summary>
        public Func<UserLevelStore> Store;
        /// <summary>GameApp chạy lượt chơi thử.</summary>
        public Action<PlaytestRequest> PlaytestHandler;
        /// <summary>"Lưu và chơi": GameApp đóng editor và chơi level như thường.</summary>
        public Action<string> SaveAndPlayHandler;
        /// <summary>Xuất level đang sửa ra zip (E10); GameApp làm phần file.</summary>
        public Action<string> ExportHandler;
        /// <summary>Tên nhạc đi kèm game (Resources/Music).</summary>
        public Func<IReadOnlyList<string>> BundledSongs = () => Array.Empty<string>();
        /// <summary>Có hộp thoại ngoài editor đang mở (GameUI) thì editor không nhận input.</summary>
        public Func<bool> ExternalModal;
        public event Action Closed;

        readonly CameraRig _rig;
        readonly WorldView _world;
        readonly Func<PhysicsConfig> _config;
        readonly Action<string> _toast;
        readonly EditorInput _input;
        readonly UserMusicLoader _music;
        readonly FilePicker _picker;
        readonly AudioSource _preview;

        public bool IsOpen { get; private set; }
        public bool IsPlaytesting { get; private set; }
        public LevelEditModel Model { get; private set; }
        public EditorToolController Tools { get; private set; }
        public EditorCamera Camera { get; }
        public EditorCanvasView Canvas { get; }
        public EditorUI UI { get; }
        public PlaytestTrace Trace { get; } = new PlaytestTrace();
        public List<LevelIssue> Issues { get; private set; } = new List<LevelIssue>();
        public UserMusicLoader Music => _music;
        public FilePicker Picker => _picker;
        public LevelSolver Solver { get; private set; }
        /// <summary>Replay thắng (từ đầu, không bất tử) đang chờ lưu để xác minh.</summary>
        public Replay PendingVerification { get; private set; }

        int _lookRevision = -1;
        int _issuesRevision = -1;
        float _issuesTimer;
        float _autosaveTimer;
        int _autosavedRevision = -1;
        int _guideRevision = -1;
        AudioClip _guideClip;
        LevelTimeline _timeline;
        string _loadedMusicHash;
        string _musicError;
        AudioClip _synthClip;
        float _synthBpm;
        float[] _peaks;
        AudioClip _peaksClip;
        readonly TapTempo _tap = new TapTempo();
        Replay _solution;
        int _lastScreenW, _lastScreenH;

        public EditorController(Transform parent, CameraRig rig, WorldView world, LevelView levelView, ObjectVisuals visuals,
            Material material, UIFactory factory, Func<PhysicsConfig> config, Action<string> toast, UserMusicLoader music)
        {
            _rig = rig;
            _world = world;
            _config = config;
            _toast = toast ?? (_ => { });
            _music = music ?? new UserMusicLoader();
            Camera = new EditorCamera(rig);
            Canvas = new EditorCanvasView(parent, levelView, visuals, material) { Trace = Trace };
            UI = new EditorUI(parent, factory, visuals);
            _picker = new FilePicker(parent, factory);
            _input = new EditorInput(this);
            var go = new GameObject("EditorMusicPreview");
            go.transform.SetParent(parent, false);
            _preview = go.AddComponent<AudioSource>();
            _preview.playOnAwake = false;

            UI.ExitClicked += RequestExit;
            UI.SaveClicked += () => Save();
            UI.UndoClicked += () => Tools?.Key(EditorKey.Undo);
            UI.RedoClicked += () => Tools?.Key(EditorKey.Redo);
            UI.ToolClicked += t => { if (Tools != null) { Tools.Tool = t; Tools.PickArmed = false; } };
            UI.PickClicked += () => { if (Tools != null) Tools.PickArmed = !Tools.PickArmed; };
            UI.BrushStepClicked += step => Tools?.Key(step > 0 ? EditorKey.NextBrush : EditorKey.PrevBrush);
            UI.SnapClicked += () => Tools?.Key(EditorKey.CycleSnap);
            UI.PlaytestClicked += () => Playtest(false);
            UI.PlaytestHereClicked += () => Playtest(true);
            UI.ZoomClicked += dir => Camera.View.ZoomAt(dir > 0 ? 0.8f : 1.25f, Camera.View.CenterX, Camera.View.CenterY);
            UI.JumpStartClicked += FocusStart;
            UI.JumpEndClicked += FocusEnd;
            UI.ScrollChanged += v => Camera.View.CenterX = v * MaxScrollX;
            UI.IssueClicked += FocusIssue;
            UI.SettingsChanged += ApplySettings;
            UI.SolveClicked += ToggleSolver;
            UI.ConfirmSave += () => { if (Save()) Close(); };
            UI.ConfirmDiscard += Discard;
            UI.Palette.BrushChosen += t => { if (Tools != null) { Tools.SetBrush(t); Tools.PickArmed = false; } };
            UI.Inspector.Toast = msg => _toast(msg);
            UI.Inspector.CameraX = () => Camera.View.CenterX - Camera.View.Width * 0.25f;
            UI.Inspector.FocusRequested += objs => FocusObjects(objs);
            UI.Inspector.BuildMusicSection = BuildMusicSection;
        }

        public void Dispose()
        {
            Canvas.Dispose();
            if (_synthClip != null) UnityEngine.Object.Destroy(_synthClip);
        }

        float MaxScrollX => Mathf.Clamp(EditorQueries.EndX(Model.Level) + 30f, 100f, EditorToolController.MaxUserLength);

        // ------------------------------------------------------------ Vòng đời

        public void Open(LevelData level)
        {
            Model = new LevelEditModel(level);
            Tools = new EditorToolController(Model);
            Model.History.Limit = EditorSettings.UndoLimit;
            Camera.View.Width = EditorViewport.DefaultWidth;
            Camera.View.Aspect = Mathf.Max(0.1f, Camera.Camera.aspect);
            Camera.View.FocusX(level.Editor.HasStartPos ? level.Editor.StartPosX : 0f);
            Camera.Apply();
            Canvas.Bind(Tools, Camera, _config());
            Canvas.OverlaysEnabled = true;
            UI.Inspector.Bind(Tools);
            _input.Reset();
            _lookRevision = _issuesRevision = _guideRevision = -1;
            _autosavedRevision = Model.Revision;
            _autosaveTimer = 0f;
            _loadedMusicHash = null;
            _musicError = null;
            PendingVerification = null;
            _solution = null;
            Solver = null;
            Trace.Clear();
            UI.SetVisible(true);
            UI.SetSolveProgress("", false);
            IsOpen = true;
            IsPlaytesting = false;
            FitPanels(true);

            var store = Store?.Invoke();
            if (store != null && UserLevelStore.IsValidId(level.Id))
            {
                bool hasAutosave = false;
                try { hasAutosave = store.HasNewerAutosave(level.Id); } catch (IOException) { }
                if (hasAutosave)
                    UI.ShowConfirm("Có bản tự lưu mới hơn (lần trước thoát đột ngột). Khôi phục?",
                        ("Khôi phục", RestoreAutosave),
                        ("Bỏ bản tự lưu", () => { TryStore(s => { s.ClearAutosave(level.Id); s.DiscardStagedMusic(level.Id, null); }); }));
                else TryStore(s => s.DiscardStagedMusic(level.Id, null));
            }
        }

        void RestoreAutosave()
        {
            var store = Store?.Invoke();
            if (store == null) return;
            try
            {
                var auto = store.LoadAutosave(Model.Level.Id);
                Model.Load(auto);
                Model.MarkDirty();
                _toast("Đã khôi phục bản tự lưu");
            }
            catch (Exception e) when (e is IOException || e is FormatException || e is UnauthorizedAccessException)
            {
                _toast("Không đọc được bản tự lưu: " + e.Message);
            }
        }

        void TryStore(Action<UserLevelStore> a)
        {
            var s = Store?.Invoke();
            if (s == null) return;
            try { a(s); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                Debug.LogWarning("Thao tác kho level thất bại: " + e.Message);
            }
        }

        /// <summary>Thoát ngay, không hỏi (dùng sau hộp thoại hoặc khi không có thay đổi).</summary>
        public void Close()
        {
            if (!IsOpen) return;
            Tools.CancelGesture();
            Solver?.Cancel();
            StopPreview();
            CameraMusicPlaying = false;
            IsOpen = false;
            IsPlaytesting = false;
            UI.SetVisible(false);
            _picker.Browser.Hide();
            Canvas.Unbind();
            Closed?.Invoke();
        }

        /// <summary>"Bỏ thay đổi": xóa bản tự lưu và nhạc đang chờ rồi thoát.</summary>
        void Discard()
        {
            if (Model != null && UserLevelStore.IsValidId(Model.Level.Id))
                TryStore(s => { s.ClearAutosave(Model.Level.Id); s.DiscardStagedMusic(Model.Level.Id, null); });
            Close();
        }

        /// <summary>Thoát; nếu còn thay đổi chưa lưu thì hỏi Lưu / Bỏ / Hủy (FDD 4.3).</summary>
        public void RequestExit()
        {
            if (!IsOpen) return;
            if (Model.Dirty) UI.ShowDialog();
            else Close();
        }

        public bool Save()
        {
            if (!IsOpen) return false;
            Tools.CancelGesture();
            string error = SaveHandler != null ? SaveHandler(Model.Level) : "Không có nơi lưu";
            if (error != null)
            {
                _toast("Không lưu được: " + error);
                return false;
            }
            Model.MarkSaved();
            _autosavedRevision = Model.Revision;
            _loadedMusicHash = null; // file nhạc có thể vừa chuyển từ chỗ chờ sang chỗ chính
            int errors = LevelValidator.CountErrors(LevelValidator.Check(Model.Level, LevelLimits.User));
            bool verified = TrySaveVerification();
            _toast(errors > 0 ? $"Đã lưu nháp ({errors} lỗi, xem danh sách kiểm tra)" : verified ? "Đã lưu · Đã xác minh" : "Đã lưu");
            return true;
        }

        bool TrySaveVerification()
        {
            if (PendingVerification == null) return false;
            var store = Store?.Invoke();
            if (store == null) return false;
            bool ok = false;
            TryStore(s => ok = s.SaveVerification(Model.Level.Id, PendingVerification));
            if (ok) PendingVerification = null;
            return ok;
        }

        public void SaveAndPlay()
        {
            if (!Save()) return;
            string id = Model.Level.Id;
            Close();
            SaveAndPlayHandler?.Invoke(id);
        }

        // ------------------------------------------------------------ Camera

        public void FocusStart() => Camera.View.FocusX(0f);

        public void FocusEnd()
        {
            float end = EditorQueries.EndX(Model.Level);
            Camera.View.FocusX(Mathf.Max(0f, end - Camera.View.Width * 0.5f));
        }

        public void FocusObjects(IReadOnlyList<LevelObject> objs)
        {
            if (objs == null || objs.Count == 0) return;
            if (!EditorQueries.Bounds(objs, out float minX, out float minY, out float maxX, out float maxY))
            {
                Camera.View.CenterX = objs[0].X;
                Camera.View.Clamp();
                return;
            }
            var v = Camera.View;
            if (maxX - minX > v.Width * 0.8f) v.Width = Mathf.Min(EditorViewport.MaxWidth, (maxX - minX) * 1.3f + 4f);
            v.CenterX = (minX + maxX) * 0.5f;
            v.CenterY = Mathf.Max((minY + maxY) * 0.5f, v.Height * 0.5f - 2f);
            v.Clamp();
        }

        void FocusIssue(LevelIssue issue)
        {
            var objs = Model.Level.Objects;
            if (issue.ObjectIndex < 0 || issue.ObjectIndex >= objs.Count)
            {
                if (issue.Message.Contains("FinishLine")) FocusEnd();
                _toast(issue.Message);
                return;
            }
            var o = objs[issue.ObjectIndex];
            Model.Select(new[] { o });
            Tools.Tool = EditorTool.Select;
            FocusObjects(new[] { o });
        }

        public void SaveBookmark(int slot)
        {
            var v = Camera.View;
            Model.SetBookmark(slot, v.CenterX, v.CenterY, v.Width);
            _toast($"Đã lưu vị trí camera {slot} (Alt+{slot} để quay lại)");
        }

        public void RecallBookmark(int slot)
        {
            var ed = Model.Level.Editor;
            if (!ed.HasBookmark(slot)) { _toast($"Chưa lưu vị trí {slot} (Ctrl+{slot} để lưu)"); return; }
            var v = Camera.View;
            v.Width = ed.Bookmarks[slot * 3 + 2];
            v.CenterX = ed.Bookmarks[slot * 3];
            v.CenterY = ed.Bookmarks[slot * 3 + 1];
            v.Clamp();
        }

        /// <summary>Màn dọc hoặc hẹp: palette và inspector thành ngăn kéo đóng sẵn (FDD 6.1, E8).</summary>
        void FitPanels(bool force)
        {
            if (!force && Screen.width == _lastScreenW && Screen.height == _lastScreenH) return;
            _lastScreenW = Screen.width;
            _lastScreenH = Screen.height;
            bool narrow = Screen.height > Screen.width || Screen.width < 1280;
            if (force || narrow) UI.SetPanels(!narrow, !narrow);
        }

        void ApplySettings()
        {
            if (Model != null) Model.History.Limit = EditorSettings.UndoLimit;
            Tools.SnapToGuides = EditorSettings.SnapToGuides;
            Canvas.Invalidate();
            _lookRevision = -1;
            EditorSettings.Save();
        }

        // ------------------------------------------------------------ Vòng lặp

        public void Tick(float dt)
        {
            if (!IsOpen) return;
            _music.Update();
            _picker.Tick();
            if (IsPlaytesting) return;
            // Hộp thoại của GameUI (xuất zip...) hoặc trình duyệt file đang mở: không để click lọt xuống canvas.
            bool modal = _picker.BrowserOpen || (ExternalModal != null && ExternalModal());
            if (!modal) _input.Update(dt);
            else Canvas.PointerOnCanvas = false;
            if (!IsOpen) return;
            FitPanels(false);
            Tools.SnapToGuides = EditorSettings.SnapToGuides;
            EnsureMusic();
            UpdateGuides();
            UpdateIssues(dt);
            UpdateAutosave(dt);
            UpdateSolver();
            UpdateCameraMusic(dt);
            UI.Refresh(Tools, Camera.View, Canvas.PointerOnCanvas, MaxScrollX, ExtraStatus(), dt);
        }

        string ExtraStatus()
        {
            string s = "";
            if (PendingVerification != null) s = "thắng từ đầu: lưu để xác minh";
            if (_musicError != null) s += (s.Length > 0 ? " · " : "") + "nhạc: " + _musicError;
            if (Tools.PickArmed) s += (s.Length > 0 ? " · " : "") + "bấm vào object để lấy mẫu";
            if (EditorSettings.ShowObjectInfo && Canvas.PointerOnCanvas && !Tools.Busy)
            {
                var o = EditorQueries.HitTest(Model.Level, Tools.CursorX, Tools.CursorY, Model.IsEditable);
                if (o != null)
                {
                    string info = $"{EditorPalette.DisplayName(o.Type)} ({o.X:0.##}, {o.Y:0.##})";
                    if (o.Rot != 0f) info += $" {o.Rot:0}°";
                    if (o.GroupIds.Length > 0) info += " group " + string.Join(",", o.GroupIds);
                    int t = EditorQueries.TargetOf(o);
                    if (t > 0) info += " → group " + t;
                    if (o.Layer != 0) info += " lớp " + o.Layer;
                    s += (s.Length > 0 ? " · " : "") + info;
                }
            }
            return s;
        }

        void UpdateIssues(float dt)
        {
            if (Model.ContentRevision == _issuesRevision && _issuesRevision >= 0) return;
            _issuesTimer += dt;
            if (_issuesRevision >= 0 && _issuesTimer < IssuesDelay) return;
            if (Tools.Busy) return;
            _issuesTimer = 0f;
            _issuesRevision = Model.ContentRevision;
            Issues = LevelValidator.Check(Model.Level, LevelLimits.User);
            UI.SetIssues(Issues, Model.Level);
        }

        void UpdateAutosave(float dt)
        {
            _autosaveTimer += dt;
            if (_autosaveTimer < AutosaveSeconds) return;
            _autosaveTimer = 0f;
            if (!Model.Dirty || Model.Revision == _autosavedRevision || Tools.Busy) return;
            AutosaveNow();
        }

        /// <summary>Ghi bản tự lưu ngay (test, hoặc trước khi chơi thử).</summary>
        public void AutosaveNow()
        {
            if (!UserLevelStore.IsValidId(Model.Level.Id)) return;
            _autosavedRevision = Model.Revision;
            TryStore(s => s.SaveAutosave(Model.Level));
        }

        public void Render(float dt, float time)
        {
            if (!IsOpen || IsPlaytesting) return;
            Camera.Apply();
            ApplyLook();
            Canvas.Render(time);
            var dummy = new PlayerState { X = Camera.View.CenterX, Y = 0.5f, Gravity = 1 };
            _world.Render(_rig, dummy, dt, true);
        }

        /// <summary>Màu nền và sàn theo level (đổi khi thông tin level đổi, kể cả undo); "Nền đen" thay màu level.</summary>
        void ApplyLook()
        {
            if (_lookRevision == Model.Revision) return;
            _lookRevision = Model.Revision;
            bool dark = EditorSettings.DarkBackground;
            var bg = dark ? new Color(0.03f, 0.03f, 0.04f) : Palette.Hex(Model.Level.BackgroundColor);
            var ground = dark ? new Color(0.12f, 0.12f, 0.14f) : Palette.Hex(Model.Level.GroundColor);
            _rig.Camera.backgroundColor = dark ? bg : Color.Lerp(bg, Color.black, 0.1f);
            _world.SetColors(bg, ground);
        }

        // ------------------------------------------------------------ Chơi thử (E5)

        /// <summary>
        /// Chơi thử: từ điểm xuất phát (hoặc đầu level), hoặc từ vị trí camera khi <paramref name="fromCamera"/> ("Test từ đây").
        /// </summary>
        public void Playtest(bool fromCamera, Replay autoplay = null)
        {
            if (!IsOpen || IsPlaytesting || PlaytestHandler == null) return;
            Tools.CancelGesture();
            if (CameraMusicPlaying) ToggleCameraMusic();
            StopPreview();
            // Qua JSON để lượt thử giống hệt bản sẽ lưu (số được làm tròn khi ghi), nhờ đó replay thắng xác minh được.
            LevelData snapshot;
            try { snapshot = LevelSerializer.FromJson(LevelSerializer.ToJson(Model.Level)); }
            catch (FormatException e) { _toast("Level lỗi, không chơi thử được: " + e.Message); return; }
            float startX = 0f;
            if (autoplay == null)
            {
                if (fromCamera) startX = Mathf.Max(0f, Mathf.Round((Camera.View.CenterX - Camera.View.Width * 0.25f) * 2f) / 2f);
                else if (snapshot.Editor.HasStartPos) startX = snapshot.Editor.StartPosX;
            }
            bool invincible = EditorSettings.PlaytestInvincible && autoplay == null;
            var req = new PlaytestRequest
            {
                Level = snapshot,
                StartX = startX,
                Start = startX > 0f ? StartState.At(snapshot, startX) : new StartState(snapshot),
                Invincible = invincible,
                Music = EditorSettings.PlaytestMusic,
                ShowClicks = EditorSettings.PlaytestShowClicks,
                HideUi = EditorSettings.PlaytestHideUi,
                Autoplay = autoplay,
                CanVerify = startX <= 0f && !invincible && autoplay == null,
                LevelHash = LevelHash.Compute(snapshot),
                UserSong = snapshot.HasUserSong ? _music.Clip : null,
            };
            if (Model.Dirty) AutosaveNow();
            Trace.Clear();
            IsPlaytesting = true;
            Canvas.OverlaysEnabled = false;
            UI.SetVisible(false);
            PlaytestHandler(req);
        }

        /// <summary>
        /// Quay về editor sau chơi thử: giữ camera, vùng chọn, công cụ; dấu vết lượt thử hiện mờ. <paramref name="winningReplay"/>
        /// khác null khi lượt thắng xác minh được.
        /// </summary>
        public void EndPlaytest(Replay winningReplay)
        {
            if (!IsPlaytesting) return;
            IsPlaytesting = false;
            Canvas.OverlaysEnabled = true;
            Canvas.Invalidate();
            UI.SetVisible(true);
            _input.Reset();
            _lookRevision = -1;
            Camera.Apply();
            if (winningReplay != null)
            {
                PendingVerification = winningReplay;
                var entry = Store?.Invoke()?.Find(Model.Level.Id);
                if (!Model.Dirty && entry != null && entry.Hash == winningReplay.LevelHash && TrySaveVerification())
                    _toast("Thắng từ đầu: level đã được xác minh");
                else _toast("Thắng từ đầu! Lưu để đánh dấu Đã xác minh");
            }
        }

        // ------------------------------------------------------------ Bộ giải (E7)

        public void ToggleSolver()
        {
            if (Solver != null && Solver.State == SolverState.Running)
            {
                Solver.Cancel();
                UI.SetSolveProgress("Đã hủy giải", false);
                return;
            }
            try
            {
                var snapshot = LevelSerializer.FromJson(LevelSerializer.ToJson(Model.Level));
                var cfg = _config();
                var sim = new GameSimulation(LevelBaker.Bake(snapshot, cfg), cfg);
                Solver = new LevelSolver { MaxNodes = 1_000_000 };
                Solver.Begin(sim);
                _solution = null;
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is FormatException || e is IndexOutOfRangeException)
            {
                _toast("Không giải được level đang lỗi: " + e.Message);
            }
        }

        void UpdateSolver()
        {
            if (Solver == null || Solver.State != SolverState.Running) return;
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalMilliseconds < SolverBudgetMs && Solver.Step(32) == SolverState.Running) { }
            switch (Solver.State)
            {
                case SolverState.Running:
                    UI.SetSolveProgress($"Đang giải {Solver.Progress * 100f:0}% · {Solver.NodesExplored / 1000}k nút", true);
                    break;
                case SolverState.Solved:
                    _solution = Solver.Result;
                    UI.SetSolveProgress("Có đường thắng", false);
                    UI.ShowConfirm("Bộ giải tìm thấy đường thắng. Điều này không đo độ khó và không thay cho xác minh bằng chính bạn.",
                        ("Xem lời giải", () => Playtest(false, _solution)), ("Đóng", null));
                    break;
                case SolverState.NotFound:
                    UI.SetSolveProgress($"Không tìm thấy ({Solver.NodesExplored / 1000}k nút)", false);
                    UI.ShowConfirm($"Không tìm thấy đường thắng trong {Solver.NodesExplored:N0} nút (xa nhất x = {Solver.MaxX:0}). " +
                                   "Không có nghĩa là bất khả thi: bộ giải không thử hết mọi cách bấm orb.", ("Đóng", null));
                    break;
            }
        }

        // ------------------------------------------------------------ Nhạc (E9)

        /// <summary>Nạp nhạc người chơi theo <see cref="LevelData.MusicHash"/> khi nó đổi (chèn, gỡ, Undo).</summary>
        void EnsureMusic()
        {
            var level = Model.Level;
            string want = level.HasUserSong ? level.MusicHash ?? "" : "";
            if (want == _loadedMusicHash) return;
            _loadedMusicHash = want;
            _musicError = null;
            StopPreview();
            if (want.Length == 0) return;
            var store = Store?.Invoke();
            string path = null;
            try { path = store?.ResolveMusic(level); } catch (ArgumentException) { }
            if (path == null) { _musicError = "chưa có file nhạc (gắn bằng Chọn nhạc…)"; UI.Inspector.Invalidate(); return; }
            _music.Load(path, (clip, err) =>
            {
                _musicError = err;
                UI.Inspector.Invalidate();
            });
        }

        /// <summary>Clip nghe thử: nhạc người chơi, nhạc đi kèm, hoặc nhạc tự sinh theo BPM.</summary>
        AudioClip PreviewClip(out bool loops)
        {
            var level = Model.Level;
            loops = false;
            if (level.HasUserSong) return _music.Clip;
            if (!string.IsNullOrEmpty(level.Song))
            {
                var c = Resources.Load<AudioClip>(GameApp.MusicFolder + level.Song);
                if (c != null) return c;
            }
            loops = true;
            float bpm = Mathf.Clamp(level.Bpm, 60f, 220f);
            if (_synthClip == null || !Mathf.Approximately(bpm, _synthBpm))
            {
                if (_synthClip != null) UnityEngine.Object.Destroy(_synthClip);
                _synthClip = MusicSynth.Build(bpm, level.Name?.GetHashCode() ?? 0, 44100);
                _synthBpm = bpm;
            }
            return _synthClip;
        }

        public bool PreviewPlaying => _preview.isPlaying && !CameraMusicPlaying;

        void TogglePreview()
        {
            if (_preview.isPlaying) { StopPreview(); return; }
            var clip = PreviewClip(out bool loops);
            if (clip == null) { _toast("Chưa có nhạc để nghe"); return; }
            _preview.clip = clip;
            _preview.loop = loops;
            _preview.volume = GameSettings.MusicVolume;
            _preview.time = 0f;
            _preview.Play();
        }

        void StopPreview()
        {
            if (_preview != null && _preview.isPlaying) _preview.Stop();
        }

        public bool CameraMusicPlaying { get; private set; }
        float _camTime;

        /// <summary>Phát nhạc theo camera (F24, Ctrl+Enter): camera cuộn đúng tốc độ level, chỉ là hiển thị, không gọi mô phỏng.</summary>
        public void ToggleCameraMusic()
        {
            if (CameraMusicPlaying)
            {
                CameraMusicPlaying = false;
                Canvas.PlayheadX = float.NaN;
                StopPreview();
                return;
            }
            StopPreview();
            var clip = PreviewClip(out bool loops);
            if (clip == null) { _toast("Chưa có nhạc để phát"); return; }
            UpdateGuides(true);
            float x = Mathf.Max(0f, Camera.View.CenterX - Camera.View.Width * 0.25f);
            _camTime = _timeline.TimeAt(x);
            float musicTime = _camTime + Model.Level.SongOffset;
            if (!loops && (musicTime < 0f || musicTime >= clip.length)) { _toast("Vị trí camera nằm ngoài bài nhạc"); return; }
            _preview.clip = clip;
            _preview.loop = loops;
            _preview.volume = GameSettings.MusicVolume;
            _preview.time = loops ? Mathf.Repeat(musicTime, clip.length) : musicTime;
            _preview.Play();
            CameraMusicPlaying = true;
            _tap.Clear();
            _toast("Đang phát theo camera · B: gõ vạch nhịp · Ctrl+Enter / Esc: dừng");
        }

        void UpdateCameraMusic(float dt)
        {
            if (!CameraMusicPlaying) return;
            if (!_preview.isPlaying) { ToggleCameraMusic(); return; }
            _camTime += dt;
            float x = _timeline.XAt(_camTime);
            Canvas.PlayheadX = x;
            Camera.View.CenterX = x + Camera.View.Width * 0.25f;
            Camera.View.Clamp();
            // Giữ nhạc bám thời gian camera.
            float expected = _camTime + Model.Level.SongOffset;
            if (_preview.loop) expected = Mathf.Repeat(expected, _preview.clip.length);
            if (Mathf.Abs(_preview.time - expected) > 0.08f && expected < _preview.clip.length) _preview.time = expected;
        }

        /// <summary>Gõ một vạch nhịp tại thời điểm camera đang phát (F24). Các lần gõ liên tiếp là một bước hoàn tác.</summary>
        public void TapGuideline()
        {
            if (!CameraMusicPlaying) return;
            float t = _camTime;
            if (Model.Level.Editor.Guidelines.Count >= EditorMeta.MaxGuidelines) { _toast("Đã đủ số vạch tối đa"); return; }
            Model.SetMeta("guides", d =>
            {
                var g = d.Editor.Guidelines;
                int i = g.BinarySearch(t);
                g.Insert(i < 0 ? ~i : i, t);
            });
        }

        void UpdateGuides(bool force = false)
        {
            var clip = Model.Level.HasUserSong ? _music.Clip : null;
            if (!force && Model.ContentRevision == _guideRevision && _guideRevision >= 0 && clip == _guideClip) return;
            _guideRevision = Model.ContentRevision;
            _guideClip = clip;
            var level = Model.Level;
            _timeline = new LevelTimeline(level, _config());
            var guides = level.Editor.Guidelines;
            var gx = new float[guides.Count];
            for (int i = 0; i < gx.Length; i++) gx[i] = _timeline.XAt(guides[i]);
            Array.Sort(gx);
            Canvas.GuideXs = gx;
            Tools.GuideXs = gx;
            // Chưa gõ vạch thì vẽ nhịp theo BPM (FDD câu hỏi 10).
            float maxX = Mathf.Max(EditorQueries.EndX(level), 100f);
            Canvas.BeatXs = gx.Length == 0 && (level.HasUserSong || !string.IsNullOrEmpty(level.Song)) ? _timeline.BeatXs(level.Bpm, level.SongOffset, maxX) : null;
            if (gx.Length == 0 && Canvas.BeatXs == null) Canvas.BeatXs = _timeline.BeatXs(level.Bpm, 0f, maxX);
            UpdateWave(clip);
        }

        /// <summary>Dạng sóng dọc trục x (E11): đỉnh mỗi 10 ms, tính một lần cho mỗi clip, vẽ lại theo tốc độ từng đoạn.</summary>
        void UpdateWave(AudioClip clip)
        {
            if (clip == null) { Canvas.WaveXs = Canvas.WaveAmps = null; return; }
            if (_peaksClip != clip)
            {
                _peaksClip = clip;
                try { _peaks = UserMusicLoader.Peaks(clip); }
                catch (Exception e) { _peaks = null; Debug.LogWarning("Không tính được dạng sóng: " + e.Message); }
            }
            if (_peaks == null || _peaks.Length == 0) { Canvas.WaveXs = Canvas.WaveAmps = null; return; }
            float offset = Model.Level.SongOffset;
            var xs = new float[_peaks.Length];
            for (int i = 0; i < xs.Length; i++) xs[i] = _timeline.XAt(i * 0.01f - offset);
            Canvas.WaveXs = xs;
            Canvas.WaveAmps = _peaks;
        }

        void InsertMusic()
        {
            if (!EditorSettings.MusicConsent)
            {
                UI.ShowConfirm("Bạn chịu trách nhiệm về quyền sử dụng bản nhạc này.\nGame không đi kèm, không tải và không nhận diện bản quyền nhạc.",
                    ("Đồng ý", () => { EditorSettings.MusicConsent = true; EditorSettings.Save(); InsertMusic(); }), ("Hủy", null));
                return;
            }
            _picker.Open("Chọn nhạc (ogg, mp3, wav)", UserLevelStore.MusicExtensions, StageMusicFile);
        }

        /// <summary>Kiểm tra (kích thước, magic bytes, giải mã thử, thời lượng) rồi chép file vào chỗ chờ của level (9.3).</summary>
        public void StageMusicFile(string path)
        {
            if (!IsOpen) return;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) { _toast("Không tìm thấy file"); return; }
                if (info.Length > AudioSniffer.MaxMusicBytes) { _toast($"File nhạc lớn hơn {AudioSniffer.MaxMusicBytes / (1024 * 1024)} MB"); return; }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { _toast("Không đọc được file: " + e.Message); return; }
            var fmt = UserMusicLoader.Sniff(path);
            if (fmt == AudioFormat.Unknown) { _toast("File không phải ogg / mp3 / wav thật (kiểm tra theo nội dung)"); return; }
            _toast("Đang kiểm tra nhạc…");
            string levelId = Model.Level.Id;
            _music.Load(path, (clip, err) =>
            {
                if (!IsOpen || Model.Level.Id != levelId) return;
                if (err != null)
                {
                    _toast(err + (fmt == AudioFormat.Mp3 ? ". Thử đổi sang ogg hoặc wav." : ""));
                    _loadedMusicHash = null; // nạp lại nhạc cũ của level nếu có
                    return;
                }
                string hash = null;
                try { hash = Store?.Invoke()?.StageMusic(levelId, File.ReadAllBytes(path), AudioSniffer.Extension(fmt)); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException) { _toast("Không chép được nhạc: " + e.Message); return; }
                if (hash == null) { _toast("Không có kho level để lưu nhạc"); return; }
                string name = UserLevelStore.Sanitize(Path.GetFileName(path), "nhạc");
                Model.SetMeta("music", d => { d.Song = LevelData.UserSong; d.MusicHash = hash; d.MusicName = name; });
                _loadedMusicHash = hash; // clip đang giữ chính là file này
                _toast($"Đã chèn nhạc \"{name}\" ({clip.length / 60f:0}:{clip.length % 60f:00})");
                UI.Inspector.Invalidate();
            });
        }

        void BuildMusicSection(EditorInspector ins, RectTransform content)
        {
            var level = Model.Level;
            ins.Heading("Nhạc");
            var src = ins.Row("Nguồn", 120f);
            ins.Btn(src, "Tự sinh", () => Model.SetMeta("music", d => d.Song = ""), 0f, string.IsNullOrEmpty(level.Song));
            ins.Btn(src, "Nhạc của tôi", () =>
            {
                if (!string.IsNullOrEmpty(level.MusicHash) && !level.HasUserSong) Model.SetMeta("music", d => d.Song = LevelData.UserSong);
                else if (!level.HasUserSong) InsertMusic();
            }, 0f, level.HasUserSong);
            var bundled = new List<string>(BundledSongs());
            if (!string.IsNullOrEmpty(level.Song) && !level.HasUserSong && !bundled.Contains(level.Song)) bundled.Add(level.Song);
            foreach (var name in bundled)
            {
                string n = name;
                ins.Btn(ins.Row(null), "Kèm game: " + n, () => Model.SetMeta("music", d => d.Song = n), 0f, level.Song == n);
            }
            var file = ins.Row(null);
            ins.Btn(file, "Chọn nhạc…", InsertMusic);
            if (level.HasUserSong || !string.IsNullOrEmpty(level.MusicHash))
                ins.Btn(file, "Gỡ nhạc", () => Model.SetMeta("music", d => { d.Song = ""; d.MusicHash = ""; d.MusicName = ""; }), 130f);
            if (level.HasUserSong)
            {
                string state = _music.Busy ? "đang nạp…" : _musicError ?? (_music.Clip != null ? $"{_music.Clip.length / 60f:0}:{_music.Clip.length % 60f:00}" : "");
                ins.Note($"{(string.IsNullOrEmpty(level.MusicName) ? "nhạc người chơi" : level.MusicName)} · {state}", _musicError != null ? new Color(1f, 0.6f, 0.4f) : (Color?)null);
            }
            var play = ins.Row(null);
            ins.Btn(play, _preview.isPlaying && !CameraMusicPlaying ? "Dừng nghe" : "Nghe thử", () => { TogglePreview(); ins.Invalidate(); });
            ins.Btn(play, CameraMusicPlaying ? "Dừng phát" : "Phát theo camera", () => { ToggleCameraMusic(); ins.Invalidate(); });

            var off = ins.Row("Lệch nhạc (s)", 160f);
            ins.NumberField(off, level.SongOffset, v => Model.SetMeta("songOffset", d => d.SongOffset = Mathf.Clamp(v, -60f, 600f)), 100f);
            ins.Btn(off, "−0.01", () => Model.SetMeta("songOffset", d => d.SongOffset = Mathf.Round((d.SongOffset - 0.01f) * 100f) / 100f));
            ins.Btn(off, "+0.01", () => Model.SetMeta("songOffset", d => d.SongOffset = Mathf.Round((d.SongOffset + 0.01f) * 100f) / 100f));
            var tap = ins.Row("Gõ nhịp", 160f);
            ins.Btn(tap, _tap.Count > 0 ? $"Gõ ({_tap.Count})" : "Gõ theo nhạc", () =>
            {
                _tap.Tap(Time.realtimeSinceStartupAsDouble);
                float bpm = _tap.Bpm;
                if (bpm > 0f) Model.SetMeta("bpm", d => d.Bpm = Mathf.Clamp(Mathf.Round(bpm * 10f) / 10f, 40f, 300f));
                ins.Invalidate();
            });
            ins.Note("Dương: bỏ phần đầu bài. Âm: trì hoãn nhạc. BPM chỉ dùng cho vạch nhịp và nhạc tự sinh, không đổi mô phỏng.");
            var g = ins.Row($"Vạch nhịp: {level.Editor.Guidelines.Count}", 220f);
            if (level.Editor.Guidelines.Count > 0)
                ins.Btn(g, "Xóa hết", () => Model.SetMeta("guidesClear", d => d.Editor.Guidelines.Clear()));
            ins.Note("Ctrl+Enter phát theo camera, bấm B theo nhạc để gõ vạch. Bật \"Snap vào vạch nhịp\" trong Hiển thị.");

            ins.Heading("Lưu và chia sẻ");
            var share = ins.Row(null);
            ins.Btn(share, "Lưu và chơi", SaveAndPlay);
            ins.Btn(share, "Xuất zip", () =>
            {
                if (Model.Dirty && !Save()) return;
                ExportHandler?.Invoke(Model.Level.Id);
            });
            _ = content;
            _ = CultureInfo.InvariantCulture;
        }
    }
}
