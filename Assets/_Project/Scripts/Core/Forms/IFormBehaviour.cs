namespace DashClone.Core
{
    /// <summary>
    /// Hành vi của một form (Strategy, TECH_PLAN 1 #5). Chỉ cập nhật vận tốc dọc;
    /// di chuyển và va chạm do <see cref="GameSimulation"/> làm chung cho mọi form.
    /// </summary>
    public interface IFormBehaviour
    {
        FormKind Kind { get; }

        /// <summary>Chạm mặt dưới block (theo hệ trọng lực) là an toàn và trượt được.</summary>
        bool CanTouchCeiling { get; }

        /// <summary>
        /// Cập nhật <see cref="PlayerState.VelY"/> cho tick này (xung tức thời rồi gia tốc). Mô phỏng cộng vị trí
        /// bằng vận tốc mới này, đúng thứ tự của game gốc.
        /// </summary>
        void UpdateVelocity(GameSimulation sim, ref PlayerState p, in TickInput input);
    }

    /// <summary>Đăng ký form theo <see cref="FormKind"/>.</summary>
    public static class FormRegistry
    {
        static readonly IFormBehaviour[] Forms =
        {
            new CubeForm(),
            new ShipForm(),
            new BallForm(),
            new UfoForm(),
            new WaveForm(),
            new RobotForm(),
            new SpiderForm(),
            new SwingForm(),
        };

        public static IFormBehaviour Get(FormKind kind) => Forms[(int)kind];
    }

    static class FormMath
    {
        public static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;

        /// <summary>
        /// Hết trạng thái "đang được đẩy" khi vận tốc (hệ trọng lực) đã về khoảng thường (-maxFall, maxRise),
        /// như đoạn đầu nhánh bay của updateJump trong game gốc.
        /// </summary>
        public static void ReleaseBoost(ref PlayerState p, float lv, float maxRise, float maxFall)
        {
            if ((lv >= 0f && lv < maxRise) || (lv <= 0f && lv > -maxFall))
                p.Boosted = false;
        }
    }
}
