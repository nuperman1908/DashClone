using System;

namespace DashClone.Core
{
    // Mọi form làm việc trong "hệ trọng lực": lv = VelY * Gravity, dương là hướng lên (ngược trọng lực).
    // Số liệu lấy từ PhysicsConfig (GDD 4.2, 4.3). Mỗi form chỉ đặt vận tốc cho tick này; mô phỏng cộng vị trí sau đó.

    /// <summary>
    /// Cube: nhảy khi chạm đất, giữ nút thì tự nhảy lại khi chạm đất. Độ cao mỗi cú nhảy cố định: giữ nút
    /// không làm nhảy cao hơn (như game gốc, PlayerObject::updateJump chỉ gán vận tốc nhảy một lần).
    /// </summary>
    public sealed class CubeForm : IFormBehaviour
    {
        public FormKind Kind => FormKind.Cube;
        public bool CanTouchCeiling => false;

        public void UpdateVelocity(GameSimulation sim, ref PlayerState p, in TickInput input)
        {
            var c = sim.Config.cube;
            float lv = p.LocalVelY;

            if (p.OnGround && input.Held && (p.PressBuffered || !p.OnJZone))
            {
                lv = sim.Config.CubeJumpVelocity(p.Mini);
                p.PressBuffered = false;
                p.OnGround = false;
                sim.Emit(SimEventType.Jump, ref p);
            }

            lv -= c.gravity * PhysicsConfig.TickDt;
            if (lv < -c.maxFallSpeed) lv = -c.maxFallSpeed;
            p.VelY = lv * p.Gravity;
        }
    }
}
