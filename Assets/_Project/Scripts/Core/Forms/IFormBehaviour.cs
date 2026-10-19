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
        /// Cập nhật <see cref="PlayerState.VelY"/> cho tick này. <paramref name="startVelY"/> là vận tốc
        /// sau các xung tức thời (nhảy, đảo) và trước gia tốc, để tích phân hình thang chính xác.
        /// </summary>
        void UpdateVelocity(GameSimulation sim, ref PlayerState p, in TickInput input, out float startVelY);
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
    }
}
