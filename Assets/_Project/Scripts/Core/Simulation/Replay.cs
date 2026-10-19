using System;
using System.Collections.Generic;
using System.Text;

namespace DashClone.Core
{
    /// <summary>
    /// Bản ghi input theo tick (TECH_PLAN 8.3). Lưu các tick mà trạng thái giữ nút đổi,
    /// bắt đầu ở trạng thái thả. Dùng làm test hồi quy và nền cho practice mode.
    /// </summary>
    public sealed class Replay
    {
        public string Level = "";
        /// <summary>Các tick (bắt đầu từ 1) mà trạng thái giữ nút đảo.</summary>
        public readonly List<int> Toggles = new List<int>();
        /// <summary>Tổng số tick đã ghi.</summary>
        public int Length;

        bool _recHeld;

        /// <summary>Ghi input của tick thứ <paramref name="tick"/>.</summary>
        public void Record(int tick, in TickInput input)
        {
            bool held = input.Held || input.Pressed;
            // Bấm và thả trong cùng một tick được ghi thành giữ một tick.
            if (input.Pressed && _recHeld)
            {
                Toggles.Add(tick);
                Toggles.Add(tick);
            }
            else if (held != _recHeld)
            {
                Toggles.Add(tick);
            }
            _recHeld = held;
            if (tick > Length) Length = tick;
        }

        /// <summary>Trình phát: trả input cho từng tick theo thứ tự.</summary>
        public sealed class Player
        {
            readonly Replay _r;
            int _next;
            bool _held;

            public Player(Replay r) { _r = r; }

            public TickInput Next(int tick)
            {
                bool pressed = false;
                while (_next < _r.Toggles.Count && _r.Toggles[_next] <= tick)
                {
                    _held = !_held;
                    if (_held) pressed = true; // chuỗi thả-bấm trong cùng tick vẫn là một lần bấm mới
                    _next++;
                }
                return new TickInput { Held = _held || pressed, Pressed = pressed };
            }
        }

        public string ToJson()
        {
            var sb = new StringBuilder();
            sb.Append("{\"level\": ");
            MiniJson.WriteString(sb, Level);
            sb.Append(", \"length\": ").Append(Length);
            sb.Append(", \"toggles\": ");
            MiniJson.WriteValue(sb, Toggles);
            sb.Append("}\n");
            return sb.ToString();
        }

        public static Replay FromJson(string json)
        {
            if (!(MiniJson.Parse(json) is Dictionary<string, object> d))
                throw new FormatException("Replay JSON phải là object");
            var r = new Replay();
            if (d.TryGetValue("level", out var l) && l is string ls) r.Level = ls;
            if (d.TryGetValue("length", out var n) && n is double nd) r.Length = (int)nd;
            if (d.TryGetValue("toggles", out var t) && t is List<object> tl)
                foreach (var v in tl)
                    r.Toggles.Add((int)(double)v);
            return r;
        }

        /// <summary>Chạy replay trên mô phỏng (đã Reset) tới khi hết bản ghi hoặc lượt kết thúc.</summary>
        public static SimStatus Run(GameSimulation sim, Replay replay, int extraTicks = 0)
        {
            var player = new Player(replay);
            int limit = replay.Length + extraTicks;
            for (int t = 1; t <= limit && sim.Status == SimStatus.Running; t++)
                sim.Step(player.Next(t));
            return sim.Status;
        }
    }
}
