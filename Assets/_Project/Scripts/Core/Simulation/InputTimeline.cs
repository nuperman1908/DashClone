namespace DashClone.Core
{
    /// <summary>
    /// Gán các cạnh bấm/thả có timestamp vào từng tick cố định (GDD 12: xử lý trong tick kế tiếp).
    /// Tick j của frame kết thúc tại firstTickEnd + j·tickReal; cạnh thuộc tick đầu tiên kết thúc sau nó.
    /// Cạnh rơi vào phần thời gian dư (chưa đủ một tick) được giữ lại cho frame sau. Không cấp phát.
    /// </summary>
    public sealed class InputTimeline
    {
        struct Edge
        {
            public double Time;
            public bool Down;
        }

        public const int Capacity = 64;

        readonly Edge[] _edges = new Edge[Capacity];
        int _head;
        int _count;
        bool _held;
        double _firstTickEnd;
        double _tickReal;
        int _tickIndex;

        public int Pending => _count;
        public bool Held => _held;

        public void Push(double time, bool down)
        {
            if (_count == Capacity)
            {
                _head = (_head + 1) % Capacity; // tràn: bỏ cạnh cũ nhất
                _count--;
            }
            _edges[(_head + _count) % Capacity] = new Edge { Time = time, Down = down };
            _count++;
        }

        /// <summary>
        /// Bắt đầu frame tại thời điểm <paramref name="now"/>: sẽ chạy <paramref name="ticks"/> tick dài
        /// <paramref name="tickReal"/> giây, còn dư <paramref name="leftover"/> giây chưa thành tick.
        /// </summary>
        public void BeginFrame(double now, int ticks, double tickReal, double leftover)
        {
            _tickReal = tickReal;
            _firstTickEnd = now - leftover - (ticks - 1) * tickReal;
            _tickIndex = 0;
        }

        public TickInput NextTick()
        {
            double end = _firstTickEnd + _tickIndex * _tickReal;
            _tickIndex++;
            bool pressed = false;
            while (_count > 0 && _edges[_head].Time <= end)
            {
                var e = _edges[_head];
                _head = (_head + 1) % Capacity;
                _count--;
                if (e.Down && !_held) pressed = true;
                _held = e.Down;
            }
            // Bấm rồi thả trong cùng một tick vẫn là một lần bấm (giữ đúng một tick).
            return new TickInput { Held = _held || pressed, Pressed = pressed };
        }

        public void Clear(bool held)
        {
            _head = 0;
            _count = 0;
            _held = held;
        }
    }
}
