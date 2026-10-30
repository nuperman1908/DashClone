using System;
using System.Collections.Generic;
using System.IO;
using DashClone.Core;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

namespace DashClone.Game
{
    /// <summary>
    /// Điểm vào của game: dựng Presentation, chạy vòng lặp tick cố định (TECH_PLAN 3) và luồng
    /// Menu → Chọn level → Chơi → (Chết → hồi sinh) / (Thắng → kết quả) → Menu (GDD 6), cùng editor trong game
    /// (FDD: Level của tôi, chơi thử, xác minh, nhạc người chơi, xuất/nhập zip).
    /// Mọi luật chơi nằm trong <see cref="GameSimulation"/>; lớp này chỉ nối input, hình, tiếng, UI.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class GameApp : MonoBehaviour
    {
        [SerializeField] PhysicsConfigAsset physics;
        [SerializeField] LevelCatalog catalog;
        [Tooltip("Material sprite unlit dùng cho mọi renderer và vẽ hitbox.")]
        [SerializeField] Material spriteMaterial;
        [SerializeField] float viewWidth = 20f;

        /// <summary>Editor gắn hàm mở cửa sổ Level Editor vào đây (runtime không tham chiếu được UnityEditor).</summary>
        public const string MusicFolder = "Music/";
        public static Action OpenLevelEditorHook;
        public static GameApp Instance { get; private set; }
        /// <summary>Tắt để test không tạo EventSystem (module UI xung đột với InputTestFixture).</summary>
        public static bool CreateEventSystem = true;

        /// <summary>Nhân tốc độ mô phỏng (chỉ dùng cho test tự động).</summary>
        public float SimSpeedMultiplier { get; set; } = 1f;
        public GameSimulation Simulation => _sim;
        public LevelCatalog Catalog => catalog;
        public InputReader Input => _input;
        public UIScreen CurrentScreen => _ui.Current;
        public GameUI UI => _ui;
        public int Attempts => _attempt;
        public bool LastRunCompleted { get; private set; }
        public UserMusicLoader MusicLoader => _music;
        /// <summary>Đang chơi thử từ editor (FDD 5.4).</summary>
        public bool InPlaytest => _playtest != null;

        static readonly ProfilerMarker MarkerFrame = new ProfilerMarker("DashClone.Frame");
        static readonly ProfilerMarker MarkerSim = new ProfilerMarker("DashClone.Simulation");
        static readonly ProfilerMarker MarkerHud = new ProfilerMarker("DashClone.Hud");
        static readonly ProfilerMarker MarkerAudio = new ProfilerMarker("DashClone.Audio");
        static readonly ProfilerMarker MarkerPlayers = new ProfilerMarker("DashClone.PlayerViews");
        static readonly ProfilerMarker MarkerCamera = new ProfilerMarker("DashClone.Camera");
        static readonly ProfilerMarker MarkerWorld = new ProfilerMarker("DashClone.WorldView");
        static readonly ProfilerMarker MarkerLevel = new ProfilerMarker("DashClone.LevelView");

        SpriteFactory _sprites;
        ObjectVisuals _visuals;
        CameraRig _cam;
        LevelView _levelView;
        TriggerEffects _fx;
        WorldView _world;
        HitboxView _hitboxes;
        readonly PlayerView[] _playerViews = new PlayerView[GameSimulation.MaxPlayers];
        GameUI _ui;
        EditorController _editor;
        UserMusicLoader _music;
        AudioSystem _audio;
        InputReader _input;
        readonly FixedStepRunner _runner = new FixedStepRunner();

        readonly List<LevelData> _levels = new List<LevelData>();
        readonly List<string> _levelIds = new List<string>();
        PhysicsConfig _config;
        GameSimulation _sim;
        int _levelIndex = -1;
        LevelData _customLevel;
        float _startX;
        StartState _startState;
        int _attempt;
        bool _practice;
        /// <summary>Checkpoint practice: trạng thái mô phỏng kèm trạng thái camera của trigger lúc đặt.</summary>
        struct Checkpoint
        {
            public SimSnapshot Sim;
            public TriggerEffects.CameraState Camera;
        }
        readonly List<Checkpoint> _checkpoints = new List<Checkpoint>();
        float _deathTimer;
        float _completeTimer;
        bool _paused;
        Replay.Player _autoplay;
        float _visualTime;
        bool _musicOn = true;

        // Chơi thử và xác minh
        PlaytestRequest _playtest;
        /// <summary>Ghi input lượt hiện tại để làm replay xác minh (FDD 7.1); cấp sẵn để lúc chơi không cấp phát.</summary>
        readonly Replay _recorder = new Replay(8192);
        bool _recording;
        string _sessionHash;
        Replay _winReplay;
        LevelTimeline _timeline;

        // ------------------------------------------------------------------ Khởi tạo

        void Awake()
        {
            Instance = this;
            Application.targetFrameRate = Mathf.Max(60, (int)Math.Round(UnityEngine.Screen.currentResolution.refreshRateRatio.value));
            QualitySettings.vSyncCount = 0;

            _sprites = new SpriteFactory();
            _visuals = new ObjectVisuals(_sprites);

            var camera = Camera.main;
            if (camera == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                camera = go.AddComponent<Camera>();
            }
            camera.clearFlags = CameraClearFlags.SolidColor;
            _cam = new CameraRig(camera) { ViewWidth = viewWidth };

            _world = new WorldView(transform, _sprites, spriteMaterial);
            _levelView = new LevelView(transform, _visuals, spriteMaterial);
            _fx = new TriggerEffects(_levelView, _cam);
            _playerViews[0] = new PlayerView(transform, _sprites, spriteMaterial, Palette.PlayerPrimary, "Player");
            _playerViews[1] = new PlayerView(transform, _sprites, spriteMaterial, Palette.PlayerSecondary, "Player2");
            _playerViews[0].SetVisible(false);
            _playerViews[1].SetVisible(false);
            _hitboxes = new HitboxView(transform, spriteMaterial);
            _audio = new AudioSystem(gameObject);

            if (CreateEventSystem) EnsureEventSystem();
            // Tạo trong Awake (không phải field initializer): constructor của MonoBehaviour có thể chạy
            // trước khi Input System sẵn sàng hoặc trong chu kỳ vào/ra Play mode, làm action bị tắt.
            _input = new InputReader();
            _ui = new GameUI(transform, new UIFactory(_sprites.White), Application.isEditor);
            WireUi();
            _music = new UserMusicLoader();
            _editor = new EditorController(transform, _cam, _world, _levelView, _visuals, spriteMaterial, new UIFactory(_sprites.White),
                NewConfig, msg => _ui.Toast(msg), _music)
            {
                SaveHandler = SaveUserLevel,
                Store = () => UserStore,
                PlaytestHandler = StartPlaytest,
                SaveAndPlayHandler = id => StartUserLevel(id, false),
                ExportHandler = ExportUserLevel,
                ExternalModal = () => _ui.DialogOpen,
            };
            _editor.Closed += OnEditorClosed;

            LoadCatalog();
            ApplyMenuLook();
            ShowMenu();
        }

        void Start()
        {
#if UNITY_EDITOR
            TryStartEditorPlaytest();
#endif
        }

        void OnEnable() => _input?.SetEnabled(!(_editor != null && _editor.IsOpen && !_editor.IsPlaytesting));
        void OnDisable() => _input?.SetEnabled(false);

        PhysicsConfig NewConfig() => physics != null ? physics.CreateRuntimeCopy() : new PhysicsConfig();

        void OnDestroy()
        {
            _hitboxes?.Dispose();
            _editor?.Dispose();
            _music?.Dispose();
            _input?.Dispose();
            GameSettings.Save();
            EditorSettings.Save();
            if (Instance == this) Instance = null;
        }

        static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
        }

