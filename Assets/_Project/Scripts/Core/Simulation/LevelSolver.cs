using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    public enum SolverState
    {
        Idle,
        Running,
        /// <summary>Có đường thắng (<see cref="LevelSolver.Result"/>).</summary>
        Solved,
        /// <summary>Không tìm thấy trong giới hạn nút (không có nghĩa là bất khả thi).</summary>
        NotFound,
        Cancelled,
    }

    /// <summary>
    /// Bộ giải level bằng tìm kiếm theo chiều sâu trên chính mô phỏng: mỗi <see cref="DecisionTicks"/> tick
    /// chọn giữ hoặc thả nút. Dùng để chứng minh level chơi được và sinh replay hồi quy.
    /// Kết quả luôn hợp lệ (được mô phỏng thật), nhưng có thể bỏ sót lời giải do gộp trạng thái gần nhau.
    /// Chạy được theo từng lát (<see cref="Begin"/>, <see cref="Step"/>, <see cref="Cancel"/>) để editor không treo (FDD 7.2).
    /// </summary>
    public sealed class LevelSolver
    {
        public int DecisionTicks = 6;
        public int MaxNodes = 3_000_000;

        public int NodesExplored { get; private set; }
        /// <summary>x xa nhất mà một nhánh còn sống đã tới (chẩn đoán khi không giải được).</summary>
        public float MaxX { get; private set; }
        public SolverState State { get; private set; }
        public Replay Result { get; private set; }

        /// <summary>Tiến độ 0..1 theo x xa nhất đã tới.</summary>
        public float Progress => _sim == null ? 0f : Math.Min(1f, MaxX / Math.Max(1f, _sim.FinishX));

        struct Frame
        {
            public bool PrevHeld;
            public int Tried; // 0, 1, 2 lựa chọn đã thử
        }

        GameSimulation _sim;
        HashSet<long> _visited;
        List<Frame> _frames;
        List<SimSnapshot> _snaps;
        List<bool> _choices;

        /// <summary>Tìm chuỗi input thắng level. Trả null nếu không tìm được.</summary>
        public Replay Solve(GameSimulation sim)
        {
            Begin(sim);
            while (State == SolverState.Running) Step(int.MaxValue);
            return Result;
        }

        /// <summary>Bắt đầu một lần giải; gọi <see cref="Step"/> cho tới khi <see cref="State"/> khác Running.</summary>
        public void Begin(GameSimulation sim)
        {
            _sim = sim;
            sim.Reset();
            NodesExplored = 0;
            MaxX = 0f;
            Result = null;
            _visited = new HashSet<long>();
            _frames = new List<Frame> { new Frame { PrevHeld = false } };
            _snaps = new List<SimSnapshot> { sim.Capture() };
            _choices = new List<bool>();
            State = SolverState.Running;
        }

        public void Cancel()
        {
            if (State != SolverState.Running) return;
            State = SolverState.Cancelled;
            Release();
        }

        void Finish(SolverState state, Replay result)
        {
            State = state;
            Result = result;
            Release();
        }

        void Release()
        {
            _visited = null;
            _frames = null;
            _snaps = null;
            _choices = null;
        }

        /// <summary>Thử tối đa <paramref name="maxNodes"/> nút. Trả về trạng thái sau lát này.</summary>
        public SolverState Step(int maxNodes)
        {
            if (State != SolverState.Running) return State;
            var sim = _sim;
            for (int budget = 0; budget < maxNodes; budget++)
            {
                if (_frames.Count == 0)
                {
                    Finish(SolverState.NotFound, null);
                    return State;
                }
                int d = _frames.Count - 1;
                var f = _frames[d];
                if (f.Tried >= 2)
                {
                    _frames.RemoveAt(d);
                    // Frame d là trạng thái sau choices[0..d-1]: bỏ lựa chọn đã dẫn tới nó.
                    if (_choices.Count > 0)
                        _choices.RemoveAt(_choices.Count - 1);
                    continue;
                }
                // Ưu tiên giữ nguyên hành động trước đó (ít lần đổi nút).
                bool held = f.Tried == 0 ? f.PrevHeld : !f.PrevHeld;
                f.Tried++;
                _frames[d] = f;

                if (++NodesExplored > MaxNodes)
                {
                    Finish(SolverState.NotFound, null);
                    return State;
                }

                sim.Restore(_snaps[d]);
                bool pressed = held && !f.PrevHeld;
                SimStatus status = SimStatus.Running;
                for (int t = 0; t < DecisionTicks && status == SimStatus.Running; t++)
                {
                    sim.Step(new TickInput { Held = held, Pressed = pressed && t == 0 });
                    status = sim.Status;
                }

                if (status == SimStatus.Completed)
                {
                    _choices.Add(held);
                    var replay = BuildReplay(sim.Level.Source.Name, _choices, sim.Tick);
                    Finish(SolverState.Solved, replay);
                    return State;
                }
                if (sim.Players[0].X > MaxX) MaxX = sim.Players[0].X;
                if (status == SimStatus.Dead)
                    continue;
                if (!_visited.Add(StateKey(sim, held)))
                    continue;

                _choices.Add(held);
                _frames.Add(new Frame { PrevHeld = held });
                if (_snaps.Count <= d + 1) _snaps.Add(new SimSnapshot());
                sim.CaptureInto(_snaps[d + 1]);
            }
            return State;
        }

        Replay BuildReplay(string name, List<bool> choices, int finalTick)
        {
            var r = new Replay { Level = name };
            bool held = false;
            int tick = 1;
            for (int i = 0; i < choices.Count; i++)
            {
                if (choices[i] != held)
                {
                    r.Toggles.Add(tick);
                    held = choices[i];
                }
                tick += DecisionTicks;
            }
            r.Length = finalTick;
            return r;
        }

        static long StateKey(GameSimulation sim, bool held)
        {
            unchecked
            {
                long h = sim.Tick;
                for (int i = 0; i < sim.PlayerCount; i++)
                {
                    var p = sim.Players[i];
                    h = h * 31 + (long)Math.Round(p.Y * 8f);
                    h = h * 31 + (long)Math.Round(p.VelY * 0.5f);
                    h = h * 31 + p.Gravity;
                    h = h * 31 + (int)p.Form;
                    h = h * 31 + (p.Mini ? 1 : 0);
                    h = h * 31 + (p.OnGround ? 1 : 0);
                    h = h * 31 + (p.PressBuffered ? 1 : 0);
                    h = h * 31 + (p.HoldBoost ? 1 : 0);
                    h = h * 31 + (p.RobotBoosting ? 1 : 0);
                    h = h * 31 + (p.Dashing ? 1 : 0);
                }
                h = h * 31 + sim.SpeedIndex;
                h = h * 31 + (sim.Dual ? 1 : 0);
                h = h * 31 + (held ? 1 : 0);
                return h;
            }
        }
    }
}
