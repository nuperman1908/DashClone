namespace DashClone.Core
{
    /// <summary>
    /// Tích lũy thời gian frame thành số tick cố định 240 Hz (TECH_PLAN 3).
    /// Chặn frame quá dài để tránh spiral of death.
    /// </summary>
    public sealed class FixedStepRunner
    {
        public const double MaxFrameDelta = 0.1;

        double _accumulator;

        /// <summary>Phần dư sau các tick đã chạy, 0..1, dùng để nội suy hình ảnh.</summary>
        public float Alpha => (float)(_accumulator / PhysicsConfig.TickDt);

        /// <summary>Cộng thời gian frame và trả về số tick cần chạy.</summary>
        public int Advance(double frameDelta)
        {
            if (frameDelta < 0) frameDelta = 0;
            if (frameDelta > MaxFrameDelta) frameDelta = MaxFrameDelta;
            _accumulator += frameDelta;
            int ticks = 0;
            const double dt = 1.0 / PhysicsConfig.TickRate;
            while (_accumulator >= dt)
            {
                _accumulator -= dt;
                ticks++;
            }
            return ticks;
        }

        public void Reset() => _accumulator = 0;
    }
}