        void LoadCatalog()
        {
            _levels.Clear();
            _levelIds.Clear();
            if (catalog == null) return;
            foreach (var asset in catalog.levels)
            {
                if (asset == null) continue;
                try
                {
                    _levels.Add(LevelSerializer.FromJson(asset.text));
                    _levelIds.Add(asset.name);
                }
                catch (FormatException e)
                {
                    Debug.LogError($"Level '{asset.name}' lỗi định dạng: {e.Message}", asset);
                }
            }
        }

        void WireUi()
        {
            _ui.PlayClicked += () => { _audio.Click(); ShowLevelSelect(); };
            _ui.SettingsClicked += () => { _audio.Click(); _ui.Show(UIScreen.Settings); };
            // FDD 9.1: nút Level Editor mở màn Level của tôi. Cửa sổ Unity Editor vẫn mở được từ menu DashClone.
            _ui.EditorClicked += () => { _audio.Click(); ShowMyLevels(); };
            _ui.QuitClicked += Quit;
            _ui.BackClicked += () => { _audio.Click(); ShowMenu(); };
            _ui.LevelChosen += (i, practice) => StartLevel(i, practice);
            _ui.BundledLevelCopyClicked += CopyBundledLevel;
            _ui.MyLevelsClicked += () => { _audio.Click(); ShowMyLevels(); };
            _ui.NewUserLevelClicked += ChooseTemplate;
            _ui.UserLevelPlayClicked += id => { _audio.Click(); StartUserLevel(id, false); };
            _ui.UserLevelPracticeClicked += id => { _audio.Click(); StartUserLevel(id, true); };
            _ui.UserLevelEditClicked += id => { _audio.Click(); OpenInGameEditor(id); };
            _ui.UserLevelDuplicateClicked += id => UserLevelAction(() => { UserStore.Duplicate(id, UserLevelAuthor); _ui.Toast("Đã nhân bản level"); });
            _ui.UserLevelDeleteClicked += id => UserLevelAction(() => { UserStore.Delete(id); _ui.Toast("Đã xóa level"); });
            _ui.UserLevelExportClicked += id => { _audio.Click(); ExportUserLevel(id); };
            _ui.ImportClicked += () => { _audio.Click(); PickImport(); };
            _ui.EditorReturnClicked += ReturnToEditor;
            _ui.PauseClicked += Pause;
            _ui.ResumeClicked += Resume;
            _ui.RestartClicked += () => { _audio.Click(); _attempt = 0; _checkpoints.Clear(); Restart(); };
            _ui.PracticeToggleClicked += TogglePractice;
            _ui.ExitClicked += ExitToMenu;
            _ui.CheckpointClicked += PlaceCheckpoint;
            _ui.RemoveCheckpointClicked += RemoveCheckpoint;
            _ui.SettingsChanged += () =>
            {
                _audio.ApplyVolumes();
                _hitboxes.Enabled = GameSettings.ShowHitboxes;
            };
            _hitboxes.Enabled = GameSettings.ShowHitboxes;
        }

