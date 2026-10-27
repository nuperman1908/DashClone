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
                // Trừ trọng lực ngay tick nhảy: apex đo được 2.128 khớp số đo trong game (2.1333). Bỏ bước này
                // (như đọc thẳng updateJump) cho 2.221, lệch hẳn.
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

    /// <summary>
    /// Ship (decompile, nhánh isShip của updateJump): giữ thì tăng tốc lên, thả thì rơi; gia tốc khác nhau khi đang lên
    /// hay đang rơi. Vận tốc kẹp trong [-maxFall, maxRise] trừ lúc vừa được pad/orb đẩy.
    /// </summary>
    public sealed class ShipForm : IFormBehaviour
    {
        public FormKind Kind => FormKind.Ship;
        public bool CanTouchCeiling => true;

        public void UpdateVelocity(GameSimulation sim, ref PlayerState p, in TickInput input)
        {
            var s = sim.Config.ship;
            float g = sim.Config.cube.gravity;
            float d = p.Mini ? s.miniDivisor : 1f;
            float maxRise = s.maxRiseSpeed / d, maxFall = s.maxFallSpeed / d;
            float lv = p.LocalVelY;
            FormMath.ReleaseBoost(ref p, lv, maxRise, maxFall);

            float a;
            if (input.Held)
                a = p.Boosted && lv >= 0f ? -s.boostedHoldDecel : lv < 0f ? s.holdAccelFalling : s.holdAccelRising;
            else
                a = lv < 0f ? -s.releaseAccelFalling : -s.releaseAccelRising;
            lv += a * g / d * PhysicsConfig.TickDt;
            if (!p.Boosted) lv = FormMath.Clamp(lv, -maxFall, maxRise);
            p.VelY = lv * p.Gravity;
        }
    }

    /// <summary>Ball: bấm khi đang chạm mặt thì đảo trọng lực.</summary>
    public sealed class BallForm : IFormBehaviour
    {
        public FormKind Kind => FormKind.Ball;
        public bool CanTouchCeiling => true;

        public void UpdateVelocity(GameSimulation sim, ref PlayerState p, in TickInput input)
        {
            var b = sim.Config.ball;
            if (p.PressBuffered && (p.OnGround || p.OnCeiling))
            {
                p.PressBuffered = false;
                sim.FlipGravity(ref p);
                p.VelY = -b.flipSpeed * (p.Mini ? sim.Config.cube.miniJumpFactor : 1f) * p.Gravity;
                p.OnGround = false;
                p.OnCeiling = false;
            }
            float lv = p.LocalVelY;
            lv -= sim.Config.cube.gravity * b.gravityFactor * PhysicsConfig.TickDt;
            // Game gốc chỉ giới hạn tốc độ rơi, không giới hạn chiều đi lên (pad, orb).
            if (lv < -b.maxFallSpeed) lv = -b.maxFallSpeed;
            p.VelY = lv * p.Gravity;
        }
    }

    /// <summary>
    /// UFO (decompile, nhánh isBird): mỗi lần bấm nâng vận tốc lên ít nhất một hop (không giảm nếu đang lên nhanh hơn),
    /// bấm được giữa không. Trọng lực mạnh hơn khi đang lên; vận tốc kẹp như ship.
    /// </summary>
    public sealed class UfoForm : IFormBehaviour
    {
        public FormKind Kind => FormKind.Ufo;
        public bool CanTouchCeiling => true;

        public void UpdateVelocity(GameSimulation sim, ref PlayerState p, in TickInput input)
        {
            var u = sim.Config.ufo;
            float d = p.Mini ? u.miniDivisor : 1f;
            float maxRise = u.maxRiseSpeed / d, maxFall = u.maxFallSpeed / d;
            float lv = p.LocalVelY;
            FormMath.ReleaseBoost(ref p, lv, maxRise, maxFall);
            if (p.PressBuffered)
            {
                p.PressBuffered = false;
                float gRise = sim.Config.cube.gravity * u.riseGravityFactor / d;
                float hop = PhysicsConfig.VelocityForApex(gRise, p.Mini ? u.miniHopApex : u.hopApex);
                if (hop > lv) lv = hop;
                p.OnGround = false;
                sim.Emit(SimEventType.Jump, ref p);
            }
            float k = lv < 0f ? u.fallGravityFactor : u.riseGravityFactor;
            lv -= sim.Config.cube.gravity * k / d * PhysicsConfig.TickDt;
            if (!p.Boosted) lv = FormMath.Clamp(lv, -maxFall, maxRise);
            p.VelY = lv * p.Gravity;
        }
    }

    /// <summary>Wave: giữ đi chéo lên, thả đi chéo xuống, tốc độ dọc = ±tốc độ ngang × độ dốc.</summary>
    public sealed class WaveForm : IFormBehaviour
    {
        public FormKind Kind => FormKind.Wave;
        public bool CanTouchCeiling => true;

        public void UpdateVelocity(GameSimulation sim, ref PlayerState p, in TickInput input)
        {
            var w = sim.Config.wave;
            float slope = p.Mini ? w.miniSlope : w.slope;
            float lv = (input.Held ? 1f : -1f) * sim.HorizontalSpeed * slope;
            p.VelY = lv * p.Gravity;
        }
    }

    /// <summary>Robot: giữ nút để bay cao hơn, tối đa <see cref="RobotConfig.maxHoldTime"/>.</summary>
    public sealed class RobotForm : IFormBehaviour
    {
        public FormKind Kind => FormKind.Robot;
        public bool CanTouchCeiling => false;

        /// <summary>
        /// v0 sao cho giữ đủ thời gian T (vận tốc giữ nguyên) rồi rơi tự do đạt đúng apex tối đa:
        /// apex = v0·T + v0²/(2g). (Decompile cho v0 = nửa nhảy cube → apex 3.42, thấp hơn số đo 3.5111; giữ số đo.)
        /// </summary>
        public static float LaunchVelocity(float g, float apex, float holdTime)
            => (float)(-g * holdTime + Math.Sqrt(g * g * holdTime * holdTime + 2.0 * g * apex));

        public void UpdateVelocity(GameSimulation sim, ref PlayerState p, in TickInput input)
        {
            var r = sim.Config.robot;
            float g = sim.Config.cube.gravity * r.gravityFactor;
            int maxTicks = (int)Math.Round(r.maxHoldTime * PhysicsConfig.TickRate);
            float lv = p.LocalVelY;

            if (p.OnGround && input.Held && (p.PressBuffered || !p.OnJZone))
            {
                float ticksTime = maxTicks * PhysicsConfig.TickDt;
                lv = LaunchVelocity(g, p.Mini ? r.miniMaxApex : r.maxApex, ticksTime);
                p.PressBuffered = false;
                p.RobotBoosting = true;
                p.RobotHoldTicks = 0;
                p.OnGround = false;
                sim.Emit(SimEventType.Jump, ref p);
            }

            if (p.RobotBoosting && input.Held && p.RobotHoldTicks < maxTicks)
            {
                // Game gốc cộng bù đúng phần trọng lực khi còn giữ nút: vận tốc giữ nguyên.
                p.RobotHoldTicks++;
            }
            else
            {
                p.RobotBoosting = false;
                lv -= g * PhysicsConfig.TickDt;
                if (lv < -r.maxFallSpeed) lv = -r.maxFallSpeed;
            }
            p.VelY = lv * p.Gravity;
        }
    }

    /// <summary>Spider: bấm khi chạm đất thì dịch chuyển tức thời tới bề mặt đối diện và đảo trọng lực.</summary>
    public sealed class SpiderForm : IFormBehaviour
    {
        public FormKind Kind => FormKind.Spider;
        public bool CanTouchCeiling => false;

        public void UpdateVelocity(GameSimulation sim, ref PlayerState p, in TickInput input)
        {
            var sp = sim.Config.spider;
            if (p.OnGround && p.PressBuffered)
            {
                p.PressBuffered = false;
                sim.SpiderTeleport(ref p);
                p.VelY = 0f;
                return;
            }
            float lv = p.LocalVelY;
            lv -= sim.Config.cube.gravity * sp.gravityFactor * PhysicsConfig.TickDt;
            if (lv < -sp.maxFallSpeed) lv = -sp.maxFallSpeed;
            p.VelY = lv * p.Gravity;
        }
    }

    /// <summary>Swing: bấm (ở bất kỳ đâu) để đảo trọng lực, quỹ đạo cong.</summary>
    public sealed class SwingForm : IFormBehaviour
    {
        public FormKind Kind => FormKind.Swing;
        public bool CanTouchCeiling => true;

        public void UpdateVelocity(GameSimulation sim, ref PlayerState p, in TickInput input)
        {
            var s = sim.Config.swing;
            if (p.PressBuffered)
            {
                p.PressBuffered = false;
                sim.FlipGravity(ref p);
                // Game gốc: đảo trọng lực rồi giữ 80% vận tốc hiện có.
                p.VelY *= s.flipVelocityFactor;
                p.OnGround = false;
                p.OnCeiling = false;
            }
            float lv = p.LocalVelY;
            float g = sim.Config.cube.gravity * (p.Mini ? s.miniGravityFactor : s.gravityFactor);
            lv = FormMath.Clamp(lv - g * PhysicsConfig.TickDt, -s.maxVerticalSpeed, s.maxVerticalSpeed);
            p.VelY = lv * p.Gravity;
        }
    }
}
