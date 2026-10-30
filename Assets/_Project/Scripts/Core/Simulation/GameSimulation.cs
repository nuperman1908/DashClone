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
        const int QueryCapacity = 256;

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
        /// <summary>+1 chạy sang phải, -1 sang trái (tùy chọn Reverse của pad/orb).</summary>
        public int Direction = 1;
        /// <summary>Mirror portal: chỉ đảo hình ảnh, không đổi vật lý.</summary>
        public bool Mirrored;
        /// <summary>Trigger Gravity: hệ số nhân trọng lực của mọi form (1 = bình thường).</summary>
        public float GravityScale = 1f;
        /// <summary>Trigger Time Warp: hệ số nhịp thời gian thật (Presentation nhân vào thời gian frame; mô phỏng không đổi).</summary>
        public float TimeScale = 1f;
        /// <summary>Trigger Player Control: dừng nhảy (input bị bỏ qua) và dừng chạy ngang.</summary>
        public bool JumpDisabled, MoveDisabled;
        /// <summary>Trigger Hide/Show Player: ẩn icon khi true. Chỉ hình ảnh, Presentation đọc.</summary>
        public bool IconHidden;
        /// <summary>Trigger Trail: 0 tự động theo form, 1 luôn vẽ vệt, 2 tắt vệt. Chỉ hình ảnh.</summary>
        public byte TrailMode;
        public bool Dual { get; private set; }
        /// <summary>Icon gây ra cái chết, -1 nếu chưa chết.</summary>
        public int DeadPlayer { get; private set; } = -1;

        readonly bool[][] _activated;
        readonly int[] _query = new int[QueryCapacity];
        readonly int[] _query2 = new int[QueryCapacity];
        readonly int[] _query3 = new int[QueryCapacity];
        int _currentPlayer;

        // ---- Trạng thái trigger (GDD 5.5) ----
        /// <summary>
        /// Sức chứa ban đầu của hàng đợi Move/Spawn. Không phải giới hạn: đầy thì nới gấp đôi
        /// (chỉ cấp phát lúc đó, chơi bình thường vẫn không cấp phát).
        /// </summary>
        public const int InitialTaskCapacity = 64;
        readonly float[] _offX;
        readonly float[] _offY;
        readonly bool[] _hidden;
        MoveTask[] _moves = new MoveTask[InitialTaskCapacity];
        int _moveCount;
        SpawnTask[] _spawns = new SpawnTask[InitialTaskCapacity];
        int _spawnCount;
        int _nextXTrigger;
        /// <summary>Tick hoàn thành level do Trigger End, -1 nếu chưa có.</summary>
        int _endTick = -1;

        // ---- Rotate, Scale, Follow, Shake (E16) ----
        /// <summary>Biên độ rung của Shake mỗi đơn vị strength (block).</summary>
        public const float ShakeAmplitude = 0.03f;
        /// <summary>Chu kỳ lấy mẫu của Shake khi interval = 0 (tick), tức 60 lần mỗi giây.</summary>
        const int DefaultShakeStep = 4;
        /// <summary>Góc xoay cộng thêm của từng object (radian, ngược chiều kim đồng hồ), chồng lên góc gốc trong level.</summary>
        readonly float[] _rot;
        /// <summary>Hệ số phóng hình vẽ của từng object (mặc định 1), kẹp trong [1/MaxScale, MaxScale].</summary>
        readonly float[] _scale;
        MotionTask[] _motions = new MotionTask[InitialTaskCapacity];
        int _motionCount;
        float _shakeStrength;
        int _shakeStart;
        int _shakeEnd;
        int _shakeStep = DefaultShakeStep;

        // ---- Touch và Collision (E15): trigger luôn theo dõi, không chạy theo x ----
        /// <summary>Khoảng nhìn của Touch quanh icon chính (Core không biết camera): phía sau và phía trước, tính bằng block.</summary>
        public const float TouchViewBehind = 6f;
        public const float TouchViewAhead = 13f;
        readonly bool[] _collInside;
        bool _wasHeld;

        // ---- Logic thời gian và ngẫu nhiên (giai đoạn 6) ----
        /// <summary>Bộ đếm giờ theo chỉ số dày đặc <see cref="BakedObject.TimerSlot"/>. Đếm theo tick mô phỏng, không phụ thuộc Time Warp.</summary>
        readonly TimerState[] _timers;
        /// <summary>Con trỏ của từng trigger Sequence: số group đã spawn (theo chỉ số object).</summary>
        readonly int[] _seq;

        public GameSimulation(BakedLevel level, PhysicsConfig config)
        {
            Level = level ?? throw new ArgumentNullException(nameof(level));
            Config = config ?? throw new ArgumentNullException(nameof(config));
            _activated = new bool[MaxPlayers][];
            for (int i = 0; i < MaxPlayers; i++)
                _activated[i] = new bool[level.Count];
            _offX = new float[level.Count];
            _offY = new float[level.Count];
            _hidden = new bool[level.Count];
            _rot = new float[level.Count];
            _scale = new float[level.Count];
            _collInside = new bool[level.Count];
            _timers = new TimerState[level.TimerCount];
            _seq = new int[level.Count];
            Reset();
        }

        // ------------------------------------------------------------------ Object động (trigger)

        /// <summary>Độ dời hiện tại của object do trigger Move (0 với object tĩnh).</summary>
        public float OffsetX(int i) => _offX[i];
        public float OffsetY(int i) => _offY[i];

        /// <summary>Object bị Toggle tắt: không va chạm, không vẽ.</summary>
        public bool IsHidden(int i) => _hidden[i];

        /// <summary>Góc xoay thêm do trigger Rotate (radian, ngược chiều kim đồng hồ). Hình vẽ xoay thêm góc này so với Rot gốc.</summary>
        public float RotationOf(int i) => _rot[i];

        /// <summary>Hệ số phóng hình vẽ do trigger Scale (1 = nguyên bản). Hitbox không đổi kích thước.</summary>
        public float ScaleOf(int i) => _scale[i];

        public Aabb BoundsOf(int i)
        {
            if (_rot[i] != 0f) return ShapeOf(i).Bounds;
            var b = Level.Objects[i].Shape.Bounds;
            if (!Level.IsDynamic[i]) return b;
            return new Aabb(b.MinX + _offX[i], b.MinY + _offY[i], b.MaxX + _offX[i], b.MaxY + _offY[i]);
        }

        public Shape ShapeOf(int i)
        {
            var s = Level.Objects[i].Shape;
            if (!Level.IsDynamic[i]) return s;
            if (_rot[i] != 0f)
            {
                // Xoay hitbox quanh tâm object (x, y); hộp thành hộp nghiêng (OBB), tròn chỉ đổi tâm.
                ref readonly var o = ref Level.Objects[i];
                float r = _rot[i];
                float c = (float)Math.Cos(r), sn = (float)Math.Sin(r);
                float dx = s.CenterX - o.X, dy = s.CenterY - o.Y;
                float cx = o.X + _offX[i] + dx * c - dy * sn;
                float cy = o.Y + _offY[i] + dx * sn + dy * c;
                if (s.Kind == ShapeKind.Circle)
                    return Shape.CircleShape(cx, cy, s.Radius);
                return Shape.Oriented(cx, cy, s.HalfW, s.HalfH, (float)Math.Atan2(s.Sin, s.Cos) + r);
            }
            s.CenterX += _offX[i];
            s.CenterY += _offY[i];
            s.Bounds = new Aabb(s.Bounds.MinX + _offX[i], s.Bounds.MinY + _offY[i], s.Bounds.MaxX + _offX[i], s.Bounds.MaxY + _offY[i]);
            return s;
        }

        public SlopeTriangle SlopeOf(int i)
        {
            var t = Level.Objects[i].Slope;
            if (!Level.IsDynamic[i]) return t;
            t.Left += _offX[i];
            t.Right += _offX[i];
            t.Bottom += _offY[i];
            t.Top += _offY[i];
            return t;
        }

        /// <summary>
        /// Truy vấn object một loại: lưới tĩnh + danh sách object động, bỏ object đang ẩn.
        /// Kết quả tăng dần theo chỉ số (tức theo x) để xử lý tất định.
        /// </summary>
        int Query(SpatialGrid grid, ObjectCategory category, in Aabb area, int[] buf)
        {
            int n = grid.Query(area, buf);
            int m = 0;
            for (int k = 0; k < n; k++)
                if (!_hidden[buf[k]]) buf[m++] = buf[k];
            var dyn = Level.DynamicByCategory[(int)category];
            var wide = area.Expanded(0.01f);
            for (int d = 0; d < dyn.Length && m < buf.Length; d++)
            {
                int i = dyn[d];
                if (_hidden[i] || !BoundsOf(i).Overlaps(wide)) continue;
                int pos = m++;
                while (pos > 0 && buf[pos - 1] > i) { buf[pos] = buf[pos - 1]; pos--; }
                buf[pos] = i;
            }
            return m;
        }

        public float HorizontalSpeed => MoveDisabled ? 0f : Config.Speed(SpeedIndex);
        /// <summary>Bước thời gian của trục dọc (vận tốc dọc và trọng lực), = tick × <see cref="PhysicsConfig.verticalTimeScale"/>.</summary>
        public float DtY => PhysicsConfig.TickDt * Config.verticalTimeScale;
        /// <summary>Bước thời gian cho phần trọng lực của form: <see cref="DtY"/> nhân <see cref="GravityScale"/>.</summary>
        public float DtG => DtY * GravityScale;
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

        /// <summary>
        /// Nửa cạnh hộp ngoài dùng để chạm portal, pad, orb. GD dùng m_width của người chơi: 30 px, wave 10 px
        /// (toggleDartMode), spider 27 px (toggleSpiderMode), nhân scale mini. Va chạm khối vẫn dùng <see cref="HalfSize"/>.
        /// </summary>
        public float TriggerHalfSize(in PlayerState p)
        {
            float k = p.Form == FormKind.Wave ? 10f / 30f : p.Form == FormKind.Spider ? 27f / 30f : 1f;
            return HalfSize(p) * k;
        }

        /// <summary>
        /// Bất tử khi chơi thử (FDD F23): chạm hazard, cạnh solid hay bị kẹp đều không chết. Lượt chơi bất tử không
        /// được dùng để xác minh level. Mặc định tắt.
        /// </summary>
        public bool IgnoreDamage;

        public void Reset() => Reset(new StartState(Level.Source));

        void Reset(in StartState start)
        {
            var src = Level.Source;
            Tick = 0;
            Status = SimStatus.Running;
            DeadPlayer = -1;
            SpeedIndex = start.Speed;
            Direction = 1;
            Mirrored = false;
            GravityScale = 1f;
            TimeScale = 1f;
            JumpDisabled = false;
            MoveDisabled = false;
            Dual = false;
            PlayerCount = 1;
            // Item Persistent: nhớ pickup đã nhặt và phần chỉnh tay của item được giữ, rồi trả lại sau khi xóa trạng thái.
            if (_anyPersistent)
            {
                if (_keepPickup == null || _keepPickup.Length != Level.Count) _keepPickup = new bool[Level.Count];
                var items = Level.Items;
                for (int k = 0; k < items.Length; k++)
                    _keepPickup[items[k]] = _itemPersistent[Level.Objects[items[k]].Item] && IsCollected(items[k]);
            }
            for (int i = 0; i < MaxPlayers; i++)
                Array.Clear(_activated[i], 0, _activated[i].Length);
            for (int i = 0; i < ItemSlots; i++)
                if (!_itemPersistent[i]) _itemBonus[i] = 0;
            if (_anyPersistent)
            {
                var items = Level.Items;
                for (int k = 0; k < items.Length; k++)
                    if (_keepPickup[items[k]]) _activated[0][items[k]] = true;
            }
            ResetTriggers(0f);

            var p = new PlayerState
            {
                X = 0f,
                Gravity = start.GravityFlipped ? -1 : 1,
                Form = start.Form,
                Mini = start.Mini,
                Alive = true,
            };
            float h = HalfSize(p);
            if (!start.FreeMode)
                ApplyCorridor(ref p, h, float.NaN);
            p.Y = p.Gravity > 0
                ? (p.HasCorridor ? p.CorridorBottom : 0f) + h
                : (p.HasCorridor ? p.CorridorTop - h : h);
            p.OnGround = p.Gravity > 0 || p.HasCorridor;
            Players[0] = p;
            Players[1] = default;
            PreviousPlayers[0] = p;
            PreviousPlayers[1] = default;
            Events.Clear();
        }

        /// <summary>
        /// Bắt đầu lại tại vị trí x (nút "Test từ đây" của editor). Dùng thiết lập đầu level;
        /// object phía trước x không được kích hoạt.
        /// </summary>
        public void ResetAt(float startX) => ResetAt(startX, new StartState(Level.Source));

        /// <summary>
        /// Bắt đầu tại x với form, tốc độ, trọng lực, cỡ cho trước (điểm xuất phát của editor, FDD 14.4;
        /// tính bằng <see cref="StartState.At"/>). Object phía trước x không được kích hoạt.
        /// </summary>
        /// <param name="startY">Độ cao tâm icon lúc xuất hiện ("Thử từ đây": giữa màn hình editor). NaN thì đứng trên sàn
        /// (hoặc đáy/đỉnh vùng chơi) như đầu level; ngược lại vùng chơi của form có biên được dựng quanh độ cao này.</param>
        public void ResetAt(float startX, in StartState start, float startY = float.NaN)
        {
            Reset(start);
            ResetTriggers(startX);
            ref var p = ref Players[0];
            p.X = startX;
            if (!float.IsNaN(startY))
            {
                float h = HalfSize(p);
                if (!start.FreeMode)
                    ApplyCorridor(ref p, startY, float.NaN);
                float y = Math.Max(startY, h);
                if (p.HasCorridor) y = Math.Min(Math.Max(y, p.CorridorBottom + h), p.CorridorTop - h);
                p.Y = y;
                // Chỉ đứng yên khi chạm đúng sàn/biên theo hướng trọng lực; cao hơn thì rơi xuống.
                p.OnGround = p.Gravity > 0
                    ? y <= (p.HasCorridor ? p.CorridorBottom : 0f) + h
                    : p.HasCorridor && y >= p.CorridorTop - h;
            }
            PreviousPlayers[0] = p;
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

            // Trigger: object di chuyển trước khi người chơi va chạm trong tick này.
            UpdateMoves();
            UpdateMotions();
            UpdateTimers();
            ProcessSpawns();
            ProcessTouch(in input);

            // Dual có thể bật giữa tick: chỉ chạy những icon có từ đầu tick.
            int count = PlayerCount;
            for (int i = 0; i < count && Status == SimStatus.Running; i++)
            {
                _currentPlayer = i;
                // Player Control "dừng nhảy": form và orb coi như không có input (touch trigger vẫn nhận input thật).
                StepPlayer(i, JumpDisabled ? TickInput.None : input);
            }
            // Icon thứ hai vừa sinh ra trong tick này: bắt đầu nội suy từ chính nó.
            if (PlayerCount > count)
                PreviousPlayers[1] = Players[1];

            if (Status != SimStatus.Dead)
            {
                ProcessCollisions();
                ProcessCounts();
                ProcessTimeEvents();
                ProcessTouchActivated();
                FireXTriggers();
                ProcessSpawns();
                if (_endTick >= 0 && Tick >= _endTick && Status == SimStatus.Running)
                {
                    Status = SimStatus.Completed;
                    Emit(SimEventType.Completed, ref Players[0]);
                }
            }
        }

        /// <summary>
        /// Trigger vị trí có touch=true (GD key 11): chạy đúng một lần khi hộp người chơi giao với hộp của trigger.
        /// Cờ "đã chạy" nằm ở <c>_activated[0]</c> của chính trigger (đi theo snapshot, như Count).
        /// </summary>
        void ProcessTouchActivated()
        {
            var list = Level.TouchActivated;
            for (int k = 0; k < list.Length; k++)
            {
                int idx = list[k];
                if (_activated[0][idx] || _hidden[idx]) continue;
                var tb = BoundsOf(idx);
                for (int i = 0; i < PlayerCount; i++)
                {
                    float h = HalfSize(Players[i]);
                    if (!tb.Overlaps(Aabb.FromCenter(Players[i].X, Players[i].Y, h, h))) continue;
                    _activated[0][idx] = true;
                    Fire(idx);
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ Item, Count, Random (E18)

        /// <summary>
        /// Hạt giống của trigger Random. Kết quả mỗi lần tung chỉ phụ thuộc hạt giống, tick lúc chạy và chỉ số trigger
        /// (không có trạng thái ẩn), nên cùng level, cùng input, cùng hạt giống thì chạy lại ra y hệt, kể cả sau khi khôi phục checkpoint.
        /// </summary>
        public uint RandomSeed;

        /// <summary>
        /// Bộ đếm của một mã item: tổng "amount" của các vật phẩm cùng mã đã nhặt. Suy ra từ trạng thái kích hoạt
        /// (nằm trong snapshot) nên checkpoint khôi phục bộ đếm, không cần trạng thái riêng.
        /// </summary>
        public int ItemCount(int item)
        {
            int n = 0;
            var items = Level.Items;
            for (int k = 0; k < items.Length; k++)
            {
                ref readonly var o = ref Level.Objects[items[k]];
                if (o.Item == item && IsCollected(items[k])) n += o.Count;
            }
            return item >= 0 && item < _itemBonus.Length ? n + _itemBonus[item] : n;
        }

        /// <summary>Số item tối đa (mã 1..9999 như <see cref="ParamSchema.MaxItemId"/>).</summary>
        const int ItemSlots = 10000;

        /// <summary>
        /// Phần chỉnh tay của bộ đếm item (Item Edit): bộ đếm = tổng pickup đã nhặt + phần này. Nằm trong snapshot.
        /// </summary>
        readonly int[] _itemBonus = new int[ItemSlots];
        /// <summary>Item Persistent: giữ giá trị qua <see cref="Reset()"/> và <see cref="ResetAt(float)"/> (không nằm trong snapshot; xóa bằng <see cref="ClearPersistentItems"/>).</summary>
        readonly bool[] _itemPersistent = new bool[ItemSlots];
        bool _anyPersistent;
        bool[] _keepPickup;

        /// <summary>Bỏ mọi đánh dấu Item Persistent (level mới, bộ giải, hash cần trạng thái sạch).</summary>
        public void ClearPersistentItems()
        {
            Array.Clear(_itemPersistent, 0, _itemPersistent.Length);
            _anyPersistent = false;
        }

        /// <summary>Đặt bộ đếm của <paramref name="item"/> về <paramref name="value"/> (điều chỉnh phần chỉnh tay).</summary>
        void SetItemCount(int item, int value)
        {
            if (item <= 0 || item >= ItemSlots) return;
            value = Math.Max(-LevelBaker.MaxItemValue, Math.Min(LevelBaker.MaxItemValue, value));
            _itemBonus[item] += value - ItemCount(item);
        }

        static bool CompareItems(int op, int a, int b)
        {
            switch (op)
            {
                case 0: return a == b;
                case 1: return a != b;
                case 2: return a > b;
                case 3: return a >= b;
                case 4: return a < b;
                default: return a <= b;
            }
        }

        /// <summary>Reset Group: đưa object trong group về trạng thái ban đầu, bỏ các tác vụ chuyển động đang chạy trên group.</summary>
        void ResetGroup(int group)
        {
            StopMoves(group);
            foreach (int m in Level.GroupMembers(group))
            {
                _hidden[m] = Level.Objects[m].StartHidden;
                _offX[m] = 0f;
                _offY[m] = 0f;
                _rot[m] = 0f;
                _scale[m] = 1f;
                for (int i = 0; i < MaxPlayers; i++)
                    _activated[i][m] = false;
            }
        }

        /// <summary>
        /// Trigger Count: khi bộ đếm đạt <see cref="BakedObject.Count"/> thì chạy đúng một lần (cờ xong nằm ở
        /// <c>_activated[0]</c> của chính trigger, đi theo snapshot). Spawn gọi group đích, ngược lại hiện/ẩn group.
        /// </summary>
        void ProcessCounts()
        {
            var counts = Level.CountTriggers;
            for (int k = 0; k < counts.Length; k++)
            {
                int idx = counts[k];
                if (_activated[0][idx]) continue;
                ref readonly var o = ref Level.Objects[idx];
                if (ItemCount(o.Item) < o.Count) continue;
                _activated[0][idx] = true;
                ApplyGroupEffect(in o, o.On);
                Events.Add(SimEventType.Script, 0, idx, Tick);
            }
        }

        /// <summary>Mã băm tất định từ tick, chỉ số trigger và hạt giống: nguồn ngẫu nhiên của Random và Advanced Random.</summary>
        uint RollHash(int idx)
        {
            uint h = unchecked((uint)Tick * 0x9E3779B1u ^ (uint)idx * 0x85EBCA6Bu ^ RandomSeed * 0xC2B2AE35u);
            h = unchecked((h ^ (h >> 15)) * 0x2C1B3C6Du);
            h = unchecked((h ^ (h >> 12)) * 0x297A2D39u);
            h ^= h >> 15;
            return h;
        }

        /// <summary>Tung xu cho trigger Random: true = trúng (spawn target1), false = trượt (spawn target2). Chance 0 không bao giờ trúng, 100 luôn trúng.</summary>
        bool RollRandom(int idx, float chance) => (RollHash(idx) % 10000u) / 100f < chance;

        /// <summary>Chọn một group của Advanced Random theo trọng số; -1 nếu mọi trọng số bằng 0.</summary>
        int PickWeighted(int idx, in BakedObject o)
        {
            float total = 0f;
            int last = -1;
            for (int k = 0; k < o.Weights.Length; k++)
            {
                total += o.Weights[k];
                if (o.Weights[k] > 0f) last = k;
            }
            if (last < 0) return -1;
            float r = (RollHash(idx) % 10000u) / 10000f * total;
            float acc = 0f;
            for (int k = 0; k < o.Weights.Length; k++)
            {
                acc += o.Weights[k];
                if (r < acc && o.Weights[k] > 0f) return k;
            }
            return last; // chỉ xảy ra khi làm tròn số thực đẩy r lên bằng tổng
        }

        // ------------------------------------------------------------------ Bộ đếm giờ (Time, Time Event, Time Control)

        /// <summary>Mỗi tick cộng <c>TickDt × mult</c> vào các bộ đếm đang chạy; chạm giờ dừng thì kẹp lại và dừng hẳn.</summary>
        void UpdateTimers()
        {
            for (int k = 0; k < _timers.Length; k++)
            {
                ref var t = ref _timers[k];
                if (!t.Running) continue;
                t.Time += PhysicsConfig.TickDt * t.Mult;
                if (t.Stop > 0f && t.Time >= t.Stop)
                {
                    t.Time = t.Stop;
                    t.Running = false;
                }
            }
        }

        /// <summary>
        /// Trigger Time Event: khi bộ đếm đã khởi động và đạt giờ của trigger thì chạy đúng một lần (cờ xong nằm ở
        /// <c>_activated[0]</c> của chính trigger, đi theo snapshot). Trigger Time chạy lại thì cờ được xóa.
        /// </summary>
        void ProcessTimeEvents()
        {
            var events = Level.TimeEvents;
            for (int k = 0; k < events.Length; k++)
            {
                int idx = events[k];
                if (_activated[0][idx]) continue;
                ref readonly var o = ref Level.Objects[idx];
                ref readonly var t = ref _timers[o.TimerSlot];
                if (!t.Started || t.Time < o.TimeValue) continue;
                _activated[0][idx] = true;
                ApplyGroupEffect(in o, o.On);
                Events.Add(SimEventType.Script, 0, idx, Tick);
            }
        }

        /// <summary>Trigger Time: đặt lại bộ đếm và cho các Time Event dùng chung mã kích hoạt lại được.</summary>
        void StartTimer(in BakedObject o)
        {
            ref var t = ref _timers[o.TimerSlot];
            t.Time = o.TimeValue;
            t.Mult = o.TimeMult;
            t.Stop = o.TimeStop;
            t.Running = true;
            t.Started = true;
            var events = Level.TimeEvents;
            for (int k = 0; k < events.Length; k++)
                if (Level.Objects[events[k]].TimerSlot == o.TimerSlot)
                    _activated[0][events[k]] = false;
        }

        /// <summary>Giờ hiện tại (s) của bộ đếm theo mã; 0 nếu level không có bộ đếm đó hoặc chưa khởi động.</summary>
        public float TimerValue(int timerId)
        {
            int slot = Level.TimerSlotOf(timerId);
            return slot < 0 ? 0f : _timers[slot].Time;
        }

        /// <summary>Bộ đếm này đang chạy không (đã khởi động, chưa tạm dừng hay chạm giờ dừng).</summary>
        public bool IsTimerRunning(int timerId)
        {
            int slot = Level.TimerSlotOf(timerId);
            return slot >= 0 && _timers[slot].Running;
        }

        /// <summary>
        /// Trigger On Death chạy ngay lúc chết (mô phỏng dừng sau đó nên không xếp hàng Spawn): Spawn gọi thẳng trigger
        /// trong group đích, ngược lại hiện/ẩn group. Hiệu ứng nằm trong trạng thái snapshot nên checkpoint hoàn tác được.
        /// </summary>
        void FireDeathTriggers()
        {
            var deaths = Level.DeathTriggers;
            for (int k = 0; k < deaths.Length; k++)
            {
                ref readonly var o = ref Level.Objects[deaths[k]];
                if (o.SpawnMode)
                {
                    foreach (int m in Level.GroupMembers(o.TargetGroup))
                        if (Level.Objects[m].Category == ObjectCategory.Script)
                            Fire(m);
                }
                else SetGroupVisible(o.TargetGroup, o.On);
                Events.Add(SimEventType.Script, 0, deaths[k], Tick);
            }
        }

        // ------------------------------------------------------------------ Trigger (GDD 5.5)

        /// <summary>Kích hoạt các trigger có x ≤ x của icon chính, theo thứ tự x.</summary>
        void FireXTriggers()
        {
            var xt = Level.XTriggers;
            float x = Players[0].X;
            while (_nextXTrigger < xt.Length && Level.Objects[xt[_nextXTrigger]].X <= x)
                Fire(xt[_nextXTrigger++]);
        }

        void Fire(int idx)
        {
            ref readonly var o = ref Level.Objects[idx];
            switch (o.Type)
            {
                case ObjectType.TriggerCount:
                    if (!o.Instant) return; // theo dõi bằng ProcessCounts
                    // Instant Count: kiểm tra đúng lúc icon đi qua x.
                    if (ItemCount(o.Item) >= o.Count) ApplyGroupEffect(in o, o.On);
                    break;
                case ObjectType.TriggerCollision:
                    if (!o.Instant) return; // theo dõi bằng ProcessCollisions
                    // Instant Collision: kiểm tra đúng lúc icon đi qua x (onExit đảo điều kiện: kích hoạt khi không chạm).
                    if (BlocksOverlap(o.BlockA, o.BlockB) != o.OnExit) ApplyGroupEffect(in o, o.On);
                    break;
                case ObjectType.TriggerTouch:
                case ObjectType.TriggerOnDeath:
                    return; // luôn theo dõi bằng ProcessTouch / Die, Spawn gọi vào cũng không làm gì
                case ObjectType.TriggerRandom:
                    QueueSpawn(RollRandom(idx, o.Chance) ? o.TargetGroup : o.TargetGroup2, o.Delay);
                    break;
                case ObjectType.TriggerTimeEvent:
                    return; // luôn theo dõi bằng ProcessTimeEvents
                case ObjectType.TriggerTime:
                    StartTimer(in o);
                    break;
                case ObjectType.TriggerTimeControl:
                {
                    // Chỉ tác dụng khi bộ đếm đã khởi động; chạy tiếp không làm sống lại bộ đếm đã chạm giờ dừng.
                    ref var tc = ref _timers[o.TimerSlot];
                    if (tc.Started && (o.Halt || tc.Stop <= 0f || tc.Time < tc.Stop)) tc.Running = !o.Halt;
                    break;
                }
                case ObjectType.TriggerSequence:
                {
                    int n = o.Targets.Length;
                    int i = _seq[idx];
                    if (i >= n)
                    {
                        if (o.SeqMode == 0) break;
                        i = o.SeqMode == 1 ? 0 : n - 1;
                    }
                    if (n == 0) break;
                    QueueSpawn(o.Targets[i], o.Delay);
                    _seq[idx] = i + 1;
                    break;
                }
                case ObjectType.TriggerAdvancedRandom:
                {
                    int pick = PickWeighted(idx, in o);
                    if (pick >= 0) QueueSpawn(o.Targets[pick], o.Delay);
                    break;
                }
                case ObjectType.TriggerStop:
                    if (o.StopMode == 0) StopMoves(o.TargetGroup);
                    else PauseMoves(o.TargetGroup, o.StopMode == 1);
                    break;
                case ObjectType.TriggerPlayerControl:
                    JumpDisabled = o.StopJump;
                    MoveDisabled = o.StopMove;
                    break;
                case ObjectType.TriggerGravity:
                    GravityScale = o.Factor;
                    break;
                case ObjectType.TriggerTimeWarp:
                    TimeScale = o.Factor;
                    break;
                case ObjectType.TriggerFollowPlayerY:
                    AddMotion(in o);
                    break;
                case ObjectType.TriggerItemEdit:
                {
                    int c = ItemCount(o.Item);
                    int v = o.ItemValue;
                    int r = o.ItemOp == 0 ? v : o.ItemOp == 1 ? c + v : o.ItemOp == 2 ? c - v : o.ItemOp == 3 ? c * v : (v == 0 ? c : c / v);
                    SetItemCount(o.Item, r);
                    break;
                }
                case ObjectType.TriggerItemCompare:
                {
                    int b = o.ItemB > 0 ? ItemCount(o.ItemB) : o.ItemValue;
                    QueueSpawn(CompareItems(o.ItemOp, ItemCount(o.Item), b) ? o.TargetGroup : o.TargetGroup2, o.Delay);
                    break;
                }
                case ObjectType.TriggerItemPersistent:
                    if (o.Item > 0 && o.Item < ItemSlots)
                    {
                        _itemPersistent[o.Item] = o.Persistent;
                        if (o.Persistent) _anyPersistent = true;
                    }
                    break;
                case ObjectType.TriggerResetGroup:
                    ResetGroup(o.TargetGroup);
                    break;
                case ObjectType.TriggerMove:
                    if (_moveCount == _moves.Length) Array.Resize(ref _moves, _moves.Length * 2);
                    float moveDx = o.MoveX, moveDy = o.MoveY;
                    if (o.DestGroup > 0) MoveToTarget(in o, out moveDx, out moveDy);
                    _moves[_moveCount++] = new MoveTask
                        {
                            Group = o.TargetGroup,
                            StartTick = Tick,
                            Ticks = Math.Max(1, (int)Math.Round(o.Duration * PhysicsConfig.TickRate)),
                            Dx = moveDx,
                            Dy = moveDy,
                            Easing = o.Easing,
                            Rate = o.Rate,
                            LockX = o.LockX,
                            LockY = o.LockY,
                            LastRefX = Players[0].X,
                            LastRefY = Players[0].Y,
                        };
                    break;
                case ObjectType.TriggerRotate:
                case ObjectType.TriggerScale:
                case ObjectType.TriggerFollow:
                case ObjectType.TriggerAreaMove:
                case ObjectType.TriggerAreaRotate:
                case ObjectType.TriggerAdvancedFollow:
                case ObjectType.TriggerKeyframe:
                    AddMotion(in o);
                    break;
                case ObjectType.TriggerShake:
                    _shakeStrength = o.Strength;
                    _shakeStart = Tick;
                    _shakeEnd = Tick + Math.Max(1, (int)Math.Round(o.Duration * PhysicsConfig.TickRate));
                    _shakeStep = o.Interval <= 0f ? DefaultShakeStep : Math.Max(1, (int)Math.Round(o.Interval * PhysicsConfig.TickRate));
                    break;
                case ObjectType.TriggerToggle:
                    SetGroupVisible(o.TargetGroup, o.On);
                    break;
                case ObjectType.TriggerSpawn:
                    QueueSpawn(o.TargetGroup, o.Delay);
                    break;
                case ObjectType.TriggerEnd:
                    if (_endTick < 0) _endTick = Tick + (int)Math.Round(o.Delay * PhysicsConfig.TickRate);
                    break;
                case ObjectType.TriggerPlayerVisible:
                    IconHidden = !o.On;
                    break;
                case ObjectType.TriggerPlayerTrail:
                    TrailMode = (byte)(o.On ? 1 : 2);
                    break;
                case ObjectType.TriggerReverse:
                    Direction = -Direction;
                    break;
                case ObjectType.TriggerTeleport:
                    TeleportToGroup(o.TargetGroup);
                    break;
            }
            // Color, Alpha, Pulse, Camera chỉ ảnh hưởng hình ảnh: Presentation đọc sự kiện này.
            Events.Add(SimEventType.Script, 0, idx, Tick);
        }

        /// <summary>
        /// Move tới group đích (GD: Move to target): độ dời = vị trí hiện tại (kể cả đã bị Move) của object đầu trong group đích
        /// trừ vị trí tâm (object đầu của group center, hoặc của group target nếu không đặt center), tính một lần lúc kích hoạt.
        /// Thiếu group nào thì không dời. DestAxis giới hạn trục.
        /// </summary>
        void MoveToTarget(in BakedObject o, out float dx, out float dy)
        {
            dx = 0f;
            dy = 0f;
            if (!TryGroupPosition(o.DestGroup, out float tx, out float ty)) return;
            if (!TryGroupPosition(o.CenterGroup > 0 ? o.CenterGroup : o.TargetGroup, out float cx, out float cy)) return;
            if (o.DestAxis != 2) dx = tx - cx;
            if (o.DestAxis != 1) dy = ty - cy;
        }

        /// <summary>Vị trí hiện tại của object đầu trong group (đã cộng độ dời của Move). False nếu group rỗng.</summary>
        bool TryGroupPosition(int group, out float x, out float y)
        {
            foreach (int m in Level.GroupMembers(group))
            {
                x = Level.Objects[m].X + _offX[m];
                y = Level.Objects[m].Y + _offY[m];
                return true;
            }
            x = 0f;
            y = 0f;
            return false;
        }

        /// <summary>
        /// Trigger Teleport: đặt y của icon chính bằng y hiện tại (kể cả đã bị Move) của object đầu tiên trong group.
        /// Chỉ đổi y: dịch x sẽ làm sai thứ tự trigger theo x. Group rỗng thì không làm gì.
        /// </summary>
        /// <summary>Group còn ít nhất một object đang hiện (đích hợp lệ của orb teleport).</summary>
        public bool HasLiveGroupMember(int group)
        {
            foreach (int m in Level.GroupMembers(group))
                if (!_hidden[m]) return true;
            return false;
        }

        /// <summary>
        /// Orb teleport: đặt y của người chơi bằng y (đã cộng độ dời Move) của một object đang hiện trong group.
        /// Chọn ngẫu nhiên tất định theo tick, <paramref name="salt"/> (chỉ số orb) và hạt giống level, như trigger Random.
        /// </summary>
        public void TeleportToGroupRandom(int player, ref PlayerState p, int group, int salt)
        {
            int live = 0;
            foreach (int m in Level.GroupMembers(group))
                if (!_hidden[m]) live++;
            if (live == 0) return;
            uint h = unchecked((uint)Tick * 0x9E3779B1u ^ (uint)salt * 0x85EBCA6Bu ^ RandomSeed * 0xC2B2AE35u);
            h = unchecked((h ^ (h >> 15)) * 0x2C1B3C6Du);
            h = unchecked((h ^ (h >> 12)) * 0x297A2D39u);
            h ^= h >> 15;
            int pick = (int)(h % (uint)live);
            foreach (int m in Level.GroupMembers(group))
            {
                if (_hidden[m] || pick-- > 0) continue;
                float y = Level.Objects[m].Y + _offY[m];
                p.Y = y;
                PreviousPlayers[player].Y = y;
                return;
            }
        }

        void TeleportToGroup(int group)
        {
            foreach (int m in Level.GroupMembers(group))
            {
                float y = Level.Objects[m].Y + _offY[m];
                Players[0].Y = y;
                PreviousPlayers[0].Y = y;
                return;
            }
        }

        /// <summary>
        /// Trigger Stop: bỏ mọi Move, Rotate, Scale, Follow đang chạy trên group, object giữ nguyên vị trí, góc, cỡ hiện tại.
        /// Giữ thứ tự các tác vụ còn lại.
        /// </summary>
        /// <summary>
        /// Tạm dừng (<paramref name="pause"/> = true) hoặc tiếp tục mọi Move, Rotate, Scale, Follow đang chạy trên group.
        /// Tiếp tục dời tick bắt đầu đúng bằng thời gian đã dừng nên tiến độ không nhảy.
        /// </summary>
        void PauseMoves(int group, bool pause)
        {
            for (int i = 0; i < _moveCount; i++)
            {
                if (_moves[i].Group != group || _moves[i].Paused == pause) continue;
                if (pause) _moves[i].PauseTick = Tick;
                else _moves[i].StartTick += Tick - _moves[i].PauseTick;
                _moves[i].Paused = pause;
            }
            for (int i = 0; i < _motionCount; i++)
            {
                if (_motions[i].Group != group || _motions[i].Paused == pause) continue;
                if (pause) _motions[i].PauseTick = Tick;
                else _motions[i].StartTick += Tick - _motions[i].PauseTick;
                _motions[i].Paused = pause;
            }
        }

        void StopMoves(int group)
        {
            int w = 0;
            for (int i = 0; i < _moveCount; i++)
                if (_moves[i].Group != group) _moves[w++] = _moves[i];
            _moveCount = w;
            w = 0;
            for (int i = 0; i < _motionCount; i++)
                if (_motions[i].Group != group) _motions[w++] = _motions[i];
            _motionCount = w;
        }

        /// <summary>Số tick của thời lượng <paramref name="seconds"/>; 0 giây = 0 tick = chạy tới khi bị Stop (Follow, Area Move, Area Rotate, Advanced Follow).</summary>
        static int ForeverTicks(float seconds) => seconds <= 0f ? 0 : Math.Max(1, (int)Math.Round(seconds * PhysicsConfig.TickRate));

        /// <summary>Tạo tác vụ chuyển động (Rotate, Scale, Follow, Area *, Advanced Follow, Keyframe) từ trigger <paramref name="o"/>. Tâm quay/phóng cố định tại thời điểm kích hoạt.</summary>
        void AddMotion(in BakedObject o)
        {
            if (_motionCount == _motions.Length) Array.Resize(ref _motions, _motions.Length * 2);
            bool followY = o.Type == ObjectType.TriggerFollowPlayerY;
            bool advFollow = o.Type == ObjectType.TriggerAdvancedFollow;
            bool follow = o.Type == ObjectType.TriggerFollow || followY;
            var t = new MotionTask
            {
                Type = o.Type,
                Group = o.TargetGroup,
                Ref = followY ? 0 : follow || advFollow ? o.FollowGroup : o.CenterGroup,
                StartTick = Tick,
                Easing = o.Easing,
                Rate = o.Rate,
                LockRot = o.LockRot,
                XMod = o.XMod,
                YMod = o.YMod,
            };
            if (advFollow)
            {
                t.Ticks = ForeverTicks(o.Duration);
                t.Speed = o.Speed;
                t.Accel = o.Accel;
                t.Range = o.Range;
                t.Vel = o.Accel <= 0f ? o.Speed : 0f; // accel = 0: đạt tốc độ tối đa ngay
            }
            else if (follow)
            {
                // Duration = 0: theo tới khi bị Stop.
                t.Ticks = ForeverTicks(o.Duration);
                var refs = Level.GroupMembers(t.Ref);
                if (followY)
                {
                    t.LastRefY = Players[0].Y; // Follow Player Y: theo độ dời dọc của icon chính kể từ lúc kích hoạt
                }
                else if (refs.Length > 0)
                {
                    t.LastRefX = _offX[refs[0]];
                    t.LastRefY = _offY[refs[0]];
                }
            }
            else if (o.Type == ObjectType.TriggerAreaMove)
            {
                t.Ticks = ForeverTicks(o.Duration);
                t.Dx = o.MoveX;
                t.Dy = o.MoveY;
                t.Range = o.Range;
            }
            else if (o.Type == ObjectType.TriggerKeyframe)
            {
                t.Ticks = Math.Max(1, (int)Math.Round(o.Duration * PhysicsConfig.TickRate));
                t.Path = o.Path;
                t.Loop = o.Loop;
            }
            else
            {
                bool area = o.Type == ObjectType.TriggerAreaRotate;
                t.Ticks = area ? ForeverTicks(o.Duration) : Math.Max(1, (int)Math.Round(o.Duration * PhysicsConfig.TickRate));
                t.Range = o.Range;
                // Degrees theo chiều kim đồng hồ như Rot của object; _rot đếm ngược chiều kim đồng hồ. Area Rotate: rad/s.
                t.Amount = area ? (float)(-o.Speed * Math.PI / 180.0)
                    : o.Type == ObjectType.TriggerRotate ? (float)(-o.Degrees * Math.PI / 180.0) : (float)Math.Log(o.Factor);
                var centers = Level.GroupMembers(t.Ref);
                if (t.Ref != 0 && centers.Length > 0)
                {
                    float sx = 0f, sy = 0f;
                    for (int k = 0; k < centers.Length; k++)
                    {
                        sx += Level.Objects[centers[k]].X + _offX[centers[k]];
                        sy += Level.Objects[centers[k]].Y + _offY[centers[k]];
                    }
                    t.HasPivot = true;
                    t.PivotX = sx / centers.Length;
                    t.PivotY = sy / centers.Length;
                }
            }
            _motions[_motionCount++] = t;
        }

        /// <summary>Loại tác vụ đuổi theo: chạy ở lượt sau để thấy độ dời mới nhất của group được theo.</summary>
        static bool IsFollowType(ObjectType type) =>
            type == ObjectType.TriggerFollow || type == ObjectType.TriggerFollowPlayerY || type == ObjectType.TriggerAdvancedFollow;

        /// <summary>
        /// Chạy Rotate/Scale/Keyframe/Area Move/Area Rotate rồi các loại Follow (để Follow thấy độ dời mới nhất của group được theo).
        /// Như Move, áp phần chênh mỗi tick nên nhiều tác vụ cộng dồn được.
        /// </summary>
        void UpdateMotions()
        {
            if (_motionCount == 0) return;
            int w = 0;
            for (int i = 0; i < _motionCount; i++)
            {
                var t = _motions[i];
                if (IsFollowType(t.Type) || t.Paused)
                {
                    _motions[w++] = t;
                    continue;
                }
                if (t.Type == ObjectType.TriggerAreaMove || t.Type == ObjectType.TriggerAreaRotate)
                {
                    if (t.Type == ObjectType.TriggerAreaMove) ApplyAreaMove(in t);
                    else ApplyAreaRotate(in t);
                    if (t.Ticks != 0 && Tick - t.StartTick >= t.Ticks) continue;
                }
                else if (t.Type == ObjectType.TriggerKeyframe)
                {
                    if (!ApplyKeyframe(ref t)) continue;
                }
                else
                {
                    float k = Math.Min(1f, (Tick - t.StartTick) / (float)t.Ticks);
                    float target = t.Amount * Ease.Apply(t.Easing, k, t.Rate);
                    float d = target - t.Done;
                    t.Done = target;
                    if (t.Type == ObjectType.TriggerRotate) ApplyRotate(in t, d);
                    else ApplyScale(in t, d);
                    if (k >= 1f) continue;
                }
                _motions[w++] = t;
            }
            _motionCount = w;

            w = 0;
            for (int i = 0; i < _motionCount; i++)
            {
                var t = _motions[i];
                if (IsFollowType(t.Type) && !t.Paused)
                {
                    if (t.Type == ObjectType.TriggerFollow) ApplyFollow(ref t);
                    else if (t.Type == ObjectType.TriggerAdvancedFollow) ApplyAdvancedFollow(ref t);
                    else ApplyFollowPlayerY(ref t);
                    if (t.Ticks != 0 && Tick - t.StartTick >= t.Ticks) continue;
                }
                _motions[w++] = t;
            }
            _motionCount = w;
        }

        /// <summary>
        /// Hệ số ảnh hưởng của Area * lên object <paramref name="m"/>: 1 khi sát icon chính, giảm tuyến tính về 0 ở mép tầm
        /// <see cref="MotionTask.Range"/>; Range = 0 nghĩa là mọi nơi (luôn 1).
        /// </summary>
        float AreaWeight(in MotionTask t, int m)
        {
            if (t.Range <= 0f) return 1f;
            float dx = Level.Objects[m].X + _offX[m] - Players[0].X;
            float dy = Level.Objects[m].Y + _offY[m] - Players[0].Y;
            float w = 1f - (float)Math.Sqrt(dx * dx + dy * dy) / t.Range;
            return w > 0f ? w : 0f;
        }

        /// <summary>Area Move: mỗi object trong tầm trôi (Dx, Dy) block/s nhân hệ số theo khoảng cách tới icon.</summary>
        void ApplyAreaMove(in MotionTask t)
        {
            foreach (int m in Level.GroupMembers(t.Group))
            {
                float w = AreaWeight(in t, m) * PhysicsConfig.TickDt;
                if (w <= 0f) continue;
                _offX[m] += t.Dx * w;
                _offY[m] += t.Dy * w;
            }
        }

        /// <summary>Area Rotate: mỗi object trong tầm quay Amount rad/s nhân hệ số; có tâm thì còn quay vị trí quanh tâm đó.</summary>
        void ApplyAreaRotate(in MotionTask t)
        {
            foreach (int m in Level.GroupMembers(t.Group))
            {
                float da = t.Amount * AreaWeight(in t, m) * PhysicsConfig.TickDt;
                if (da == 0f) continue;
                if (!t.LockRot && Level.Objects[m].Category != ObjectCategory.Slope)
                    _rot[m] += da;
                if (!t.HasPivot) continue;
                float c = (float)Math.Cos(da), s = (float)Math.Sin(da);
                float px = Level.Objects[m].X + _offX[m] - t.PivotX;
                float py = Level.Objects[m].Y + _offY[m] - t.PivotY;
                _offX[m] += px * (c - 1f) - py * s;
                _offY[m] += px * s + py * (c - 1f);
            }
        }

        /// <summary>
        /// Keyframe: group đi qua dãy điểm (độ dời so với lúc kích hoạt) theo easing của cả hành trình. Loop khép kín đường đi
        /// (điểm cuối nối về gốc) và lặp mỗi <see cref="MotionTask.Ticks"/>. Trả false khi đã đi hết (không loop).
        /// </summary>
        bool ApplyKeyframe(ref MotionTask t)
        {
            var path = t.Path;
            int n = path == null ? 0 : path.Length / 2;
            int elapsed = Tick - t.StartTick;
            bool done = !t.Loop && elapsed >= t.Ticks;
            if (n == 0) return !done;
            float k = t.Loop ? (elapsed % t.Ticks) / (float)t.Ticks : Math.Min(1f, elapsed / (float)t.Ticks);
            int segs = t.Loop ? n + 1 : n;
            float s = Ease.Apply(t.Easing, k, t.Rate) * segs;
            int seg = Math.Min((int)s, segs - 1);
            if (seg < 0) seg = 0;
            float f = s - seg;
            float ax = seg == 0 ? 0f : path[2 * (seg - 1)], ay = seg == 0 ? 0f : path[2 * (seg - 1) + 1];
            float bx = seg + 1 > n ? 0f : path[2 * seg], by = seg + 1 > n ? 0f : path[2 * seg + 1];
            float px = ax + (bx - ax) * f, py = ay + (by - ay) * f;
            float dx = px - t.DoneX, dy = py - t.DoneY;
            t.DoneX = px;
            t.DoneY = py;
            if (dx != 0f || dy != 0f)
            {
                foreach (int m in Level.GroupMembers(t.Group))
                {
                    _offX[m] += dx;
                    _offY[m] += dy;
                }
            }
            return !done;
        }

        /// <summary>
        /// Advanced Follow: cả group đích tịnh tiến về object đầu của group được theo với tốc độ tăng dần theo gia tốc tới tối
        /// đa <see cref="MotionTask.Speed"/>, dừng khi object đầu của group đích còn cách đúng <see cref="MotionTask.Range"/>.
        /// </summary>
        void ApplyAdvancedFollow(ref MotionTask t)
        {
            var refs = Level.GroupMembers(t.Ref);
            var members = Level.GroupMembers(t.Group);
            if (refs.Length == 0 || members.Length == 0) return;
            int f = members[0];
            float dx = Level.Objects[refs[0]].X + _offX[refs[0]] - (Level.Objects[f].X + _offX[f]);
            float dy = Level.Objects[refs[0]].Y + _offY[refs[0]] - (Level.Objects[f].Y + _offY[f]);
            float dist = (float)Math.Sqrt(dx * dx + dy * dy);
            if (dist <= t.Range)
            {
                if (t.Accel > 0f) t.Vel = 0f;
                return;
            }
            if (t.Accel > 0f) t.Vel = Math.Min(t.Speed, t.Vel + t.Accel * PhysicsConfig.TickDt);
            float step = Math.Min(t.Vel * PhysicsConfig.TickDt, dist - t.Range);
            if (step <= 0f) return;
            float mx = dx / dist * step, my = dy / dist * step;
            foreach (int m in members)
            {
                _offX[m] += mx;
                _offY[m] += my;
            }
        }

        void ApplyRotate(in MotionTask t, float da)
        {
            if (da == 0f) return;
            float c = (float)Math.Cos(da), s = (float)Math.Sin(da);
            foreach (int m in Level.GroupMembers(t.Group))
            {
                // Dốc không xoay được (chỉ quay quanh tâm group nếu có).
                if (!t.LockRot && Level.Objects[m].Category != ObjectCategory.Slope)
                    _rot[m] += da;
                if (!t.HasPivot) continue;
                float px = Level.Objects[m].X + _offX[m] - t.PivotX;
                float py = Level.Objects[m].Y + _offY[m] - t.PivotY;
                _offX[m] += px * (c - 1f) - py * s;
                _offY[m] += px * s + py * (c - 1f);
            }
        }

        void ApplyScale(in MotionTask t, float ds)
        {
            if (ds == 0f) return;
            float ratio = (float)Math.Exp(ds);
            const float max = LevelSerializer.MaxScale;
            foreach (int m in Level.GroupMembers(t.Group))
            {
                float before = _scale[m];
                float after = before * ratio;
                after = after < 1f / max ? 1f / max : (after > max ? max : after);
                _scale[m] = after;
                if (!t.HasPivot) continue;
                float eff = after / before - 1f;
                _offX[m] += (Level.Objects[m].X + _offX[m] - t.PivotX) * eff;
                _offY[m] += (Level.Objects[m].Y + _offY[m] - t.PivotY) * eff;
            }
        }

        /// <summary>Follow Player Y: group đích nhận độ dời dọc của icon chính kể từ tick trước, nhân yMod.</summary>
        void ApplyFollowPlayerY(ref MotionTask t)
        {
            float py = Players[0].Y;
            float dy = (py - t.LastRefY) * t.YMod;
            t.LastRefY = py;
            if (dy == 0f) return;
            foreach (int m in Level.GroupMembers(t.Group))
                _offY[m] += dy;
        }

        /// <summary>Follow: group đích nhận độ dời mới của object đầu tiên trong group được theo, nhân xMod, yMod.</summary>
        void ApplyFollow(ref MotionTask t)
        {
            var refs = Level.GroupMembers(t.Ref);
            if (refs.Length == 0) return;
            float rx = _offX[refs[0]], ry = _offY[refs[0]];
            float dx = (rx - t.LastRefX) * t.XMod, dy = (ry - t.LastRefY) * t.YMod;
            t.LastRefX = rx;
            t.LastRefY = ry;
            if (dx == 0f && dy == 0f) return;
            foreach (int m in Level.GroupMembers(t.Group))
            {
                _offX[m] += dx;
                _offY[m] += dy;
            }
        }

        /// <summary>
        /// Độ lệch camera do trigger Shake ở tick hiện tại (block); false khi không rung. Tất định theo tick: giá trị đổi mỗi
        /// chu kỳ lấy mẫu, biên độ giảm tuyến tính về 0 lúc hết thời lượng. Chỉ để vẽ, không ảnh hưởng vật lý.
        /// </summary>
        public bool ShakeOffset(out float dx, out float dy)
        {
            dx = 0f;
            dy = 0f;
            if (_shakeStrength <= 0f || Tick >= _shakeEnd || Tick < _shakeStart)
                return false;
            int slot = (Tick - _shakeStart) / _shakeStep;
            float amp = _shakeStrength * ShakeAmplitude * (1f - (Tick - _shakeStart) / (float)(_shakeEnd - _shakeStart));
            uint h = unchecked((uint)slot * 0x9E3779B1u ^ (uint)_shakeStart * 0x85EBCA6Bu);
            h = unchecked((h ^ (h >> 15)) * 0x2C1B3C6Du);
            h = unchecked((h ^ (h >> 12)) * 0x297A2D39u);
            h ^= h >> 15;
            dx = ((h & 0xFFFFu) / 32767.5f - 1f) * amp;
            dy = ((h >> 16) / 32767.5f - 1f) * amp;
            return true;
        }

        /// <summary>Áp hiệu ứng của Touch/Collision: Spawn gọi group đích, ngược lại hiện/ẩn group theo <paramref name="visible"/>.</summary>
        void ApplyGroupEffect(in BakedObject o, bool visible)
        {
            if (o.SpawnMode) QueueSpawn(o.TargetGroup, o.Delay);
            else SetGroupVisible(o.TargetGroup, visible);
        }

        /// <summary>
        /// Touch: bấm nút khi trigger nằm trong khoảng nhìn quanh icon chính thì áp hiệu ứng (On). Với holdMode
        /// (chế độ toggle) thả nút thì đặt ngược lại. dualMode: chỉ hoạt động khi đang dual.
        /// </summary>
        void ProcessTouch(in TickInput input)
        {
            bool released = _wasHeld && !input.Held;
            _wasHeld = input.Held;
            if (!input.Pressed && !released)
                return;
            var touch = Level.TouchTriggers;
            float px = Players[0].X;
            for (int k = 0; k < touch.Length; k++)
            {
                int idx = touch[k];
                ref readonly var o = ref Level.Objects[idx];
                if (_hidden[idx] || (o.DualOnly && !Dual))
                    continue;
                if (o.X < px - TouchViewBehind || o.X > px + TouchViewAhead)
                    continue;
                if (input.Pressed)
                    ApplyGroupEffect(in o, o.On);
                else if (o.Hold && !o.SpawnMode)
                    ApplyGroupEffect(in o, !o.On);
                else
                    continue;
                Events.Add(SimEventType.Script, 0, idx, Tick);
            }
        }

        /// <summary>
        /// Collision: theo dõi cặp (blockA, blockB). Kích hoạt lúc bắt đầu chạm, hoặc lúc thôi chạm nếu onExit.
        /// Mã 0 là người chơi (cả hai icon khi dual); mã khác là các Collision Block cùng blockId.
        /// </summary>
        void ProcessCollisions()
        {
            var col = Level.CollisionTriggers;
            for (int k = 0; k < col.Length; k++)
            {
                int idx = col[k];
                if (_hidden[idx]) continue;
                ref readonly var o = ref Level.Objects[idx];
                bool now = BlocksOverlap(o.BlockA, o.BlockB);
                if (now == _collInside[idx])
                    continue;
                _collInside[idx] = now;
                if (now == o.OnExit)
                    continue; // vào mà cần ra, hoặc ra mà cần vào
                ApplyGroupEffect(in o, o.On);
                Events.Add(SimEventType.Script, 0, idx, Tick);
            }
        }

        bool BlocksOverlap(int a, int b)
        {
            if (a == b)
                return false;
            var blocks = Level.CollisionBlocks;
            if (a == 0 || b == 0)
            {
                int id = a | b;
                for (int i = 0; i < PlayerCount; i++)
                {
                    float h = HalfSize(Players[i]);
                    var box = Aabb.FromCenter(Players[i].X, Players[i].Y, h, h);
                    for (int k = 0; k < blocks.Length; k++)
                        if (Level.Objects[blocks[k]].BlockId == id && !_hidden[blocks[k]] && BoundsOf(blocks[k]).Overlaps(box))
                            return true;
                }
                return false;
            }
            for (int i = 0; i < blocks.Length; i++)
            {
                if (Level.Objects[blocks[i]].BlockId != a || _hidden[blocks[i]]) continue;
                var ba = BoundsOf(blocks[i]);
                for (int k = 0; k < blocks.Length; k++)
                    if (Level.Objects[blocks[k]].BlockId == b && !_hidden[blocks[k]] && ba.Overlaps(BoundsOf(blocks[k])))
                        return true;
            }
            return false;
        }

        /// <summary>Hiện (true) hoặc ẩn (false) mọi object trong group. Dùng chung cho trigger Toggle và orb Toggle.</summary>
        internal void SetGroupVisible(int group, bool visible)
        {
            foreach (int m in Level.GroupMembers(group))
                _hidden[m] = !visible;
        }

        /// <summary>Hẹn gọi mọi trigger trong group sau <paramref name="delay"/> giây. Dùng chung cho trigger Spawn và orb Toggle.</summary>
        internal void QueueSpawn(int group, float delay)
        {
            if (_spawnCount == _spawns.Length) Array.Resize(ref _spawns, _spawns.Length * 2);
            _spawns[_spawnCount++] = new SpawnTask
                {
                    Group = group,
                    FireTick = Tick + (int)Math.Round(delay * PhysicsConfig.TickRate),
                };
        }

        /// <summary>Dời object theo các Move đang chạy. Áp phần chênh mỗi tick để nhiều Move cộng dồn được.</summary>
        void UpdateMoves()
        {
            int w = 0;
            for (int i = 0; i < _moveCount; i++)
            {
                var t = _moves[i];
                if (t.Paused)
                {
                    _moves[w++] = t;
                    continue;
                }
                float k = Math.Min(1f, (Tick - t.StartTick) / (float)t.Ticks);
                float e = Ease.Apply(t.Easing, k, t.Rate);
                float tx = t.Dx * e, ty = t.Dy * e;
                float ddx = tx - t.DoneX, ddy = ty - t.DoneY;
                // Khóa theo người chơi: cộng thêm độ dời của icon chính từ tick trước.
                if (t.LockX) { ddx += Players[0].X - t.LastRefX; t.LastRefX = Players[0].X; }
                if (t.LockY) { ddy += Players[0].Y - t.LastRefY; t.LastRefY = Players[0].Y; }
                foreach (int m in Level.GroupMembers(t.Group))
                {
                    _offX[m] += ddx;
                    _offY[m] += ddy;
                }
                t.DoneX = tx;
                t.DoneY = ty;
                if (k < 1f) _moves[w++] = t; // giữ thứ tự để tất định
            }
            _moveCount = w;
        }

        /// <summary>Spawn tới hạn gọi mọi trigger trong group đích. Spawn mới sinh ra được xử lý ở lượt sau.</summary>
        void ProcessSpawns()
        {
            int count = _spawnCount;
            int w = 0;
            for (int i = 0; i < count; i++)
            {
                var s = _spawns[i];
                if (s.FireTick > Tick)
                {
                    _spawns[w++] = s;
                    continue;
                }
                foreach (int m in Level.GroupMembers(s.Group))
                    if (Level.Objects[m].Category == ObjectCategory.Script)
                        Fire(m);
            }
            // Spawn được thêm trong lúc gọi Fire nằm sau vị trí count: dồn lên giữ thứ tự.
            for (int i = count; i < _spawnCount; i++)
                _spawns[w++] = _spawns[i];
            _spawnCount = w;
        }

        void ResetTriggers(float startX)
        {
            Array.Clear(_offX, 0, _offX.Length);
            Array.Clear(_offY, 0, _offY.Length);
            for (int i = 0; i < _hidden.Length; i++)
                _hidden[i] = Level.Objects[i].StartHidden;
            _moveCount = 0;
            _motionCount = 0;
            Array.Clear(_rot, 0, _rot.Length);
            for (int i = 0; i < _scale.Length; i++) _scale[i] = 1f;
            _shakeStrength = 0f;
            _shakeStart = 0;
            _shakeEnd = 0;
            _shakeStep = DefaultShakeStep;
            _spawnCount = 0;
            _nextXTrigger = 0;
            _endTick = -1;
            IconHidden = false;
            TrailMode = 0;
            _wasHeld = false;
            Array.Clear(_collInside, 0, _collInside.Length);
            Array.Clear(_timers, 0, _timers.Length);
            Array.Clear(_seq, 0, _seq.Length);
            var xt = Level.XTriggers;
            while (_nextXTrigger < xt.Length && Level.Objects[xt[_nextXTrigger]].X < startX)
                _nextXTrigger++;
        }

        void StepPlayer(int index, in TickInput input)
        {
            ref var p = ref Players[index];
            if (input.Pressed) p.PressBuffered = true;
            if (!input.Held) p.PressBuffered = false;

            float dt = PhysicsConfig.TickDt;
            var form = FormRegistry.Get(p.Form);

            if (p.Dashing && !input.Held)
                p.Dashing = false;
            if (p.Dashing)
            {
                p.VelY = p.DashVelY;
            }
            else if (p.PressBuffered && TouchingUsableOrb(index, in p))
            {
                // Orb được ưu tiên hơn nhảy/đảo của form: tick này form không nhận nút,
                // lần bấm để dành cho orb ở bước xử lý trigger. Ẩn cả cờ bấm chờ: UFO, ball, spider, swing
                // đọc thẳng cờ này nên trước đây vẫn tự hop/đảo và nuốt mất lần bấm của orb.
                bool buffered = p.PressBuffered;
                p.PressBuffered = false;
                form.UpdateVelocity(this, ref p, TickInput.None);
                p.PressBuffered = buffered;
            }
            else
            {
                form.UpdateVelocity(this, ref p, input);
            }

            // 3. Trục x: tốc độ ngang không đổi.
            p.X += Direction * HorizontalSpeed * dt;
            // 4. Trục y: như game gốc (PlayerObject::updateJump chạy trước, rồi mới cộng vị trí) —
            //    vận tốc đã cập nhật ở bước 2 nhân dt (Euler bán ẩn). Nhờ vậy apex cube = 2.128 ≈ 2.1333 đo được.
            p.Y += p.VelY * DtY;

            bool wasGround = p.OnGround;
            ResolveSolids(ref p, form);
            if (p.OnGround && !wasGround)
                Emit(SimEventType.Land, ref p);
            if (!p.Alive)
            {
                if (!IgnoreDamage) { Die(index); return; }
                p.Alive = true;
            }

            // Chết khi chồng hitbox solid (cạnh bên, mặt dưới) và khi chạm hazard.
            if (!IgnoreDamage && (CheckSolidDeath(in p) || CheckHazards(in p) || Math.Abs(p.Y) > Config.worldKillY))
            {
                p.Alive = false;
                Die(index);
                return;
            }
            if (IgnoreDamage && Math.Abs(p.Y) > Config.worldKillY)
            {
                p.Y = Math.Sign(p.Y) * Config.worldKillY;
                p.VelY = 0f;
            }

            UpdateZones(ref p);
            ProcessTriggers(index, ref p, input);

            if (p.X >= Level.FinishX)
            {
                Status = SimStatus.Completed;
                Emit(SimEventType.Completed, ref p);
            }
        }

        void Die(int index)
        {
            bool first = Status != SimStatus.Dead;
            Status = SimStatus.Dead;
            DeadPlayer = index;
            Players[index].Alive = false;
            Events.Add(SimEventType.Died, index, -1, Tick);
            if (first) FireDeathTriggers();
        }

        // ------------------------------------------------------------------ Va chạm solid

        void ResolveSolids(ref PlayerState p, IFormBehaviour form)
        {
            float h = HalfSize(p);
            int s = p.Gravity;
            float ly = p.Y * s;
            // Vận tốc dọc thật (block/s) để so với mặt dốc; ghi lại theo đơn vị thời gian game gốc ở cuối.
            float ky = Config.verticalTimeScale;
            float lv = p.VelY * s * ky;
            bool wasGround = p.OnGround;
            p.OnGround = false;
            p.OnCeiling = false;

            // Mặt phẳng biên trong hệ trọng lực (sàn y = 0 luôn tồn tại).
            float floorWorld = p.HasCorridor ? p.CorridorBottom : 0f;
            float ceilWorld = p.HasCorridor ? p.CorridorTop : float.PositiveInfinity;
            float localFloor = s > 0 ? floorWorld : -ceilWorld;
            float localCeil = s > 0 ? ceilWorld : -floorWorld;

            float groundSurface = float.NegativeInfinity;
            // Mặt block cao nhất ngay dưới tâm người chơi (dùng để quyết định ưu tiên dốc).
            float centeredGround = float.NegativeInfinity;
            float ceilSurface = float.PositiveInfinity;
            bool flipFromF = false;

            if (p.Form != FormKind.Wave)
            {
                var box = Aabb.FromCenter(p.X, p.Y, h, h);
                int n = Query(Level.Solids, ObjectCategory.Solid, box.Expanded(0.05f), _query);
                float bottomL = ly - h;
                float topL = ly + h;
                for (int k = 0; k < n; k++)
                {
                    var b = BoundsOf(_query[k]);
                    if (box.OverlapX(b) <= Eps)
                        continue;
                    float blockTopL = s > 0 ? b.MaxY : -b.MinY;
                    float blockBotL = s > 0 ? b.MinY : -b.MaxY;

                    // Y-snap: vận tốc bằng 0 hoặc hướng về block và cách mặt block trong ySnap (GDD 3.1).
                    float pen = blockTopL - bottomL;
                    if (lv <= 0f && pen >= -Eps && pen <= Config.ySnap)
                    {
                        // Mặt trên bị block khác đè kín (khe giữa hai block chồng nhau) thì không phải sàn.
                        if (!FaceExposed(k, n, box, b, blockTopL, s, true))
                            continue;
                        if (blockTopL > groundSurface) groundSurface = blockTopL;
                        if (b.MinX <= p.X && p.X <= b.MaxX && blockTopL > centeredGround) centeredGround = blockTopL;
                        continue;
                    }

                    // Chạm mặt dưới block.
                    float penC = topL - blockBotL;
                    if (lv >= 0f && penC >= -Eps && penC <= Config.ySnap
                        && FaceExposed(k, n, box, b, blockBotL, s, false))
                    {
                        ZoneFlags z = ZonesAt(b);
                        if ((z & ZoneFlags.F) != 0)
                            flipFromF = true;
                        if (form.CanTouchCeiling || (z & (ZoneFlags.H | ZoneFlags.F)) != 0)
                        {
                            if (blockBotL < ceilSurface) ceilSurface = blockBotL;
                        }
                    }
                }
            }

            // Dốc (GDD 5.1): mặt dốc là sàn/trần thay đổi theo x, xét tại tâm người chơi (hitbox dốc nhỏ).
            // Khi bám dốc, vận tốc dọc = độ dốc × tốc độ ngang, nên rời đỉnh dốc đi lên là bị bắn lên.
            bool slopeGround = false, slopeCeil = false;
            float groundVel = 0f, ceilVel = 0f;
            {
                var box = Aabb.FromCenter(p.X, p.Y, h, h);
                int n = Query(Level.Slopes, ObjectCategory.Slope, box.Expanded(0.05f), _query);
                float vx = Direction * HorizontalSpeed;
                for (int k = 0; k < n; k++)
                {
                    var sl = SlopeOf(_query[k]);
                    if (!sl.ContainsX(p.X))
                        continue;
                    float surfL = s * sl.SurfaceY(p.X);
                    float velL = s * sl.Gradient * vx;
                    if (sl.SolidBelow == (s > 0))
                    {
                        float pen = surfL - (ly - h);
                        float step = Math.Abs(velL) * PhysicsConfig.TickDt;
                        // Bám dốc đi xuống: đang đứng đất từ tick trước và không nhảy thì hạ theo mặt dốc.
                        bool stick = wasGround && lv <= 0.5f && pen >= -(step + Eps);
                        bool land = lv <= velL + 0.5f && pen >= -Eps;
                        if ((stick || land) && pen <= Config.ySnap + step
                            && (surfL > groundSurface || (stick && surfL >= centeredGround)))
                        {
                            groundSurface = surfL;
                            groundVel = velL;
                            slopeGround = true;
                        }
                    }
                    else if (form.CanTouchCeiling)
                    {
                        float penC = (ly + h) - surfL;
                        if (penC >= -Eps && penC <= Config.ySnap && lv >= velL - 0.5f && surfL < ceilSurface)
                        {
                            ceilSurface = surfL;
                            ceilVel = velL;
                            slopeCeil = true;
                        }
                    }
                }
            }

            if (localFloor > groundSurface && ly - h <= localFloor + Eps)
            {
                groundSurface = localFloor;
                slopeGround = false;
            }
            if (localCeil < ceilSurface && ly + h >= localCeil - Eps)
            {
                ceilSurface = localCeil;
                slopeCeil = false;
            }

            bool grounded = !float.IsNegativeInfinity(groundSurface);
            bool ceiled = !float.IsPositiveInfinity(ceilSurface);
            if (grounded)
            {
                ly = groundSurface + h;
                if (slopeGround) lv = groundVel;
                else if (lv < 0f) lv = 0f;
                p.OnGround = true;
            }
            if (ceiled)
            {
                if (grounded && ceilSurface - groundSurface < 2f * h - 0.01f)
                {
                    p.Alive = false; // kẹt giữa sàn và trần
                    return;
                }
                if (ly + h > ceilSurface)
                    ly = ceilSurface - h;
                if (slopeCeil) lv = ceilVel;
                else if (lv > 0f) lv = 0f;
                p.OnCeiling = true;
                p.RobotBoosting = false;
            }

            p.Y = ly * s;
            p.VelY = lv * s / ky;
            if (grounded || ceiled)
                p.Dashing = false;

            if (flipFromF && p.OnCeiling)
                FlipGravity(ref p);
        }

        /// <summary>
        /// Mặt trên (<paramref name="top"/> = true) hoặc mặt dưới của block _query[self] có lộ ra trong
        /// khoảng x người chơi chồng lên nó không. Mặt bị các solid khác áp sát che kín (block chồng nhau)
        /// thì không được tính là sàn/trần, nếu không người chơi đứng cạnh chồng block sẽ bị snap vào khe.
        /// </summary>
        bool FaceExposed(int self, int n, in Aabb box, in Aabb b, float faceL, int s, bool top)
        {
            float lo = Math.Max(box.MinX, b.MinX);
            float hi = Math.Min(box.MaxX, b.MaxX);
            // Điểm có thể lộ: đầu khoảng, và mép phải của từng block che.
            if (!FacePointCovered(lo, self, n, faceL, s, top))
                return true;
            for (int k = 0; k < n; k++)
            {
                if (k == self) continue;
                var c = BoundsOf(_query[k]);
                if (c.MaxX >= hi - Eps || c.MaxX < lo) continue;
                if (!FacePointCovered(c.MaxX, self, n, faceL, s, top))
                    return true;
            }
            return false;
        }

        bool FacePointCovered(float x, int self, int n, float faceL, int s, bool top)
        {
            for (int k = 0; k < n; k++)
            {
                if (k == self) continue;
                var c = BoundsOf(_query[k]);
                if (c.MinX > x + Eps || c.MaxX <= x + Eps) continue;
                float cTopL = s > 0 ? c.MaxY : -c.MinY;
                float cBotL = s > 0 ? c.MinY : -c.MaxY;
                // Block che phải chiếm ngay phần không gian phía ngoài mặt.
                bool covers = top
                    ? cBotL <= faceL + Eps && cTopL > faceL + Eps
                    : cTopL >= faceL - Eps && cBotL < faceL - Eps;
                if (covers) return true;
            }
            return false;
        }

        ZoneFlags ZonesAt(in Aabb area)
        {
            int n = Query(Level.Zones, ObjectCategory.Zone, area, _query2);
            ZoneFlags z = ZoneFlags.None;
            for (int k = 0; k < n; k++)
            {
                if (BoundsOf(_query2[k]).Overlaps(area, Eps))
                    z |= Level.Objects[_query2[k]].Zone;
            }
            return z;
        }

        Aabb DeathBox(in PlayerState p, out bool isWave)
        {
            float h = HalfSize(p);
            isWave = p.Form == FormKind.Wave;
            float half = isWave ? h * Config.wave.hitboxScale : h * Config.innerHitboxSize / Config.playerSize;
            return Aabb.FromCenter(p.X, p.Y, half, half);
        }

        bool CheckSolidDeath(in PlayerState p)
        {
            var inner = DeathBox(p, out bool isWave);
            int n = Query(Level.Solids, ObjectCategory.Solid, inner, _query);
            for (int k = 0; k < n; k++)
            {
                if (!BoundsOf(_query[k]).Overlaps(inner, Eps))
                    continue;
                if (Level.Objects[_query[k]].Type == ObjectType.BreakableBlock)
                {
                    _hidden[_query[k]] = true; // khối vỡ: va ngang thì vỡ, không chết
                    continue;
                }
                if (isWave && (ZonesAt(inner) & ZoneFlags.D) != 0)
                    return false; // khối D: wave chạm an toàn (GDD 5.4)
                return true;
            }
            n = Query(Level.Slopes, ObjectCategory.Slope, inner, _query);
            for (int k = 0; k < n; k++)
            {
                if (!SlopeOf(_query[k]).Overlaps(inner, Eps))
                    continue;
                if (isWave && (ZonesAt(inner) & ZoneFlags.D) != 0)
                    return false;
                return true; // đâm vào cạnh đứng của dốc, hoặc chui vào trong dốc
            }
            return false;
        }

        bool CheckHazards(in PlayerState p)
        {
            float h = HalfSize(p);
            var box = p.Form == FormKind.Wave ? DeathBox(p, out _) : Aabb.FromCenter(p.X, p.Y, h, h);
            int n = Query(Level.Hazards, ObjectCategory.Hazard, box, _query);
            for (int k = 0; k < n; k++)
                if (ShapeOf(_query[k]).Intersects(box))
                    return true;
            return false;
        }

        void UpdateZones(ref PlayerState p)
        {
            float h = HalfSize(p);
            // Kéo dài hộp một chút về phía sàn để bắt khối J đặt trên block đang đứng.
            float probe = 0.1f;
            var box = p.Gravity > 0
                ? new Aabb(p.X - h, p.Y - h - probe, p.X + h, p.Y + h)
                : new Aabb(p.X - h, p.Y - h, p.X + h, p.Y + h + probe);
            ZoneFlags z = ZonesAt(box);
            p.OnJZone = p.OnGround && (z & ZoneFlags.J) != 0;
            if (p.Dashing && (z & ZoneFlags.S) != 0)
                p.Dashing = false; // khối S dừng dash
        }

        // ------------------------------------------------------------------ Portal, pad, orb

        void ProcessTriggers(int index, ref PlayerState p, in TickInput input)
        {
            float h = TriggerHalfSize(p);
            var box = Aabb.FromCenter(p.X, p.Y, h, h);
            int n = Query(Level.Triggers, ObjectCategory.Trigger, box, _query);
            var activated = _activated[index];
            bool touchingFlipper = false;
            for (int k = 0; k < n; k++)
            {
                int idx = _query[k];
                ref readonly var obj = ref Level.Objects[idx];
                bool flipper = ObjectRegistry.FlipsGravity(obj.Type);
                // Object đã dùng vẫn phải được tính là đang chạm để giữ GravityLock.
                if (activated[idx] && !obj.Multi && !flipper)
                    continue;
                var handler = ObjectRegistry.HandlerOf(obj.Type);
                if (handler == null || !ShapeOf(idx).Intersects(box))
                    continue;
                if (flipper)
                    touchingFlipper = true;
                if (activated[idx] && !obj.Multi)
                    continue;
                if (flipper && p.GravityLock)
                    continue;
                if (handler.RequiresPress && !(p.PressBuffered && input.Held))
                    continue;
                if (handler is IConditionalInteractable cond && !cond.CanActivate(this, in p, in obj))
                    continue;
                activated[idx] = true;
                if (handler.RequiresPress)
                    p.PressBuffered = false;
                int gravityBefore = p.Gravity;
                handler.Activate(this, index, ref p, in obj);
                if (flipper && p.Gravity != gravityBefore)
                    p.GravityLock = true;
                Events.Add(handler.EventType, index, idx, Tick);
                // Sau khi teleport/đổi kích thước/đổi form, cập nhật hộp cho các trigger kế tiếp.
                h = TriggerHalfSize(p);
                box = Aabb.FromCenter(p.X, p.Y, h, h);
            }
            if (!touchingFlipper)
                p.GravityLock = false;
        }

        bool TouchingUsableOrb(int index, in PlayerState p)
        {
            float h = TriggerHalfSize(p);
            var box = Aabb.FromCenter(p.X, p.Y, h, h);
            int n = Query(Level.Triggers, ObjectCategory.Trigger, box, _query2);
            var activated = _activated[index];
            for (int k = 0; k < n; k++)
            {
                ref readonly var obj = ref Level.Objects[_query2[k]];
                if (!ObjectRegistry.IsOrb(obj.Type) || (activated[_query2[k]] && !obj.Multi))
                    continue;
                if (!ShapeOf(_query2[k]).Intersects(box))
                    continue;
                if (p.GravityLock && ObjectRegistry.FlipsGravity(obj.Type))
                    continue;
                if (ObjectRegistry.HandlerOf(obj.Type) is IConditionalInteractable cond && !cond.CanActivate(this, in p, in obj))
                    continue;
                return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ API cho form và object

        public void Emit(SimEventType type, ref PlayerState p, int obj = -1)
            => Events.Add(type, _currentPlayer, obj, Tick);

        public void FlipGravity(ref PlayerState p)
        {
            p.Gravity = -p.Gravity;
            p.OnGround = false;
            p.OnCeiling = false;
            p.RobotBoosting = false;
            Events.Add(SimEventType.GravityFlip, _currentPlayer, -1, Tick);
        }

        /// <summary>Đặt vùng chơi theo form hiện tại (hoặc dual). Đáy làm tròn theo lưới, không thấp hơn sàn.</summary>
        public void ApplyCorridor(ref PlayerState p, float anchorY, float overrideBottom)
        {
            float height = Dual ? DualHeight(p.Form) : Config.CeilingFor(p.Form);
            if (height <= 0f)
            {
                p.HasCorridor = false;
                return;
            }
            float bottom = !float.IsNaN(overrideBottom)
                ? overrideBottom
                : (float)Math.Floor(anchorY - height * 0.5f + 0.5f);
            if (Dual && p.HasCorridor)
                bottom = p.CorridorBottom; // dual giữ nguyên lưới đã khóa
            if (bottom < 0f) bottom = 0f;
            p.HasCorridor = true;
            p.CorridorBottom = bottom;
            p.CorridorTop = bottom + height;
        }

        float DualHeight(FormKind f)
            => f == FormKind.Ship || f == FormKind.Ufo || f == FormKind.Swing || f == FormKind.Wave
                ? Config.dualCorridorHeightFlying
                : Config.dualCorridorHeight;

        /// <summary>Bật/tắt dual (GDD 5.2): icon thứ hai đối xứng qua tâm vùng chơi, trọng lực ngược.</summary>
        public void SetDual(bool on, ref PlayerState p, in BakedObject portal)
        {
            if (on == Dual)
                return;
            if (on)
            {
                Dual = true;
                p.HasCorridor = false;
                ApplyCorridor(ref p, portal.Y, portal.CorridorBottom);
                var q = p;
                q.Gravity = -p.Gravity;
                q.Y = p.CorridorBottom + p.CorridorTop - p.Y;
                q.VelY = -p.VelY;
                q.OnGround = false;
                q.OnCeiling = false;
                q.PressBuffered = false;
                if (portal.FreeMode)
                {
                    // GD Free Fly Mode: hai icon vẫn đối xứng qua lưới vừa tính, nhưng không có đáy/trần.
                    p.HasCorridor = false;
                    q.HasCorridor = false;
                }
                Players[1] = q;
                PlayerCount = 2;
                Array.Copy(_activated[0], _activated[1], _activated[0].Length);
            }
            else
            {
                Dual = false;
                PlayerCount = 1;
                float anchor = p.HasCorridor ? (p.CorridorBottom + p.CorridorTop) * 0.5f : p.Y;
                p.HasCorridor = false;
                ApplyCorridor(ref p, anchor, float.NaN);
                if (_currentPlayer == 1)
                    Players[0] = p; // icon thứ hai chạm portal gộp: icon còn lại tiếp tục từ vị trí này
            }
        }

        /// <summary>Spider: tìm bề mặt gần nhất phía "trên" (theo trọng lực), dịch tới đó và đảo trọng lực.</summary>
        public void SpiderTeleport(ref PlayerState p)
        {
            if (TrySpiderTeleport(ref p, Config.spider.ceiling + 1f))
                return;
            // Không có bề mặt trong tầm: form Spider vẫn đảo trọng lực tại chỗ.
            FlipGravity(ref p);
            p.VelY = 0f;
            Events.Add(SimEventType.Teleport, _currentPlayer, -1, Tick);
        }

        /// <summary>Dịch tới bề mặt gần nhất trong tầm <paramref name="range"/> rồi đảo trọng lực. Không có bề mặt thì không đổi gì và trả về false.</summary>
        public bool TrySpiderTeleport(ref PlayerState p, float range)
        {
            if (!FindSpiderSurface(in p, range, out float newLy))
                return false;
            p.Y = newLy * p.Gravity;
            FlipGravity(ref p);
            p.OnGround = true;
            p.VelY = 0f;
            Events.Add(SimEventType.Teleport, _currentPlayer, -1, Tick);
            return true;
        }

        /// <summary>
        /// Tìm bề mặt đặc (khối, trần/sàn vùng chơi, sàn y = 0 khi trọng lực ngược) gần nhất phía trên người chơi
        /// trong tầm <paramref name="range"/>; <paramref name="newLy"/> là y cục bộ (nhân trọng lực) của tâm sau khi dịch.
        /// Bỏ qua dốc. Dùng bộ đệm riêng nên gọi được từ trong vòng lặp ProcessTriggers.
        /// </summary>
        internal bool FindSpiderSurface(in PlayerState p, float range, out float newLy)
        {
            float h = HalfSize(p);
            int s = p.Gravity;
            float topL = p.Y * s + h;
            float best = float.PositiveInfinity;
            newLy = 0f;

            if (p.HasCorridor)
            {
                float ceilL = s > 0 ? p.CorridorTop : -p.CorridorBottom;
                if (ceilL >= topL - Eps) best = ceilL;
            }
            else if (s < 0)
            {
                best = 0f; // trọng lực ngược không có trần: "phía trên" là sàn y = 0
            }

            // Hộp quét theo hướng ngược trọng lực.
            var sweep = s > 0
                ? new Aabb(p.X - h, p.Y, p.X + h, p.Y + h + range)
                : new Aabb(p.X - h, p.Y - h - range, p.X + h, p.Y);
            int n = Query(Level.Solids, ObjectCategory.Solid, sweep, _query3);
            for (int k = 0; k < n; k++)
            {
                var b = BoundsOf(_query3[k]);
                if (sweep.OverlapX(b) <= Eps)
                    continue;
                float botL = s > 0 ? b.MinY : -b.MaxY;
                if (botL >= topL - Eps && botL < best)
                    best = botL;
            }

            if (float.IsPositiveInfinity(best) || best - topL > range)
                return false;
            newLy = best - h;
            return true;
        }

        // ------------------------------------------------------------------ Checkpoint

        public void CaptureInto(SimSnapshot snap)
        {
            snap.Ensure(Level.Count, _timers.Length);
            snap.Tick = Tick;
            snap.Status = Status;
            snap.SpeedIndex = SpeedIndex;
            snap.Direction = Direction;
            snap.Mirrored = Mirrored;
            snap.Dual = Dual;
            snap.PlayerCount = PlayerCount;
            snap.DeadPlayer = DeadPlayer;
            for (int i = 0; i < MaxPlayers; i++)
            {
                snap.Players[i] = Players[i];
                snap.PreviousPlayers[i] = PreviousPlayers[i];
                Array.Copy(_activated[i], snap.Activated[i], _activated[i].Length);
            }
            Array.Copy(_offX, snap.OffX, _offX.Length);
            Array.Copy(_offY, snap.OffY, _offY.Length);
            Array.Copy(_hidden, snap.Hidden, _hidden.Length);
            if (snap.Moves.Length < _moveCount) snap.Moves = new MoveTask[_moves.Length];
            if (snap.Spawns.Length < _spawnCount) snap.Spawns = new SpawnTask[_spawns.Length];
            Array.Copy(_moves, snap.Moves, _moveCount);
            Array.Copy(_spawns, snap.Spawns, _spawnCount);
            snap.MoveCount = _moveCount;
            snap.SpawnCount = _spawnCount;
            snap.NextXTrigger = _nextXTrigger;
            snap.WasHeld = _wasHeld;
            Array.Copy(_collInside, snap.CollInside, _collInside.Length);
            Array.Copy(_rot, snap.Rot, _rot.Length);
            Array.Copy(_scale, snap.Scale, _scale.Length);
            if (snap.Motions.Length < _motionCount) snap.Motions = new MotionTask[_motions.Length];
            Array.Copy(_motions, snap.Motions, _motionCount);
            snap.MotionCount = _motionCount;
            snap.ShakeStrength = _shakeStrength;
            snap.ShakeStart = _shakeStart;
            snap.ShakeEnd = _shakeEnd;
            snap.ShakeStep = _shakeStep;
            snap.EndTick = _endTick;
            snap.IconHidden = IconHidden;
            snap.TrailMode = TrailMode;
            snap.GravityScale = GravityScale;
            snap.TimeScale = TimeScale;
            snap.JumpDisabled = JumpDisabled;
            snap.MoveDisabled = MoveDisabled;
            Array.Copy(_itemBonus, snap.ItemBonus, _itemBonus.Length);
            Array.Copy(_timers, snap.Timers, _timers.Length);
            Array.Copy(_seq, snap.Seq, _seq.Length);
        }

        public SimSnapshot Capture()
        {
            var s = new SimSnapshot();
            CaptureInto(s);
            return s;
        }

        public void Restore(SimSnapshot snap)
        {
            Tick = snap.Tick;
            Status = snap.Status;
            SpeedIndex = snap.SpeedIndex;
            Direction = snap.Direction;
            Mirrored = snap.Mirrored;
            Dual = snap.Dual;
            PlayerCount = snap.PlayerCount;
            DeadPlayer = snap.DeadPlayer;
            for (int i = 0; i < MaxPlayers; i++)
            {
                Players[i] = snap.Players[i];
                PreviousPlayers[i] = snap.PreviousPlayers[i];
                Array.Copy(snap.Activated[i], _activated[i], _activated[i].Length);
            }
            Array.Copy(snap.OffX, _offX, _offX.Length);
            Array.Copy(snap.OffY, _offY, _offY.Length);
            Array.Copy(snap.Hidden, _hidden, _hidden.Length);
            if (_moves.Length < snap.MoveCount) _moves = new MoveTask[snap.Moves.Length];
            if (_spawns.Length < snap.SpawnCount) _spawns = new SpawnTask[snap.Spawns.Length];
            Array.Copy(snap.Moves, _moves, snap.MoveCount);
            Array.Copy(snap.Spawns, _spawns, snap.SpawnCount);
            _moveCount = snap.MoveCount;
            _spawnCount = snap.SpawnCount;
            _nextXTrigger = snap.NextXTrigger;
            _wasHeld = snap.WasHeld;
            Array.Copy(snap.CollInside, _collInside, _collInside.Length);
            Array.Copy(snap.Rot, _rot, _rot.Length);
            Array.Copy(snap.Scale, _scale, _scale.Length);
            if (_motions.Length < snap.MotionCount) _motions = new MotionTask[snap.Motions.Length];
            Array.Copy(snap.Motions, _motions, snap.MotionCount);
            _motionCount = snap.MotionCount;
            _shakeStrength = snap.ShakeStrength;
            _shakeStart = snap.ShakeStart;
            _shakeEnd = snap.ShakeEnd;
            _shakeStep = snap.ShakeStep;
            _endTick = snap.EndTick;
            IconHidden = snap.IconHidden;
            TrailMode = snap.TrailMode;
            GravityScale = snap.GravityScale;
            TimeScale = snap.TimeScale;
            JumpDisabled = snap.JumpDisabled;
            MoveDisabled = snap.MoveDisabled;
            Array.Copy(snap.ItemBonus, _itemBonus, _itemBonus.Length);
            Array.Copy(snap.Timers, _timers, _timers.Length);
            Array.Copy(snap.Seq, _seq, _seq.Length);
            Events.Clear();
        }

        /// <summary>Đã kích hoạt object này chưa (để view ẩn orb đã dùng...).</summary>
        public bool IsActivated(int player, int objectIndex) => _activated[player][objectIndex];

        /// <summary>Xu này đã được nhặt chưa (bởi icon nào cũng được). Trạng thái nằm trong snapshot nên checkpoint khôi phục xu.</summary>
        public bool IsCollected(int coinIndex)
        {
            for (int i = 0; i < MaxPlayers; i++)
                if (_activated[i][coinIndex]) return true;
            return false;
        }

        /// <summary>Số xu đã nhặt. Xu bí mật và xu người dùng tính chung; <see cref="ObjectType.Coin"/> riêng ở <see cref="SecretCoinsCollected"/>.</summary>
        public int CoinsCollected
        {
            get
            {
                int n = 0;
                var coins = Level.Coins;
                for (int k = 0; k < coins.Length; k++)
                    if (IsCollected(coins[k])) n++;
                return n;
            }
        }

        /// <summary>Số xu bí mật (<see cref="ObjectType.Coin"/>) đã nhặt.</summary>
        public int SecretCoinsCollected
        {
            get
            {
                int n = 0;
                var coins = Level.Coins;
                for (int k = 0; k < coins.Length; k++)
                    if (Level.Objects[coins[k]].Type == ObjectType.Coin && IsCollected(coins[k])) n++;
                return n;
            }
        }
    }

    /// <summary>Ảnh chụp trạng thái mô phỏng (checkpoint practice, bộ giải level).</summary>
    public sealed class SimSnapshot
    {
        public int Tick;
        public SimStatus Status;
        public int SpeedIndex;
        public int Direction;
        public bool Mirrored;
        public bool Dual;
        public int PlayerCount;
        public int DeadPlayer;
        public readonly PlayerState[] Players = new PlayerState[GameSimulation.MaxPlayers];
        public readonly PlayerState[] PreviousPlayers = new PlayerState[GameSimulation.MaxPlayers];
        public bool[][] Activated = new bool[GameSimulation.MaxPlayers][];
        internal float[] OffX = Array.Empty<float>();
        internal float[] OffY = Array.Empty<float>();
        internal bool[] Hidden = Array.Empty<bool>();
        internal MoveTask[] Moves = new MoveTask[GameSimulation.InitialTaskCapacity];
        internal SpawnTask[] Spawns = new SpawnTask[GameSimulation.InitialTaskCapacity];
        internal int MoveCount;
        internal int SpawnCount;
        internal int NextXTrigger;
        internal bool WasHeld;
        internal bool[] CollInside = Array.Empty<bool>();
        internal float[] Rot = Array.Empty<float>();
        internal float[] Scale = Array.Empty<float>();
        internal MotionTask[] Motions = new MotionTask[GameSimulation.InitialTaskCapacity];
        internal int MotionCount;
        internal float ShakeStrength;
        internal int ShakeStart;
        internal int ShakeEnd;
        internal int ShakeStep;
        internal int EndTick = -1;
        internal bool IconHidden;
        internal byte TrailMode;
        internal float GravityScale = 1f;
        internal float TimeScale = 1f;
        internal bool JumpDisabled;
        internal bool MoveDisabled;
        internal int[] ItemBonus = new int[10000];
        internal TimerState[] Timers = Array.Empty<TimerState>();
        internal int[] Seq = Array.Empty<int>();

        internal void Ensure(int count, int timers)
        {
            if (Timers.Length != timers) Timers = new TimerState[timers];
            if (Seq.Length != count) Seq = new int[count];
            if (CollInside.Length != count) CollInside = new bool[count];
            if (Rot.Length != count)
            {
                Rot = new float[count];
                Scale = new float[count];
            }
            for (int i = 0; i < GameSimulation.MaxPlayers; i++)
                if (Activated[i] == null || Activated[i].Length != count)
                    Activated[i] = new bool[count];
            if (OffX.Length != count)
            {
                OffX = new float[count];
                OffY = new float[count];
                Hidden = new bool[count];
            }
        }
    }

    /// <summary>Trạng thái một bộ đếm giờ (theo mã timer) của trigger Time.</summary>
    internal struct TimerState
    {
        public float Time;
        public float Mult;
        public float Stop;
        public bool Running;
        public bool Started;
    }

    /// <summary>Một trigger Move đang chạy.</summary>
    internal struct MoveTask
    {
        public int Group;
        public int StartTick;
        public int Ticks;
        public float Dx;
        public float Dy;
        public byte Easing;
        public float Rate;
        public float DoneX;
        public float DoneY;
        public bool LockX;
        public bool LockY;
        public float LastRefX;
        public float LastRefY;
        /// <summary>Stop mode pause: đang tạm dừng từ <see cref="PauseTick"/>.</summary>
        public bool Paused;
        public int PauseTick;
    }

    /// <summary>Một trigger Rotate, Scale hay Follow đang chạy.</summary>
    internal struct MotionTask
    {
        public ObjectType Type;
        public int Group;
        /// <summary>Group làm tâm (Rotate, Scale) hoặc group được theo (Follow).</summary>
        public int Ref;
        public int StartTick;
        /// <summary>Số tick chạy; Follow có 0 = chạy tới khi bị Stop.</summary>
        public int Ticks;
        public byte Easing;
        public float Rate;
        /// <summary>Rotate: radian (ngược chiều kim đồng hồ); Scale: ln(factor).</summary>
        public float Amount;
        public float Done;
        public bool HasPivot;
        public bool LockRot;
        public float PivotX;
        public float PivotY;
        public float XMod;
        public float YMod;
        public float LastRefX;
        public float LastRefY;
        /// <summary>Area Move: vận tốc (block/s).</summary>
        public float Dx;
        public float Dy;
        /// <summary>Area *: tầm ảnh hưởng quanh icon (block, 0 = mọi nơi); Advanced Follow: khoảng cách giữ lại.</summary>
        public float Range;
        /// <summary>Advanced Follow: tốc độ tối đa, gia tốc, tốc độ hiện tại.</summary>
        public float Speed;
        public float Accel;
        public float Vel;
        /// <summary>Keyframe: vị trí đã áp (độ dời so với lúc kích hoạt), đường đi phẳng x1,y1,x2,y2... (dùng chung, bất biến) và cờ lặp.</summary>
        public float DoneX;
        public float DoneY;
        public float[] Path;
        public bool Loop;
        public bool Paused;
        public int PauseTick;
    }

    /// <summary>Một trigger Spawn đang chờ tới hạn.</summary>
    internal struct SpawnTask
    {
        public int Group;
        public int FireTick;
    }
}
