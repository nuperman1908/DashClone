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
        public bool Dual { get; private set; }
        /// <summary>Icon gây ra cái chết, -1 nếu chưa chết.</summary>
        public int DeadPlayer { get; private set; } = -1;

        readonly bool[][] _activated;
        readonly int[] _query = new int[QueryCapacity];
        readonly int[] _query2 = new int[QueryCapacity];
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
            Reset();
        }

        // ------------------------------------------------------------------ Object động (trigger)

        /// <summary>Độ dời hiện tại của object do trigger Move (0 với object tĩnh).</summary>
        public float OffsetX(int i) => _offX[i];
        public float OffsetY(int i) => _offY[i];

        /// <summary>Object bị Toggle tắt: không va chạm, không vẽ.</summary>
        public bool IsHidden(int i) => _hidden[i];

        public Aabb BoundsOf(int i)
        {
            var b = Level.Objects[i].Shape.Bounds;
            if (!Level.IsDynamic[i]) return b;
            return new Aabb(b.MinX + _offX[i], b.MinY + _offY[i], b.MaxX + _offX[i], b.MaxY + _offY[i]);
        }

        public Shape ShapeOf(int i)
        {
            var s = Level.Objects[i].Shape;
            if (!Level.IsDynamic[i]) return s;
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

        public float HorizontalSpeed => Config.Speed(SpeedIndex);
        /// <summary>Bước thời gian của trục dọc (vận tốc dọc và trọng lực), = tick × <see cref="PhysicsConfig.verticalTimeScale"/>.</summary>
        public float DtY => PhysicsConfig.TickDt * Config.verticalTimeScale;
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
            Dual = false;
            PlayerCount = 1;
            for (int i = 0; i < MaxPlayers; i++)
                Array.Clear(_activated[i], 0, _activated[i].Length);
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
        public void ResetAt(float startX, in StartState start)
        {
            Reset(start);
            ResetTriggers(startX);
            Players[0].X = startX;
            PreviousPlayers[0] = Players[0];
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
            ProcessSpawns();

            // Dual có thể bật giữa tick: chỉ chạy những icon có từ đầu tick.
            int count = PlayerCount;
            for (int i = 0; i < count && Status == SimStatus.Running; i++)
            {
                _currentPlayer = i;
                StepPlayer(i, input);
            }
            // Icon thứ hai vừa sinh ra trong tick này: bắt đầu nội suy từ chính nó.
            if (PlayerCount > count)
                PreviousPlayers[1] = Players[1];

            if (Status != SimStatus.Dead)
            {
                FireXTriggers();
                ProcessSpawns();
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
                case ObjectType.TriggerMove:
                    if (_moveCount == _moves.Length) Array.Resize(ref _moves, _moves.Length * 2);
                    _moves[_moveCount++] = new MoveTask
                        {
                            Group = o.TargetGroup,
                            StartTick = Tick,
                            Ticks = Math.Max(1, (int)Math.Round(o.Duration * PhysicsConfig.TickRate)),
                            Dx = o.MoveX,
                            Dy = o.MoveY,
                            Easing = o.Easing,
                        };
                    break;
                case ObjectType.TriggerToggle:
                    foreach (int m in Level.GroupMembers(o.TargetGroup))
                        _hidden[m] = !o.On;
                    break;
                case ObjectType.TriggerSpawn:
                    if (_spawnCount == _spawns.Length) Array.Resize(ref _spawns, _spawns.Length * 2);
                    _spawns[_spawnCount++] = new SpawnTask
                        {
                            Group = o.TargetGroup,
                            FireTick = Tick + (int)Math.Round(o.Delay * PhysicsConfig.TickRate),
                        };
                    break;
            }
            // Color, Alpha, Pulse, Camera chỉ ảnh hưởng hình ảnh: Presentation đọc sự kiện này.
            Events.Add(SimEventType.Script, 0, idx, Tick);
        }

        /// <summary>Dời object theo các Move đang chạy. Áp phần chênh mỗi tick để nhiều Move cộng dồn được.</summary>
        void UpdateMoves()
        {
            int w = 0;
            for (int i = 0; i < _moveCount; i++)
            {
                var t = _moves[i];
                float k = Math.Min(1f, (Tick - t.StartTick) / (float)t.Ticks);
                float e = t.Easing == 1 ? k * k * (3f - 2f * k) : k;
                float tx = t.Dx * e, ty = t.Dy * e;
                float ddx = tx - t.DoneX, ddy = ty - t.DoneY;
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
            _spawnCount = 0;
            _nextXTrigger = 0;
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
            Status = SimStatus.Dead;
            DeadPlayer = index;
            Players[index].Alive = false;
            Events.Add(SimEventType.Died, index, -1, Tick);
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
            float h = HalfSize(p);
            var box = Aabb.FromCenter(p.X, p.Y, h, h);
            int n = Query(Level.Triggers, ObjectCategory.Trigger, box, _query);
            var activated = _activated[index];
            for (int k = 0; k < n; k++)
            {
                int idx = _query[k];
                ref readonly var obj = ref Level.Objects[idx];
                if (activated[idx] && !obj.Multi)
                    continue;
                var handler = ObjectRegistry.HandlerOf(obj.Type);
                if (handler == null || !ShapeOf(idx).Intersects(box))
                    continue;
                if (handler.RequiresPress && !(p.PressBuffered && input.Held))
                    continue;
                activated[idx] = true;
                if (handler.RequiresPress)
                    p.PressBuffered = false;
                handler.Activate(this, index, ref p, in obj);
                Events.Add(handler.EventType, index, idx, Tick);
                // Sau khi teleport/đổi kích thước, cập nhật hộp cho các trigger kế tiếp.
                h = HalfSize(p);
                box = Aabb.FromCenter(p.X, p.Y, h, h);
            }
        }

        bool TouchingUsableOrb(int index, in PlayerState p)
        {
            float h = HalfSize(p);
            var box = Aabb.FromCenter(p.X, p.Y, h, h);
            int n = Query(Level.Triggers, ObjectCategory.Trigger, box, _query2);
            var activated = _activated[index];
            for (int k = 0; k < n; k++)
            {
                ref readonly var obj = ref Level.Objects[_query2[k]];
                if (!ObjectRegistry.IsOrb(obj.Type) || (activated[_query2[k]] && !obj.Multi))
                    continue;
                if (ShapeOf(_query2[k]).Intersects(box))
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
            float h = HalfSize(p);
            int s = p.Gravity;
            float topL = p.Y * s + h;
            float range = Config.spider.ceiling + 1f;
            float best = float.PositiveInfinity;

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
            int n = Query(Level.Solids, ObjectCategory.Solid, sweep, _query);
            for (int k = 0; k < n; k++)
            {
                var b = BoundsOf(_query[k]);
                if (sweep.OverlapX(b) <= Eps)
                    continue;
                float botL = s > 0 ? b.MinY : -b.MaxY;
                if (botL >= topL - Eps && botL < best)
                    best = botL;
            }

            if (!float.IsPositiveInfinity(best) && best - topL <= range)
            {
                float newLy = best - h;
                p.Y = newLy * s;
                FlipGravity(ref p);
                p.OnGround = true;
            }
            else
            {
                FlipGravity(ref p);
            }
            p.VelY = 0f;
            Events.Add(SimEventType.Teleport, _currentPlayer, -1, Tick);
        }

        // ------------------------------------------------------------------ Checkpoint

        public void CaptureInto(SimSnapshot snap)
        {
            snap.Ensure(Level.Count);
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
            Events.Clear();
        }

        /// <summary>Đã kích hoạt object này chưa (để view ẩn orb đã dùng...).</summary>
        public bool IsActivated(int player, int objectIndex) => _activated[player][objectIndex];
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

        internal void Ensure(int count)
        {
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

    /// <summary>Một trigger Move đang chạy.</summary>
    internal struct MoveTask
    {
        public int Group;
        public int StartTick;
        public int Ticks;
        public float Dx;
        public float Dy;
        public byte Easing;
        public float DoneX;
        public float DoneY;
    }

    /// <summary>Một trigger Spawn đang chờ tới hạn.</summary>
    internal struct SpawnTask
    {
        public int Group;
        public int FireTick;
    }
}
