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
    /// Menu → Chọn level → Chơi → (Chết → hồi sinh) / (Thắng → kết quả) → Menu (GDD 6).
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
        public int Attempts => _attempt;
        public bool LastRunCompleted { get; private set; }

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
        int _attempt;
        bool _practice;
        readonly List<SimSnapshot> _checkpoints = new List<SimSnapshot>();
        float _deathTimer;
        float _completeTimer;
        bool _paused;
        Replay.Player _autoplay;
        float _visualTime;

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
            _hitboxes = new HitboxView(spriteMaterial);
            _audio = new AudioSystem(gameObject);

            if (CreateEventSystem) EnsureEventSystem();
            // Tạo trong Awake (không phải field initializer): constructor của MonoBehaviour có thể chạy
            // trước khi Input System sẵn sàng hoặc trong chu kỳ vào/ra Play mode, làm action bị tắt.
            _input = new InputReader();
            _ui = new GameUI(transform, new UIFactory(_sprites.White), Application.isEditor);
            WireUi();
            _editor = new EditorController(transform, _cam, _world, _levelView, _visuals, spriteMaterial, new UIFactory(_sprites.White),
                () => physics != null ? physics.CreateRuntimeCopy() : new PhysicsConfig(), msg => _ui.Toast(msg))
            {
                SaveHandler = SaveUserLevel,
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

        void OnEnable() => _input?.SetEnabled(true);
        void OnDisable() => _input?.SetEnabled(false);

        void OnDestroy()
        {
            _hitboxes?.Dispose();
            _editor?.Dispose();
            _input?.Dispose();
            GameSettings.Save();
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
            _ui.EditorClicked += () =>
            {
                _audio.Click();
                if (OpenLevelEditorHook != null) OpenLevelEditorHook();
                else _ui.Toast("Mở Level Editor từ menu DashClone trong Unity Editor");
            };
            _ui.QuitClicked += Quit;
            _ui.BackClicked += () => { _audio.Click(); ShowMenu(); };
            _ui.LevelChosen += (i, practice) => StartLevel(i, practice);
            _ui.BundledLevelCopyClicked += CopyBundledLevel;
            _ui.MyLevelsClicked += () => { _audio.Click(); ShowMyLevels(); };
            _ui.NewUserLevelClicked += () => { _audio.Click(); OpenInGameEditor(UserStore.Create(UserLevelAuthor).Id); };
            _ui.UserLevelPlayClicked += id => { _audio.Click(); StartUserLevel(id, false); };
            _ui.UserLevelEditClicked += id => { _audio.Click(); OpenInGameEditor(id); };
            _ui.UserLevelDuplicateClicked += id => UserLevelAction(() => { UserStore.Duplicate(id, UserLevelAuthor); _ui.Toast("Đã nhân bản level"); });
            _ui.UserLevelDeleteClicked += id => UserLevelAction(() => { UserStore.Delete(id); _ui.Toast("Đã xóa level"); });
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
            ApplyMenuLook();
            ShowMyLevels();
        }

        /// <summary>Chơi một level người dùng theo Id; level lỗi chỉ hiện thông báo, không văng.</summary>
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
            _levelIndex = -1;
            _customLevel = null;
            _userLevelId = id;
            _startX = 0f;
            BeginSession(level, practice, null);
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
            BeginSession(_levels[index], practice, autoplay);
        }

        /// <summary>Chơi thử một level bất kỳ (từ Level Editor), bắt đầu tại x cho trước.</summary>
        public void StartCustomLevel(LevelData level, float startX, bool practice)
        {
            _levelIndex = -1;
            _customLevel = level;
            _userLevelId = null;
            _startX = Mathf.Max(0f, startX);
            BeginSession(level, practice, null);
        }

        void BeginSession(LevelData level, bool practice, Replay autoplay)
        {
            _config = physics != null ? physics.CreateRuntimeCopy() : new PhysicsConfig();
            var baked = LevelBaker.Bake(level, _config);
            _sim = new GameSimulation(baked, _config);
            _practice = practice;
            _checkpoints.Clear();
            _attempt = 0;
            _autoplay = autoplay != null ? new Replay.Player(autoplay) : null;
            LastRunCompleted = false;

            _levelView.Bind(baked, _cam.HalfWidth * 2f);
            _hitboxes.Bind(_sim, _cam.Camera);
            var bg = Palette.Hex(level.BackgroundColor);
            _cam.Camera.backgroundColor = Color.Lerp(bg, Color.black, 0.1f);
            _world.SetColors(bg, Palette.Hex(level.GroundColor));
            AudioClip song = null;
            if (!string.IsNullOrEmpty(level.Song))
            {
                song = Resources.Load<AudioClip>(MusicFolder + level.Song);
                if (song == null)
                    Debug.LogWarning($"Không tìm thấy nhạc '{level.Song}' trong Resources/{MusicFolder}, dùng nhạc tự sinh.");
            }
            _audio.PrepareMusic(level.Bpm, level.Name, song, level.SongOffset);
            _ui.SetPracticeLabel(_practice);
            Restart();
        }

        void EndSession()
        {
            _sim = null;
            _autoplay = null;
            _paused = false;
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

            if (_practice && _checkpoints.Count > 0)
            {
                _sim.Restore(_checkpoints[_checkpoints.Count - 1]);
                _fx.CatchUp(_sim);
            }
            else
            {
                if (_startX > 0f) _sim.ResetAt(_startX);
                else _sim.Reset();
                _fx.Reset(_sim.Level);
            }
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
            _audio.PlayMusicAt(MusicTime());
            _ui.Show(UIScreen.Hud);
        }

        void ApplyLevelLook()
        {
            _cam.Camera.backgroundColor = Color.Lerp(_fx.Background, Color.black, 0.1f);
            _world.SetColors(_fx.Background, _fx.Ground);
        }

        float MusicTime() => _sim.ElapsedSeconds + _startX / _config.Speed(_sim.Level.Source.StartSpeed);

        void Pause()
        {
            if (_sim == null || _ui.Current != UIScreen.Hud) return;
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
            if (_sim.Status == SimStatus.Running) _audio.PlayMusicAt(MusicTime());
            _ui.Show(UIScreen.Hud);
        }

        void TogglePractice()
        {
            _audio.Click();
            _practice = !_practice;
            _checkpoints.Clear();
            _ui.SetPracticeLabel(_practice);
            _ui.Toast(_practice ? "Practice: bật — Z đặt checkpoint, X xóa" : "Practice: tắt");
        }

        void ExitToMenu()
        {
            _audio.Click();
            ReportProgress();
            if (_customLevel != null) _ui.Toast("Kết thúc chơi thử");
            ShowMenu();
        }

        /// <summary>Đặt checkpoint tại trạng thái hiện tại (chỉ trong practice).</summary>
        public void PlaceCheckpoint()
        {
            if (!_practice || _sim == null || _sim.Status != SimStatus.Running) return;
            _checkpoints.Add(_sim.Capture());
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
            if (_sim == null || _autoplay != null) return;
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

            if (_editor.IsOpen)
            {
                _editor.Tick(dt);
                return;
            }

            if (_sim == null)
            {
                if (_ui.Current == UIScreen.Settings || _ui.Current == UIScreen.LevelSelect || _ui.Current == UIScreen.MyLevels || _ui.Current == UIScreen.Menu)
                {
                    if (InputReader.PausePressed() && _ui.Current != UIScreen.Menu) ShowMenu();
                }
                return;
            }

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
            using (MarkerAudio.Auto()) _audio.SyncMusic(MusicTime());
        }

        void RunTicks(float dt)
        {
            int ticks = _runner.Advance(dt * SimSpeedMultiplier);
            // Gán từng lần bấm/thả vào đúng tick theo timestamp (thời gian thật của một tick chia cho hệ số tốc độ).
            double tickReal = PhysicsConfig.TickDt / Math.Max(0.01f, SimSpeedMultiplier);
            _input.BeginFrame(ticks, tickReal, _runner.Alpha * tickReal);
            for (int i = 0; i < ticks && _sim.Status == SimStatus.Running; i++)
            {
                var input = _autoplay != null ? _autoplay.Next(_sim.Tick + 1) : _input.NextTick();
                _sim.Step(input);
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
                        break;
                    case SimEventType.Completed:
                        LastRunCompleted = true;
                        _audio.Win();
                        _world.Pulse(pos, Color.white, 6f);
                        break;
                    case SimEventType.Script:
                        _fx.OnTrigger(e.Object);
                        break;
                    case SimEventType.Orb:
                        _audio.Orb();
                        _world.Pulse(ObjectPos(e.Object), _visuals.Get(_sim.Level.Objects[e.Object].Type).Color);
                        break;
                    case SimEventType.Pad:
                        _audio.Pad();
                        _world.Pulse(ObjectPos(e.Object), _visuals.Get(_sim.Level.Objects[e.Object].Type).Color, 1.6f);
                        break;
                    case SimEventType.Portal:
                    case SimEventType.Teleport:
                        if (e.Object >= 0)
                        {
                            _audio.Portal();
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
            if (_editor.IsOpen)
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
                _playerViews[i].Render(_sim.PreviousPlayers[i], _sim.Players[i], alpha, _sim.HorizontalSpeed, _paused ? 0f : dt, _config);
            }
            MarkerPlayers.End();

            if (_fx.Update(_paused ? 0f : dt)) ApplyLevelLook();

            var main = _sim.Players[0];
            var rp = _playerViews[0].Position;
            float camX = main.Alive ? rp.x : main.X;
            using (MarkerCamera.Auto()) _cam.Follow(main, camX, main.Alive ? rp.y : main.Y, _sim.Mirrored, _sim.Direction, dt);
            using (MarkerWorld.Auto()) _world.Render(_cam, main, dt, false);
            using (MarkerLevel.Auto())
            {
                _levelView.ShowEditorOnly = GameSettings.ShowHitboxes;
                _levelView.UpdateWindow(_cam.LeftX, _cam.RightX, _sim, _visualTime);
            }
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
