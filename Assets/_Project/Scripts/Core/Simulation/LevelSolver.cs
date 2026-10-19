using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>
    /// Bộ giải level bằng tìm kiếm theo chiều sâu trên chính mô phỏng: mỗi <see cref="DecisionTicks"/> tick
    /// chọn giữ hoặc thả nút. Dùng để chứng minh level chơi được và sinh replay hồi quy.
    /// Kết quả luôn hợp lệ (được mô phỏng thật), nhưng có thể bỏ sót lời giải do gộp trạng thái gần nhau.
    /// </summary>
    public sealed class LevelSolver
    {
        public int DecisionTicks = 6;
        public int MaxNodes = 3_000_000;

        public int NodesExplored { get; private set; }
        /// <summary>x xa nhất mà một nhánh còn sống đã tới (chẩn đoán khi không giải được).</summary>
        public float MaxX { get; private set; }

        struct Frame
        {
            public bool PrevHeld;
            public int Tried; // 0, 1, 2 lựa chọn đã thử
        }

        /// <summary>Tìm chuỗi input thắng level. Trả null nếu không tìm được.</summary>
        public Replay Solve(GameSimulation sim)
        {
            sim.Reset();
            NodesExplored = 0;
            MaxX = 0f;
            var visited = new HashSet<long>();
            var frames = new List<Frame>();
            var snaps = new List<SimSnapshot>();
            var choices = new List<bool>();

            frames.Add(new Frame { PrevHeld = false });
            snaps.Add(sim.Capture());

            while (frames.Count > 0)
            {
                int d = frames.Count - 1;
                var f = frames[d];
                if (f.Tried >= 2)
                {
                    frames.RemoveAt(d);
                    // Frame d là trạng thái sau choices[0..d-1]: bỏ lựa chọn đã dẫn tới nó.
                    if (choices.Count > 0)
                        choices.RemoveAt(choices.Count - 1);
                    continue;
                }
                // Ưu tiên giữ nguyên hành động trước đó (ít lần đổi nút).
                bool held = f.Tried == 0 ? f.PrevHeld : !f.PrevHeld;
                f.Tried++;
                frames[d] = f;

                if (++NodesExplored > MaxNodes)
                    return null;

                sim.Restore(snaps[d]);
                bool pressed = held && !f.PrevHeld;
                SimStatus status = SimStatus.Running;
                for (int t = 0; t < DecisionTicks && status == SimStatus.Running; t++)
                {
                    sim.Step(new TickInput { Held = held, Pressed = pressed && t == 0 });
                    status = sim.Status;
                }

                if (status == SimStatus.Completed)
                {
                    choices.Add(held);
                    return BuildReplay(sim.Level.Source.Name, choices, sim.Tick);
                }
                if (sim.Players[0].X > MaxX) MaxX = sim.Players[0].X;
                if (status == SimStatus.Dead)
                    continue;
                if (!visited.Add(StateKey(sim, held)))
                    continue;

                choices.Add(held);
                frames.Add(new Frame { PrevHeld = held });
                if (snaps.Count <= d + 1) snaps.Add(new SimSnapshot());
                sim.CaptureInto(snaps[d + 1]);
            }
            return null;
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
