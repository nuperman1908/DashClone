using System;

namespace DashClone.Core
{
    /// <summary>
    /// Mô phỏng tất định một lượt chơi (TECH_PLAN 3). Không dùng UnityEngine, không cấp phát trong <see cref="Step"/>.
    /// Mỗi tick: input → vận tốc theo form → di chuyển x, y → va chạm solid và y-snap → hazard →
    /// portal/pad/orb (theo x rồi theo chỉ số) → thắng → sự kiện.
    /// </summary>
    public sealed class GameSimulation
    {
        public const int MaxPlayers = 2;
        const float Eps = 0.0005f;

        public readonly PhysicsConfig Config;
        public readonly BakedLevel Level;
        public readonly SimEventBuffer Events = new SimEventBuffer();

        public readonly PlayerState[] Players = new PlayerState[MaxPlayers];
        /// <summary>Trạng thái ở tick trước, cho Presentation nội suy.</summary>
        public readonly PlayerState[] PreviousPlayers = new PlayerState[MaxPlayers];
        public int PlayerCount { get; private set; } = 1;

        public int Tick { get; private set; }
        public SimStatus Status { get; private set; }
        public int SpeedIndex;
        /// <summary>Icon gây ra cái chết, -1 nếu chưa chết.</summary>
        public int DeadPlayer { get; private set; } = -1;

        int _currentPlayer;

        public GameSimulation(BakedLevel level, PhysicsConfig config)
        {
            Level = level ?? throw new ArgumentNullException(nameof(level));
            Config = config ?? throw new ArgumentNullException(nameof(config));
            Reset();
        }

        public float HorizontalSpeed => Config.Speed(SpeedIndex);
        public float ElapsedSeconds => Tick * PhysicsConfig.TickDt;
        public float FinishX => Level.FinishX;

        /// <summary>Tiến độ 0..1 theo x của icon chính.</summary>
        public float Progress
        {
            get
            {
                float p = Players[0].X / Math.Max(0.001f, Level.FinishX);
                return p < 0f ? 0f : p > 1f ? 1f : p;
            }
        }

        public float HalfSize(in PlayerState p) => Config.playerSize * 0.5f * (p.Mini ? Config.miniScale : 1f);

        public void Reset() => Reset(new StartState(Level.Source));

        void Reset(in StartState start)
        {
            var src = Level.Source;
            Tick = 0;
            Status = SimStatus.Running;
            DeadPlayer = -1;
            SpeedIndex = start.Speed;
            PlayerCount = 1;

            var p = new PlayerState
            {
                X = 0f,
                Gravity = start.GravityFlipped ? -1 : 1,
                Form = start.Form,
                Mini = start.Mini,
                Alive = true,
            };
            float h = HalfSize(p);
            p.Y = h;
            p.OnGround = p.Gravity > 0;
            Players[0] = p;
            Players[1] = default;
            PreviousPlayers[0] = p;
            PreviousPlayers[1] = default;
            Events.Clear();
        }

        // ------------------------------------------------------------------ Step

        public void Step(in TickInput rawInput)
        {
            if (Status != SimStatus.Running)
                return;

            var input = rawInput;
            if (input.Pressed) input.Held = true;

            Tick++;
            for (int i = 0; i < MaxPlayers; i++)
                PreviousPlayers[i] = Players[i];

            // Mỗi icon chạy một lượt (tập 10 thêm icon thứ hai cho chế độ dual).
            for (int i = 0; i < PlayerCount && Status == SimStatus.Running; i++)
            {
                _currentPlayer = i;
                StepPlayer(i, input);
            }
        }

        void StepPlayer(int index, in TickInput input)
        {
            ref var p = ref Players[index];
            if (input.Pressed) p.PressBuffered = true;
            if (!input.Held) p.PressBuffered = false;

            float dt = PhysicsConfig.TickDt;
            var form = FormRegistry.Get(p.Form);
            form.UpdateVelocity(this, ref p, input);

            // 3. Trục x: tốc độ ngang không đổi.
            p.X += HorizontalSpeed * dt;
            // 4. Trục y: như game gốc (PlayerObject::updateJump chạy trước, rồi mới cộng vị trí) —
            //    vận tốc đã cập nhật ở bước 2 nhân dt (Euler bán ẩn). Nhờ vậy apex cube = 2.128 ≈ 2.1333 đo được.
            p.Y += p.VelY * dt;

            bool wasGround = p.OnGround;
            ResolveSolids(ref p, form);
            if (p.OnGround && !wasGround)
                Emit(SimEventType.Land, ref p);

            // Rơi khỏi thế giới (trọng lực ngược mà không có trần) thì chết.
            if (Math.Abs(p.Y) > Config.worldKillY)
            {
                p.Alive = false;
                Die(index);
                return;
            }

            if (p.X >= Level.FinishX)
            {
                Status = SimStatus.Completed;
                Emit(SimEventType.Completed, ref p);
            }
        }

        void Die(int index)
        {
            Status = SimStatus.Dead;
            DeadPlayer = index;
            Players[index].Alive = false;
            Events.Add(SimEventType.Died, index, -1, Tick);
        }

        // ------------------------------------------------------------------ Va chạm (tập này: chỉ sàn y = 0)

        void ResolveSolids(ref PlayerState p, IFormBehaviour form)
        {
            float h = HalfSize(p);
            int s = p.Gravity;
            float ly = p.Y * s;
            float lv = p.VelY * s;
            p.OnGround = false;
            p.OnCeiling = false;

            // Mặt phẳng biên trong hệ trọng lực: sàn y = 0 luôn tồn tại, chưa có trần.
            float floorWorld = 0f;
            float ceilWorld = float.PositiveInfinity;
            float localFloor = s > 0 ? floorWorld : -ceilWorld;
            float localCeil = s > 0 ? ceilWorld : -floorWorld;

            float groundSurface = float.NegativeInfinity;
            float ceilSurface = float.PositiveInfinity;

            if (localFloor > groundSurface && ly - h <= localFloor + Eps)
                groundSurface = localFloor;
            if (localCeil < ceilSurface && ly + h >= localCeil - Eps)
                ceilSurface = localCeil;

            bool grounded = !float.IsNegativeInfinity(groundSurface);
            bool ceiled = !float.IsPositiveInfinity(ceilSurface);
            if (grounded)
            {
                ly = groundSurface + h;
                if (lv < 0f) lv = 0f;
                p.OnGround = true;
            }
            if (ceiled)
            {
                if (ly + h > ceilSurface)
                    ly = ceilSurface - h;
                if (lv > 0f) lv = 0f;
                p.OnCeiling = true;
                p.RobotBoosting = false;
            }

            p.Y = ly * s;
            p.VelY = lv * s;
        }

        // ------------------------------------------------------------------ API cho form và object

        public void Emit(SimEventType type, ref PlayerState p, int obj = -1)
            => Events.Add(type, _currentPlayer, obj, Tick);
    }
}
