using System;
using System.Collections.Generic;
using DashClone.Core;
using UnityEngine;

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
        public InputReader Input => _input;
        public int Attempts => _attempt;
        public bool LastRunCompleted { get; private set; }

        SpriteFactory _sprites;
        ObjectVisuals _visuals;
        CameraRig _cam;
        LevelView _levelView;
        TriggerEffects _fx;
        WorldView _world;
        readonly PlayerView[] _playerViews = new PlayerView[GameSimulation.MaxPlayers];
        InputReader _input;
        readonly FixedStepRunner _runner = new FixedStepRunner();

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
            _fx = new TriggerEffects(_levelView, _cam);
            _playerViews[0] = new PlayerView(transform, _sprites, spriteMaterial, Palette.PlayerPrimary, "Player");
            _playerViews[1] = new PlayerView(transform, _sprites, spriteMaterial, Palette.PlayerSecondary, "Player2");
            _playerViews[0].SetVisible(false);
            _playerViews[1].SetVisible(false);

            // Tạo trong Awake (không phải field initializer): constructor của MonoBehaviour có thể chạy
            // trước khi Input System sẵn sàng hoặc trong chu kỳ vào/ra Play mode, làm action bị tắt.
            _input = new InputReader();

            LoadCatalog();
            StartLevel(0);
        }

        void OnEnable() => _input?.SetEnabled(true);
        void OnDisable() => _input?.SetEnabled(false);

        PhysicsConfig NewConfig() => physics != null ? physics.CreateRuntimeCopy() : new PhysicsConfig();

        void OnDestroy()
        {
            _input?.Dispose();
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
            _input.Clear();
            _world.ClearEffects();

            _sim.Reset();
            _fx.Reset(_sim.Level);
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
        }

        void ApplyLevelLook()
        {
            _cam.Camera.backgroundColor = Color.Lerp(_fx.Background, Color.black, 0.1f);
            _world.SetColors(_fx.Background, _fx.Ground);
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
            // Gán từng lần bấm/thả vào đúng tick theo timestamp.
            double tickReal = PhysicsConfig.TickDt;
            _input.BeginFrame(ticks, tickReal, _runner.Alpha * tickReal);
            for (int i = 0; i < ticks && _sim.Status == SimStatus.Running; i++)
            {
                var input = _input.NextTick();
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
                        _world.DeathBurst(pos, e.Player == 0 ? Palette.PlayerPrimary : Palette.PlayerSecondary);
                        break;
                    case SimEventType.Completed:
                        LastRunCompleted = true;
                        _world.Pulse(pos, Color.white, 6f);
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

            if (_fx.Update(dt)) ApplyLevelLook();

            var main = _sim.Players[0];
            var rp = _playerViews[0].Position;
            float camX = main.Alive ? rp.x : main.X;
            _cam.Follow(main, camX, main.Alive ? rp.y : main.Y, _sim.Mirrored, _sim.Direction, dt);
            _world.Render(_cam, main, dt, false);
            _levelView.UpdateWindow(_cam.LeftX, _cam.RightX, _sim, _visualTime);
        }
    }
}
