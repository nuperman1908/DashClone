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
        /// <summary>Băm <see cref="LevelHash"/> của level mà replay này thắng (xác minh, FDD 7.1); rỗng với replay cũ.</summary>
        public string LevelHash = "";
        /// <summary>Các tick (bắt đầu từ 1) mà trạng thái giữ nút đảo.</summary>
        public readonly List<int> Toggles;
        /// <summary>Tổng số tick đã ghi.</summary>
        public int Length;

        bool _recHeld;

        /// <summary>Trần số lần đổi nút khi đọc file (chống file độc).</summary>
        public const int MaxToggles = 2_000_000;
        /// <summary>Trần độ dài (20 phút ở 240 Hz) để chạy lại replay lạ không treo máy.</summary>
        public const int MaxLengthTicks = 240 * 60 * 20;

        public Replay() : this(16) { }

        /// <summary>Cấp sẵn sức chứa để ghi lúc chơi không cấp phát (G4).</summary>
        public Replay(int capacity) { Toggles = new List<int>(capacity); }

        /// <summary>Xóa để ghi lượt mới, giữ bộ nhớ đã cấp.</summary>
        public void Clear()
        {
            Toggles.Clear();
            Length = 0;
            _recHeld = false;
        }

        public Replay Copy()
        {
            var r = new Replay(Toggles.Count) { Level = Level, LevelHash = LevelHash, Length = Length };
            r.Toggles.AddRange(Toggles);
            return r;
        }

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
            if (!string.IsNullOrEmpty(LevelHash))
            {
                sb.Append(", \"levelSha256\": ");
                MiniJson.WriteString(sb, LevelHash);
            }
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
            if (d.TryGetValue("levelSha256", out var h) && h is string hs) r.LevelHash = hs;
            if (d.TryGetValue("length", out var n) && n is double nd) r.Length = (int)nd;
            if (d.TryGetValue("toggles", out var t) && t is List<object> tl)
                foreach (var v in tl)
                {
                    // Replay có thể đến từ gói zip của người khác: chỉ nhận số nguyên dương tăng dần, có trần.
                    if (!(v is double dv) || dv < 0 || dv > int.MaxValue || r.Toggles.Count >= MaxToggles)
                        throw new FormatException("Replay có tick không hợp lệ");
                    int tick = (int)dv;
                    if (r.Toggles.Count > 0 && tick < r.Toggles[r.Toggles.Count - 1])
                        throw new FormatException("Replay có tick không tăng dần");
                    r.Toggles.Add(tick);
                }
            if (r.Length < 0 || r.Length > MaxLengthTicks) throw new FormatException("Replay có độ dài không hợp lệ");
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
