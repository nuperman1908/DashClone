namespace DashClone.Core
{
    /// <summary>
    /// Thiết lập lúc bắt đầu một lượt: form, tốc độ, trọng lực, cỡ, lấy từ đầu level.
    /// </summary>
    public readonly struct StartState
    {
        public readonly FormKind Form;
        public readonly int Speed;
        public readonly bool GravityFlipped;
        public readonly bool Mini;

        public StartState(FormKind form, int speed, bool gravityFlipped, bool mini)
        {
            Form = form;
            Speed = speed < 0 ? 0 : speed > 4 ? 4 : speed;
            GravityFlipped = gravityFlipped;
            Mini = mini;
        }

        public StartState(LevelData level)
            : this(level.StartForm, level.StartSpeed, level.StartGravityFlipped, level.StartMini) { }
    }
}
