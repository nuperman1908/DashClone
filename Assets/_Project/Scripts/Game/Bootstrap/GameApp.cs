using System;
using System.Collections.Generic;
using DashClone.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DashClone.Game
{
    /// <summary>
    /// Điểm vào của game: dựng Presentation, chạy vòng lặp tick cố định (TECH_PLAN 3).
    /// Chưa có menu (tập 13): vào Play là chơi level đầu tiên trong danh mục; chết thì hồi sinh, thắng thì sang level kế.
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

        public static GameApp Instance { get; private set; }

        public GameSimulation Simulation => _sim;
        public LevelCatalog Catalog => catalog;
        public int Attempts => _attempt;
        public bool LastRunCompleted { get; private set; }

        SpriteFactory _sprites;
        ObjectVisuals _visuals;
        CameraRig _cam;
        LevelView _levelView;
        WorldView _world;
        readonly PlayerView[] _playerViews = new PlayerView[GameSimulation.MaxPlayers];
        readonly FixedStepRunner _runner = new FixedStepRunner();
        bool _wasHeld;

        readonly List<LevelData> _levels = new List<LevelData>();
        PhysicsConfig _config;
        GameSimulation _sim;
        int _levelIndex = -1;
        int _attempt;
        float _deathTimer;
        float _completeTimer;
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
            _playerViews[0] = new PlayerView(transform, _sprites, spriteMaterial, Palette.PlayerPrimary, "Player");
            _playerViews[1] = new PlayerView(transform, _sprites, spriteMaterial, Palette.PlayerSecondary, "Player2");
            _playerViews[0].SetVisible(false);
            _playerViews[1].SetVisible(false);

            LoadCatalog();
            StartLevel(0);
        }

        PhysicsConfig NewConfig() => physics != null ? physics.CreateRuntimeCopy() : new PhysicsConfig();

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void LoadCatalog()
        {
            _levels.Clear();
            if (catalog == null) return;
            foreach (var asset in catalog.levels)
            {
                if (asset == null) continue;
                try
                {
                    _levels.Add(LevelSerializer.FromJson(asset.text));
                }
                catch (FormatException e)
                {
                    Debug.LogError($"Level '{asset.name}' lỗi định dạng: {e.Message}", asset);
                }
            }
        }

        // ------------------------------------------------------------------ Luồng màn hình

        /// <summary>Bắt đầu một level trong danh mục.</summary>
        public void StartLevel(int index)
        {
            if (index < 0 || index >= _levels.Count) return;
            _levelIndex = index;
            BeginSession(_levels[index]);
        }

        void BeginSession(LevelData level)
        {
            _config = NewConfig();
            var baked = LevelBaker.Bake(level, _config);
            _sim = new GameSimulation(baked, _config);
            _attempt = 0;
            LastRunCompleted = false;

            _levelView.Bind(baked, _cam.HalfWidth * 2f);
            var bg = Palette.Hex(level.BackgroundColor);
            _cam.Camera.backgroundColor = Color.Lerp(bg, Color.black, 0.1f);
            _world.SetColors(bg, Palette.Hex(level.GroundColor));
            Restart();
        }

        /// <summary>Lượt mới từ đầu level.</summary>
        void Restart()
        {
            if (_sim == null) return;
            _attempt++;
            _deathTimer = 0f;
            _completeTimer = 0f;
            _runner.Reset();
            _world.ClearEffects();

            _sim.Reset();

            for (int i = 0; i < GameSimulation.MaxPlayers; i++)
            {
                bool on = i < _sim.PlayerCount;
                _playerViews[i].SetVisible(on);
                if (on) _playerViews[i].Snap(_sim.Players[i]);
            }
            _cam.Snap(_sim.Players[0], false);
            _world.Render(_cam, _sim.Players[0], 0f, true);
            _levelView.ReleaseAll();
        }

        // ------------------------------------------------------------------ Vòng lặp

        void Update() => Tick(Time.unscaledDeltaTime);

        void LateUpdate() => Render(Time.unscaledDeltaTime);

        void Tick(float dt)
        {
            _visualTime += dt;
            if (_sim == null)
                return;

            switch (_sim.Status)
            {
                case SimStatus.Running:
                    RunTicks(dt);
                    break;
                case SimStatus.Dead:
                    _deathTimer += dt;
                    if (_deathTimer >= _config.respawnDelay)
                        Restart();
                    break;
                case SimStatus.Completed:
                    _completeTimer += dt;
                    if (_completeTimer >= 1.2f)
                        StartLevel((_levelIndex + 1) % _levels.Count);
                    break;
            }
        }

        void RunTicks(float dt)
        {
            int ticks = _runner.Advance(dt);
            if (ticks == 0)
                return; // frame quá ngắn: để dành lần bấm cho frame sau
            // Đọc nút một lần mỗi frame. Lần bấm mới (nếu có) giao cho tick đầu tiên của frame (tập 7 làm chính xác hơn).
            bool held = JumpHeld();
            bool pressed = held && !_wasHeld;
            _wasHeld = held;
            for (int i = 0; i < ticks && _sim.Status == SimStatus.Running; i++)
            {
                var input = new TickInput { Held = held, Pressed = pressed && i == 0 };
                _sim.Step(input);
                HandleEvents();
            }
        }

        /// <summary>Nút nhảy đang được giữ: Space, W, mũi tên lên, chuột trái hoặc chạm màn hình (GDD 1).</summary>
        static bool JumpHeld()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var touch = Touchscreen.current;
            return (kb != null && (kb.spaceKey.isPressed || kb.wKey.isPressed || kb.upArrowKey.isPressed))
                || (mouse != null && mouse.leftButton.isPressed)
                || (touch != null && touch.primaryTouch.press.isPressed);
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
                        _world.DeathBurst(pos, e.Player == 0 ? Palette.PlayerPrimary : Palette.PlayerSecondary);
                        break;
                    case SimEventType.Completed:
                        LastRunCompleted = true;
                        _world.Pulse(pos, Color.white, 6f);
                        break;
                }
            }
            events.Clear();
        }

        void Render(float dt)
        {
            if (_sim == null) return;
            float alpha = _sim.Status == SimStatus.Running ? _runner.Alpha : 1f;

            for (int i = 0; i < GameSimulation.MaxPlayers; i++)
            {
                if (i >= _sim.PlayerCount)
                {
                    if (_sim.Status == SimStatus.Running) _playerViews[i].SetVisible(false);
                    continue;
                }
                _playerViews[i].Render(_sim.PreviousPlayers[i], _sim.Players[i], alpha, _sim.HorizontalSpeed, dt, _config);
            }

            var main = _sim.Players[0];
            var rp = _playerViews[0].Position;
            float camX = main.Alive ? rp.x : main.X;
            _cam.Follow(main, camX, main.Alive ? rp.y : main.Y, false, 1, dt);
            _world.Render(_cam, main, dt, false);
            _levelView.UpdateWindow(_cam.LeftX, _cam.RightX, _sim, _visualTime);
        }
    }
}