        void Quit()
        {
            GameSettings.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ------------------------------------------------------------------ Luồng màn hình

        void ShowMenu()
        {
            EndSession();
            _music.Unload();
            _ui.Show(UIScreen.Menu);
        }

        void ShowLevelSelect()
        {
            var entries = new List<LevelEntry>();
            for (int i = 0; i < _levels.Count; i++)
                entries.Add(new LevelEntry
                {
                    Id = _levelIds[i],
                    Name = _levels[i].Name,
                    BestNormal = GameSettings.BestPercent(_levelIds[i], false),
                    BestPractice = GameSettings.BestPercent(_levelIds[i], true),
                });
            _ui.SetLevels(entries);
            _ui.Show(UIScreen.LevelSelect);
        }

        const string UserLevelAuthor = "Người chơi";
        UserLevelStore _store;
        string _userLevelId;

        /// <summary>Kho level người dùng, tạo khi cần dùng đầu tiên. Test có thể gán thư mục tạm trước.</summary>
        public UserLevelStore UserStore => _store ??= new UserLevelStore(Path.Combine(Application.persistentDataPath, "UserLevels"));

        public void UseUserStore(UserLevelStore store) => _store = store;

        void ShowMyLevels()
        {
            EndSession();
            try
            {
                _ui.SetUserLevels(UserStore.List());
                _ui.Show(UIScreen.MyLevels);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogError("Không đọc được thư mục level của tôi: " + e.Message);
                _ui.Toast("Không đọc được thư mục level của tôi");
            }
        }

        void UserLevelAction(Action action)
        {
            _audio.Click();
            try { action(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException)
            {
                Debug.LogError("Thao tác level thất bại: " + e.Message);
                _ui.Toast("Thao tác thất bại: " + e.Message);
            }
            ShowMyLevels();
        }

        void CopyBundledLevel(int index)
        {
            if (index < 0 || index >= _levels.Count) return;
            var copy = _levels[index].Clone();
            copy.Id = "";
            copy.CreatedUtc = 0;
            copy.Author = UserLevelAuthor;
            copy.Name += " (bản sao)";
            UserLevelAction(() => { UserStore.Save(copy); _ui.Toast("Đã sao chép vào Level của tôi"); });
        }

        /// <summary>Mẫu level khởi đầu (F18).</summary>
        void ChooseTemplate()
        {
            _audio.Click();
            void Create(LevelTemplate t)
            {
                LevelData level = null;
                try { level = UserStore.Create(UserLevelAuthor, LevelTemplates.Create(t)); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { _ui.Toast("Không tạo được level: " + e.Message); return; }
                OpenInGameEditor(level.Id);
            }
            _ui.ShowChoice("Level mới: chọn mẫu khởi đầu",
                (LevelTemplates.DisplayName(LevelTemplate.Blank), () => Create(LevelTemplate.Blank)),
                (LevelTemplates.DisplayName(LevelTemplate.Ship), () => Create(LevelTemplate.Ship)),
                (LevelTemplates.DisplayName(LevelTemplate.Wave), () => Create(LevelTemplate.Wave)),
                ("Hủy", null));
        }

        /// <summary>Editor trong game (FDD E3).</summary>
        public EditorController Editor => _editor;

        /// <summary>Mở level người dùng trong editor trong game. Level lỗi chỉ hiện thông báo.</summary>
        public void OpenInGameEditor(string id)
        {
            LevelData level;
            try { level = UserStore.Load(id); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException || e is ArgumentException)
            {
                Debug.LogError("Không mở được level để sửa: " + e.Message);
                _ui.Toast("Không mở được level: " + e.Message);
                ShowMyLevels();
                return;
            }
            EndSession();
            _levelIndex = -1;
            _customLevel = null;
            _userLevelId = null;
            // Click đặt block không được sinh lần nhảy nào (FDD 6.2): tắt hẳn input của lúc chơi.
            _input.SetEnabled(false);
            _ui.Show(UIScreen.Editor);
            _editor.Open(level);
        }

        string SaveUserLevel(LevelData level)
        {
            try
            {
                UserStore.Save(level);
                return null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                Debug.LogError("Không lưu được level: " + e.Message);
                return e.Message;
            }
        }

        void OnEditorClosed()
        {
            _input.SetEnabled(true);
            _input.Clear();
            _music.Unload();
            ApplyMenuLook();
            ShowMyLevels();
        }

        /// <summary>
        /// Chơi một level người dùng theo Id; level lỗi chỉ hiện thông báo, không văng. Level dùng nhạc người chơi thì nạp nhạc
        /// trước (FDD 9.3); nạp hỏng thì chơi với nhạc tự sinh.
        /// </summary>
        public void StartUserLevel(string id, bool practice)
        {
            LevelData level;
            try { level = UserStore.Load(id); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException || e is ArgumentException)
            {
                Debug.LogError("Không nạp được level: " + e.Message);
                _ui.Toast("Không nạp được level: " + e.Message);
                return;
            }
            void Go(AudioClip song)
            {
                _levelIndex = -1;
                _customLevel = null;
                _userLevelId = id;
                _startX = 0f;
                _playtest = null;
                BeginSession(level, practice, null, song);
            }
            if (!level.HasUserSong) { Go(null); return; }
            string path = null;
            try { path = UserStore.ResolveMusic(level); } catch (ArgumentException) { }
            if (path == null) { _ui.Toast("Không có file nhạc, dùng nhạc tự sinh"); Go(null); return; }
            _ui.Toast("Đang nạp nhạc…");
            _music.Load(path, (clip, err) =>
            {
                if (err != null) _ui.Toast("Nhạc: " + err + " · dùng nhạc tự sinh");
                Go(clip);
            });
        }

        void ApplyMenuLook()
        {
            _cam.ViewWidth = viewWidth;
            _cam.ExtraOffsetY = 0f;
            _cam.Camera.backgroundColor = Palette.Hex("#1B2A55");
            _world.SetColors(Palette.Hex("#1B2A55"), Palette.Hex("#10183A"));
            var dummy = new PlayerState { X = 0f, Y = 0.5f, Gravity = 1 };
            _cam.Snap(dummy, false);
            _world.Render(_cam, dummy, 0f, true);
        }

        /// <summary>Bắt đầu một level trong danh mục. <paramref name="autoplay"/> phát replay thay cho người chơi.</summary>
        public void StartLevel(int index, bool practice, Replay autoplay = null)
        {
            if (index < 0 || index >= _levels.Count) return;
            _levelIndex = index;
            _customLevel = null;
            _userLevelId = null;
            _startX = 0f;
            _playtest = null;
            BeginSession(_levels[index], practice, autoplay, null);
        }

        /// <summary>Chơi một level bất kỳ trong bộ nhớ (FDD 5.4: overload nhận LevelData), bắt đầu tại x cho trước.</summary>
        public void StartLevel(LevelData level, float startX = 0f, bool practice = false, Replay autoplay = null)
        {
            _levelIndex = -1;
            _customLevel = level;
            _userLevelId = null;
            _startX = Mathf.Max(0f, startX);
            _playtest = null;
            BeginSession(level, practice, autoplay, null);
        }

        /// <summary>Chơi thử một level bất kỳ (từ cửa sổ Level Editor), bắt đầu tại x cho trước.</summary>
        public void StartCustomLevel(LevelData level, float startX, bool practice) => StartLevel(level, startX, practice);

        /// <summary>Chơi thử từ editor trong game (FDD 5.4, F23).</summary>
        void StartPlaytest(PlaytestRequest req)
        {
            _levelIndex = -1;
            _customLevel = req.Level;
            _userLevelId = null;
            _startX = req.StartX;
            _playtest = req;
            _winReplay = null;
            // Bật input của lúc chơi; cú bấm nút "Thử" đã xong trước khi bật nên không sinh lần nhảy ở tick đầu (6.2.4).
            _input.SetEnabled(true);
            _input.Clear();
            _ui.SetPlaytestMode(true);
            try
            {
                BeginSession(req.Level, false, req.Autoplay, req.UserSong);
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is IndexOutOfRangeException)
            {
                Debug.LogError("Không chơi thử được: " + e.Message);
                _ui.Toast("Không chơi thử được: " + e.Message);
                ReturnToEditor();
            }
        }

        /// <summary>Kết thúc chơi thử, về editor đúng chỗ cũ (camera, vùng chọn, công cụ giữ nguyên).</summary>
        public void ReturnToEditor()
        {
            if (_playtest == null) return;
            _audio.Click();
            var win = _winReplay;
            _playtest = null;
            _winReplay = null;
            EndSession();
            _ui.SetPlaytestMode(false);
            _input.SetEnabled(false);
            _ui.Show(UIScreen.Editor);
            _editor.EndPlaytest(win);
        }

        void BeginSession(LevelData level, bool practice, Replay autoplay, AudioClip userSong)
        {
            _config = NewConfig();
            var baked = LevelBaker.Bake(level, _config);
            _sim = new GameSimulation(baked, _config) { IgnoreDamage = _playtest != null && _playtest.Invincible };
            _startState = _playtest != null ? _playtest.Start : (_startX > 0f ? StartState.At(level, _startX) : new StartState(level));
            _timeline = new LevelTimeline(level, _config);
            _practice = practice;
            _checkpoints.Clear();
            _attempt = 0;
            _autoplay = autoplay != null ? new Replay.Player(autoplay) : null;
            LastRunCompleted = false;
            _sessionHash = _playtest != null ? _playtest.LevelHash : (_userLevelId != null ? LevelHash.Compute(level) : null);

            _levelView.Bind(baked, _cam.ViewWidth, _cam.ViewHeight);
            _hitboxes.Bind(_sim, _cam.Camera);
            var bg = Palette.Hex(level.BackgroundColor);
            _cam.Camera.backgroundColor = Color.Lerp(bg, Color.black, 0.1f);
            _world.SetColors(bg, Palette.Hex(level.GroundColor));
            AudioClip song = userSong;
            if (song == null && !string.IsNullOrEmpty(level.Song) && !level.HasUserSong)
            {
                song = Resources.Load<AudioClip>(MusicFolder + level.Song);
                if (song == null)
                    Debug.LogWarning($"Không tìm thấy nhạc '{level.Song}' trong Resources/{MusicFolder}, dùng vòng nhạc nền đi kèm.");
            }
            _musicOn = _playtest == null || _playtest.Music;
            _audio.PrepareMusic(level.Bpm, song, level.SongOffset);
            _ui.SetPracticeLabel(_practice);
            Restart();
        }

        void EndSession()
        {
            _sim = null;
            _autoplay = null;
            _paused = false;
            _recording = false;
            _audio.StopMusic();
            _levelView.ReleaseAll();
            _world.ClearEffects();
            _playerViews[0].SetVisible(false);
            _playerViews[1].SetVisible(false);
            _hitboxes.Bind(null, null);
        }

        /// <summary>Lượt mới: từ checkpoint gần nhất (practice) hoặc từ đầu.</summary>
        void Restart()
        {
            if (_sim == null) return;
            _attempt++;
            _deathTimer = 0f;
            _completeTimer = 0f;
            _paused = false;
            _runner.Reset();
            _input.Clear();
            _world.ClearEffects();

            bool fromCheckpoint = _practice && _checkpoints.Count > 0;
            if (fromCheckpoint)
            {
                var cp = _checkpoints[_checkpoints.Count - 1];
                _sim.Restore(cp.Sim);
                _fx.CatchUp(_sim, cp.Camera);
            }
            else
            {
                if (_startX > 0f) _sim.ResetAt(_startX, _startState, _playtest != null ? _playtest.StartY : float.NaN);
                else _sim.Reset();
                _fx.Reset(_sim.Level, _sim);
            }
            // Replay xác minh chỉ có nghĩa khi lượt chạy từ đầu level, không practice, không bất tử, không phát replay.
            _recording = !fromCheckpoint && !_practice && _startX <= 0f && _autoplay == null && !_sim.IgnoreDamage
                         && (_playtest != null ? _playtest.CanVerify : _userLevelId != null);
            _recorder.Clear();
            if (_playtest != null && _editor.Trace != null) _editor.Trace.Clear();
            ApplyLevelLook();

            for (int i = 0; i < GameSimulation.MaxPlayers; i++)
            {
                bool on = i < _sim.PlayerCount;
                _playerViews[i].SetVisible(on);
                if (on) _playerViews[i].Snap(_sim.Players[i]);
            }
            _cam.Snap(_sim.Players[0], _sim.Mirrored);
            _world.Render(_cam, _sim.Players[0], 0f, true);
            _levelView.ReleaseAll();
            if (_musicOn) _audio.PlayMusicAt(MusicTime());
            _ui.Show(_playtest != null && _playtest.HideUi ? UIScreen.None : UIScreen.Hud);
        }

        void ApplyLevelLook()
        {
            _cam.Camera.backgroundColor = Color.Lerp(_fx.Background, Color.black, 0.1f);
            _world.SetColors(_fx.Background, _fx.Ground);
        }

        /// <summary>Thời điểm nhạc theo đồng hồ vật lý; bắt đầu giữa level thì cộng thời gian tới x đầu theo portal tốc độ.</summary>
        float MusicTime() => _sim.ElapsedSeconds + (_startX > 0f ? _timeline.TimeAt(_startX) : 0f);

        void Pause()
        {
            if (_sim == null || (_ui.Current != UIScreen.Hud && _ui.Current != UIScreen.None)) return;
            _audio.Click();
            _paused = true;
            _audio.PauseMusic();
            _ui.Show(UIScreen.Pause);
        }

        void Resume()
        {
            if (_sim == null) return;
            _audio.Click();
            _paused = false;
            _runner.Reset();
            _input.Clear();
            if (_sim.Status == SimStatus.Running && _musicOn) _audio.PlayMusicAt(MusicTime());
            _ui.Show(_playtest != null && _playtest.HideUi ? UIScreen.None : UIScreen.Hud);
        }

        void TogglePractice()
        {
            _audio.Click();
            _practice = !_practice;
            _checkpoints.Clear();
            _recording = false;
            _ui.SetPracticeLabel(_practice);
            _ui.Toast(_practice ? "Practice: bật — Z đặt checkpoint, X xóa" : "Practice: tắt");
        }

        void ExitToMenu()
        {
            if (_playtest != null) { ReturnToEditor(); return; }
            _audio.Click();
            ReportProgress();
            if (_customLevel != null) _ui.Toast("Kết thúc chơi thử");
            if (_userLevelId != null) ShowMyLevels();
            else ShowMenu();
        }

        /// <summary>Đặt checkpoint tại trạng thái hiện tại (chỉ trong practice).</summary>
        public void PlaceCheckpoint()
        {
            if (!_practice || _sim == null || _sim.Status != SimStatus.Running) return;
            _checkpoints.Add(new Checkpoint { Sim = _sim.Capture(), Camera = _fx.CaptureCamera() });
            _audio.Checkpoint();
            _world.Pulse(new Vector2(_sim.Players[0].X, _sim.Players[0].Y), UIFactory.Accent, 2f);
        }

        /// <summary>Ngừng phát replay, trả quyền điều khiển cho người chơi.</summary>
        public void StopAutoplay() => _autoplay = null;

        void RemoveCheckpoint()
        {
            if (!_practice || _checkpoints.Count == 0) return;
            _checkpoints.RemoveAt(_checkpoints.Count - 1);
            _audio.Click();
        }

        void ReportProgress()
        {
            if (_sim == null || _autoplay != null || _playtest != null) return;
            int pct = Mathf.FloorToInt(_sim.Progress * 100f);
            if (_levelIndex >= 0)
                GameSettings.ReportPercent(_levelIds[_levelIndex], _practice, pct);
            else if (_userLevelId != null && !_practice)
            {
                try { UserStore.SetBestPercent(_userLevelId, pct); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                { Debug.LogWarning("Không lưu được điểm: " + e.Message); }
            }
        }

        /// <summary>Lượt thắng từ đầu: giữ replay làm bằng chứng xác minh (FDD 7.1).</summary>
        void OnRunCompleted()
        {
            if (!_recording || _sessionHash == null) return;
            var replay = _recorder.Copy();
            replay.Level = _sim.Level.Source.Name;
            replay.LevelHash = _sessionHash;
            if (_playtest != null) { _winReplay = replay; return; }
            if (_userLevelId == null) return;
            try
            {
                if (UserStore.SaveVerification(_userLevelId, replay)) _ui.Toast("Level đã được xác minh!");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning("Không lưu được replay xác minh: " + e.Message);
            }
        }

        // ------------------------------------------------------------------ Xuất / nhập zip (FDD 9.2, E10)

        /// <summary>Xuất level người dùng ra zip: hỏi kèm nhạc, chọn nơi lưu, ghi qua .tmp, đọc lại kiểm tra rồi mới báo xong.</summary>
        public void ExportUserLevel(string id)
        {
            LevelData level;
            try { level = UserStore.Load(id); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException || e is ArgumentException)
            {
                _ui.Toast("Không đọc được level: " + e.Message);
                return;
            }
            var issues = LevelValidator.Check(level, LevelLimits.User);
            int errors = LevelValidator.CountErrors(issues);
            string musicPath = null;
            try { musicPath = level.HasUserSong ? UserStore.FindMusic(id) : null; } catch (ArgumentException) { }
            Replay replay = null;
            try { replay = UserStore.LoadVerification(id); } catch (IOException) { }

            void Run(bool withMusic)
            {
                string name = LevelPackage.SafeFileName(level.Name);
                _ui.Toast("Chọn nơi lưu…");
                _editor.Picker.Save("Xuất level", name, "zip", path => WritePackage(path, level, withMusic ? musicPath : null, replay));
            }

            string warn = errors > 0 ? $"Lưu ý: level chưa chơi được ({errors} lỗi, ví dụ: {issues.Find(i => i.Severity == IssueSeverity.Error)?.Message}).\n" : "";
            string verified = replay != null ? "Kèm replay xác minh.\n" : "Level chưa xác minh.\n";
            if (musicPath != null)
                _ui.ShowChoice($"Xuất \"{level.Name}\"\n{warn}{verified}Kèm nhạc \"{level.MusicName}\"? Bạn chịu trách nhiệm về quyền chia sẻ bản nhạc này.",
                    ("Kèm nhạc", () => Run(true)), ("Không kèm nhạc", () => Run(false)), ("Hủy", null));
            else if (errors > 0 || replay == null)
                _ui.ShowChoice($"Xuất \"{level.Name}\"\n{warn}{verified}", ("Xuất", () => Run(false)), ("Hủy", null));
            else Run(false);
        }

        void WritePackage(string path, LevelData level, string musicPath, Replay replay)
        {
            string err = ExportTo(path, level, musicPath, replay);
            _ui.Toast(err == null ? "Đã xuất: " + path : "Không xuất được: " + err, 4f);
        }

        /// <summary>Ghi gói zip ra <paramref name="path"/> (qua .tmp) rồi đọc lại kiểm tra. Trả về null nếu thành công, ngược lại là lỗi.</summary>
        public string ExportTo(string path, LevelData level, string musicPath, Replay replay)
        {
            try
            {
                byte[] music = musicPath != null ? File.ReadAllBytes(musicPath) : null;
                var fmt = music != null ? AudioSniffer.Detect(music) : AudioFormat.Unknown;
                PackageMusicInfo info = null;
                if (level.HasUserSong)
                    info = new PackageMusicInfo
                    {
                        OriginalName = level.MusicName,
                        Sha256 = level.MusicHash,
                        DurationSec = _music.Clip != null && _music.ClipPath == musicPath ? _music.Clip.length : 0f,
                    };
                var bytes = LevelPackage.Build(level, music, fmt, info, replay, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                UserLevelStore.WriteAtomic(path, bytes);
                // Đọc lại thử đúng bằng bộ mở gói trước khi báo thành công.
                var check = LevelPackage.Open(File.ReadAllBytes(path));
                if (LevelHash.Compute(check.Level) != LevelHash.Compute(level)) throw new PackageException("gói đọc lại không khớp level");
                return null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is PackageException || e is ArgumentException || e is NotSupportedException)
            {
                Debug.LogWarning("Xuất level thất bại: " + e.Message);
                return e.Message;
            }
        }

        void PickImport() => _editor.Picker.Open("Nhập level (.zip)", new[] { "zip" }, ImportPackage);

        /// <summary>
        /// Nhập gói zip (FDD 9.2): đọc có trần, kiểm tra đủ bước bằng <see cref="LevelPackage"/>, giải mã thử nhạc, xem trước,
        /// xử lý trùng Id gốc, rồi mới ghi vào kho. Lỗi ở bước nào thì dừng ở đó, thư mục người dùng không đổi.
        /// </summary>
        public void ImportPackage(string path)
        {
            PackageContents p;
            try
            {
                var info = new FileInfo(path);
                if (info.Length > LevelPackage.MaxZipBytes) { _ui.Toast($"File zip lớn hơn {LevelPackage.MaxZipBytes / (1024 * 1024)} MB"); return; }
                p = LevelPackage.Open(File.ReadAllBytes(path), NewConfig());
            }
            catch (PackageException e) { _ui.ShowChoice("Không nhập được gói:\n" + e.Message, ("Đóng", null)); return; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                _ui.Toast("Không đọc được file: " + e.Message);
                return;
            }
            if (p.Music == null) { PreviewImport(p, null); return; }
            // Giải mã thử nhạc trước khi nhận (FDD 9.2 bước 2.6): ghi ra file tạm ngoài thư mục level.
            string tmp = Path.Combine(Application.temporaryCachePath, "import_check." + AudioSniffer.Extension(p.MusicFormat));
            try { File.WriteAllBytes(tmp, p.Music); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { _ui.Toast("Không kiểm tra được nhạc: " + e.Message); return; }
            _ui.Toast("Đang kiểm tra nhạc trong gói…");
            _music.Load(tmp, (clip, err) =>
            {
                float duration = clip != null ? clip.length : 0f;
                _music.Unload();
                try { File.Delete(tmp); } catch (IOException) { }
                if (err != null) { _ui.ShowChoice("Không nhập được gói: nhạc kèm theo hỏng (" + err + ")", ("Đóng", null)); return; }
                PreviewImport(p, duration);
            });
        }

        /// <summary>Ghi gói đã kiểm tra vào kho (bước cuối của nhập). Trả về null nếu thành công, ngược lại là lỗi.</summary>
        public string ImportContents(PackageContents p, string replaceId, out LevelData imported)
        {
            imported = null;
            try
            {
                var music = p.Music;
                imported = UserStore.Import(p.Level, p.Manifest.LevelId, music, music != null ? AudioSniffer.Extension(p.MusicFormat) : null,
                    p.ReplayVerified ? p.Replay : null, replaceId);
                return null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                Debug.LogWarning("Nhập level thất bại: " + e.Message);
                return e.Message;
            }
        }

        void PreviewImport(PackageContents p, float? musicSeconds)
        {
            var level = p.Level;
            float length = EditorQueries.EndX(level);
            string music = p.Music != null ? $"có nhạc ({musicSeconds ?? 0f:0} s)" : p.MusicMissing ? "cần nhạc nhưng gói không kèm" : "nhạc tự sinh";
            string text = $"Nhập \"{level.Name}\" của {(string.IsNullOrEmpty(level.Author) ? "?" : level.Author)}\n" +
                          $"{level.Objects.Count} object · dài {length:0} block · {music} · {(p.ReplayVerified ? "đã xác minh" : "chưa xác minh")}";
            if (p.Warnings.Count > 0) text += "\n" + string.Join("\n", p.Warnings.GetRange(0, Math.Min(3, p.Warnings.Count)));

            string origin = p.Manifest.LevelId;
            List<UserLevelEntry> same = origin.Length > 0 ? UserStore.FindByOrigin(origin) : new List<UserLevelEntry>();
            string hash = LevelHash.Compute(level);
            if (same.Exists(e => e.Hash == hash))
            {
                _ui.ShowChoice(text + "\n\nLevel này đã có trong Level của tôi.", ("Đóng", null));
                return;
            }
            void Do(string replaceId)
            {
                string err = ImportContents(p, replaceId, out _);
                _ui.Toast(err == null ? "Đã nhập level" : "Không ghi được level: " + err);
                ShowMyLevels();
            }
            if (same.Count > 0)
                _ui.ShowChoice(text + "\n\nĐã có bản khác của level này. Thay thế bản cũ?",
                    ("Giữ cả hai", () => Do(null)), ("Thay thế", () => Do(same[0].Id)), ("Hủy", null));
            else
                _ui.ShowChoice(text, ("Nhập", () => Do(null)), ("Hủy", null));
        }

        // ------------------------------------------------------------------ Vòng lặp

        void Update()
        {
            if (!ManualStepping) using (MarkerFrame.Auto()) Tick(Time.unscaledDeltaTime);
        }

        void LateUpdate()
        {
            if (!ManualStepping) using (MarkerFrame.Auto()) Render(Time.unscaledDeltaTime);
        }

        /// <summary>Khi bật, frame chỉ chạy qua <see cref="AdvanceFrame"/> (test và công cụ chụp hình).</summary>
        public bool ManualStepping { get; set; }

        /// <summary>Chạy một frame với thời gian cho trước, tất định, không phụ thuộc đồng hồ thật.</summary>
        public void AdvanceFrame(float dt)
        {
            using (MarkerFrame.Auto())
            {
                Tick(dt);
                Render(dt);
            }
        }

        void Tick(float dt)
        {
            _visualTime += dt;
            _ui.Tick(dt);
            _music.Update();
            _editor.Picker.Tick();
            bool escClosesDialog = _ui.DialogOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
            if (escClosesDialog) _ui.HideDialog();

            if (_editor.IsOpen && !_editor.IsPlaytesting)
            {
                _editor.Tick(dt);
                return;
            }
            if (_ui.DialogOpen || _editor.Picker.BrowserOpen || escClosesDialog) return;

            if (_sim == null)
            {
                if (_ui.Current == UIScreen.Settings || _ui.Current == UIScreen.LevelSelect || _ui.Current == UIScreen.MyLevels || _ui.Current == UIScreen.Menu)
                {
                    if (InputReader.PausePressed() && _ui.Current != UIScreen.Menu) ShowMenu();
                }
                return;
            }

            // Chơi thử: Esc về editor ngay (FDD 5.4); P vẫn tạm dừng.
            if (_playtest != null && InputReader.KeyPressed(Key.Escape)) { ReturnToEditor(); return; }

            if (_ui.Current == UIScreen.Results)
                return;

            if (InputReader.PausePressed())
            {
                if (_paused) Resume();
                else Pause();
            }
            if (_paused)
                return;

            if (InputReader.KeyPressed(Key.Z)) PlaceCheckpoint();
            if (InputReader.KeyPressed(Key.X)) RemoveCheckpoint();

            switch (_sim.Status)
            {
                case SimStatus.Running:
                    using (MarkerSim.Auto()) RunTicks(dt);
                    break;
                case SimStatus.Dead:
                    _deathTimer += dt;
                    if (_deathTimer >= _config.respawnDelay)
                        Restart();
                    break;
                case SimStatus.Completed:
                    _completeTimer += dt;
                    if (_completeTimer >= 1.2f)
                        ShowResults();
                    break;
            }

            using (MarkerHud.Auto()) _ui.SetProgress(_sim.Progress, _attempt, _practice);
            using (MarkerAudio.Auto()) if (_musicOn) _audio.SyncMusic(MusicTime());
        }

        void RunTicks(float dt)
        {
            // Trigger Time Warp (TimeScale của mô phỏng) đổi nhịp thời gian thật cùng với hệ số tốc độ do người dùng chọn.
            float speed = SimSpeedMultiplier * _sim.TimeScale;
            int ticks = _runner.Advance(dt * speed);
            // Gán từng lần bấm/thả vào đúng tick theo timestamp (thời gian thật của một tick chia cho hệ số tốc độ).
            double tickReal = PhysicsConfig.TickDt / Math.Max(0.01f, speed);
            _input.BeginFrame(ticks, tickReal, _runner.Alpha * tickReal);
            var trace = _playtest != null ? _editor.Trace : null;
            for (int i = 0; i < ticks && _sim.Status == SimStatus.Running; i++)
            {
                var input = _autoplay != null ? _autoplay.Next(_sim.Tick + 1) : _input.NextTick();
                if (_recording) _recorder.Record(_sim.Tick + 1, input);
                _sim.Step(input);
                if (trace != null)
                {
                    var p = _sim.Players[0];
                    if (_sim.Tick % PlaytestTrace.PathEveryTicks == 0) trace.AddPoint(new Vector2(p.X, p.Y));
                    if (input.Pressed && _playtest.ShowClicks) trace.AddClick(new Vector2(p.X, p.Y));
                }
                HandleEvents();
            }
        }

        void HandleEvents()
        {
            var events = _sim.Events;
            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                var p = _sim.Players[Mathf.Clamp(e.Player, 0, GameSimulation.MaxPlayers - 1)];
                var pos = new Vector2(p.X, p.Y);
                switch (e.Type)
                {
                    case SimEventType.Died:
                        _audio.StopMusic();
                        _audio.Death();
                        _world.DeathBurst(pos, e.Player == 0 ? Palette.PlayerPrimary : Palette.PlayerSecondary);
                        ReportProgress();
                        if (_playtest != null)
                        {
                            // Cờ tại điểm chết gần nhất (FDD 5.4).
                            _editor.Trace.HasDeath = true;
                            _editor.Trace.Death = pos;
                        }
                        break;
                    case SimEventType.Completed:
                        LastRunCompleted = true;
                        _audio.Win();
                        _world.Pulse(pos, Color.white, 6f);
                        if (_playtest != null) _editor.Trace.Completed = true;
                        OnRunCompleted();
                        break;
                    case SimEventType.Script:
                        _fx.OnTrigger(e.Object);
                        break;
                    case SimEventType.Orb:
                        _world.Pulse(ObjectPos(e.Object), _visuals.Get(_sim.Level.Objects[e.Object].Type).Color);
                        break;
                    case SimEventType.Pad:
                        _world.Pulse(ObjectPos(e.Object), _visuals.Get(_sim.Level.Objects[e.Object].Type).Color, 1.6f);
                        break;
                    case SimEventType.Coin:
                    case SimEventType.Item:
                        _world.Pulse(ObjectPos(e.Object), _visuals.Get(_sim.Level.Objects[e.Object].Type).Color, 2.5f);
                        break;
                    case SimEventType.Portal:
                    case SimEventType.Teleport:
                        if (e.Object >= 0)
                        {
                            _world.Pulse(ObjectPos(e.Object), _visuals.Get(_sim.Level.Objects[e.Object].Type).Color, 3.5f);
                        }
                        break;
                }
            }
            events.Clear();
        }

        Vector2 ObjectPos(int index)
        {
            ref readonly var o = ref _sim.Level.Objects[index];
            return new Vector2(o.X, o.Y);
        }

        void ShowResults()
        {
            ReportProgress();
            _audio.StopMusic();
            _ui.ShowResults(_sim.Level.Source.Name, Mathf.FloorToInt(_sim.Progress * 100f), _sim.ElapsedSeconds, _attempt, _practice);
        }

        void Render(float dt)
        {
            if (_editor.IsOpen && !_editor.IsPlaytesting)
            {
                _editor.Render(dt, _visualTime);
                return;
            }
            if (_sim == null) return;
            float alpha = _sim.Status == SimStatus.Running && !_paused ? _runner.Alpha : 1f;

            MarkerPlayers.Begin();
            for (int i = 0; i < GameSimulation.MaxPlayers; i++)
            {
                if (i >= _sim.PlayerCount)
                {
                    if (_sim.Status == SimStatus.Running) _playerViews[i].SetVisible(false);
                    continue;
                }
                _playerViews[i].Render(_sim.PreviousPlayers[i], _sim.Players[i], alpha, _sim.HorizontalSpeed, _paused ? 0f : dt, _config, _sim.IconHidden, _sim.TrailMode);
            }
            MarkerPlayers.End();

            if (_fx.Update(_paused ? 0f : dt)) ApplyLevelLook();

            var main = _sim.Players[0];
            var rp = _playerViews[0].Position;
            float camX = main.Alive ? rp.x : main.X;
            if (!_paused)
            {
                _sim.ShakeOffset(out float shakeX, out float shakeY);
                _cam.ShakeX = shakeX;
                _cam.ShakeY = shakeY;
            }
            using (MarkerCamera.Auto()) _cam.Follow(main, camX, main.Alive ? rp.y : main.Y, _sim.Mirrored, _sim.Direction, dt);
            using (MarkerWorld.Auto()) _world.Render(_cam, main, dt, false);
            using (MarkerLevel.Auto())
            {
                _levelView.ShowEditorOnly = GameSettings.ShowHitboxes;
                _levelView.UpdateWindow(_cam.Range, _sim, _visualTime);
            }
            _hitboxes.Render();
        }

        // ------------------------------------------------------------------ Chơi thử từ editor

#if UNITY_EDITOR
        /// <summary>File do Level Editor ghi trước khi vào Play mode ("Test từ đây").</summary>
        public static string PlaytestPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", "dashclone_playtest.json"));

        void TryStartEditorPlaytest()
        {
            string path = PlaytestPath;
            if (!File.Exists(path)) return;
            try
            {
                var root = MiniJson.Parse(File.ReadAllText(path)) as Dictionary<string, object>;
                File.Delete(path);
                if (root == null) return;
                var level = LevelSerializer.FromJson((string)root["level"]);
                float x = root.TryGetValue("startX", out var sx) && sx is double d ? (float)d : 0f;
                bool practice = root.TryGetValue("practice", out var pr) && pr is bool b && b;
                StartCustomLevel(level, x, practice);
                _ui.Toast($"Chơi thử \"{level.Name}\" từ x = {x:0.#}");
            }
            catch (Exception e)
            {
                Debug.LogError("Không đọc được level chơi thử: " + e.Message);
            }
        }
#endif
    }
}
