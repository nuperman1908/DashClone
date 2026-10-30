using System;

namespace DashClone.Core
{
    /// <summary>Object kích hoạt khi người chơi chạm vào (portal, pad) hoặc bấm khi đang chạm (orb).</summary>
    public interface IInteractable
    {
        /// <summary>Cần có một lần bấm chưa dùng khi đang chạm (orb).</summary>
        bool RequiresPress { get; }
        SimEventType EventType { get; }
        void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj);
    }

    /// <summary>
    /// Interactable có điều kiện: khi <see cref="CanActivate"/> trả về false thì object không bị tiêu thụ,
    /// không chiếm lần bấm của form và vẫn kích hoạt được ở lần chạm sau.
    /// </summary>
    public interface IConditionalInteractable : IInteractable
    {
        bool CanActivate(GameSimulation sim, in PlayerState p, in BakedObject obj);
    }

    public sealed class FormPortal : IInteractable
    {
        readonly FormKind _form;
        public FormPortal(FormKind form) { _form = form; }
        public bool RequiresPress => false;
        public SimEventType EventType => SimEventType.Portal;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj)
        {
            if (p.Form != _form)
            {
                // Như GD 2.2 (toggleFlyMode/BirdMode/DartMode/SwingMode): mỗi lần bật hoặc tắt ship, UFO, wave, swing
                // giảm một nửa vận tốc dọc và rời mặt đất. Cube, ball, robot, spider giữ nguyên đà, nên
                // ship → UFO còn 1/4, ship → cube còn 1/2, cube → ball giữ nguyên.
                if (HalvesVelocity(p.Form)) { p.VelY *= 0.5f; p.OnGround = false; }
                if (HalvesVelocity(_form)) { p.VelY *= 0.5f; p.OnGround = false; }
                p.Form = _form;
                p.RobotBoosting = false;
                p.Dashing = false;
                sim.Emit(SimEventType.FormChanged, ref p, obj.SourceIndex);
            }
            if (obj.FreeMode)
                p.HasCorridor = false; // GD Free Mode: không đáy/trần, camera theo người chơi
            else
                sim.ApplyCorridor(ref p, obj.Y, obj.CorridorBottom);
        }

        static bool HalvesVelocity(FormKind f)
            => f == FormKind.Ship || f == FormKind.Ufo || f == FormKind.Wave || f == FormKind.Swing;
    }

    public sealed class GravityPortal : IInteractable
    {
        public enum Mode { Normal, Flip, Toggle }
        readonly Mode _mode;
        public GravityPortal(Mode mode) { _mode = mode; }
        public bool RequiresPress => false;
        public SimEventType EventType => SimEventType.Portal;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj)
        {
            bool flip = _mode == Mode.Toggle
                || (_mode == Mode.Normal && p.Gravity < 0)
                || (_mode == Mode.Flip && p.Gravity > 0);
            if (!flip)
                return;
            sim.FlipGravity(ref p);
            p.VelY *= 0.5f;
        }
    }

    public sealed class SizePortal : IInteractable
    {
        readonly bool _mini;
        public SizePortal(bool mini) { _mini = mini; }
        public bool RequiresPress => false;
        public SimEventType EventType => SimEventType.Portal;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj) => p.Mini = _mini;
    }

    public sealed class MirrorPortal : IInteractable
    {
        readonly bool _on;
        public MirrorPortal(bool on) { _on = on; }
        public bool RequiresPress => false;
        public SimEventType EventType => SimEventType.Portal;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj) => sim.Mirrored = _on;
    }

    public sealed class DualPortal : IInteractable
    {
        readonly bool _on;
        public DualPortal(bool on) { _on = on; }
        public bool RequiresPress => false;
        public SimEventType EventType => SimEventType.Portal;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj)
            => sim.SetDual(_on, ref p, in obj);
    }

    public sealed class TeleportPortal : IInteractable
    {
        public bool RequiresPress => false;
        public SimEventType EventType => SimEventType.Teleport;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj)
        {
            // Vùng chơi (trần/sàn của ship...) gắn với portal form, không đi theo teleport;
            // nếu điểm ra nằm ngoài vùng chơi thì mặt biên kẹp người chơi lại ở tick kế tiếp.
            p.Y += obj.TeleportDy;
        }
    }

    public sealed class SpeedPortal : IInteractable
    {
        readonly int _speed;
        public SpeedPortal(int speedIndex) { _speed = speedIndex; }
        public bool RequiresPress => false;
        public SimEventType EventType => SimEventType.Portal;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj) => sim.SpeedIndex = _speed;
    }

    /// <summary>Đảo hướng chạy ngang; vận tốc dọc và trọng lực giữ nguyên nên quỹ đạo đối xứng với đà cũ.</summary>
    public sealed class ReversePortal : IInteractable
    {
        public bool RequiresPress => false;
        public SimEventType EventType => SimEventType.Portal;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj)
            => sim.Direction = -sim.Direction;
    }

    /// <summary>Pad: chạm là kích hoạt. Lực theo hệ trọng lực của người chơi.</summary>
    public sealed class Pad : IInteractable
    {
        public enum Kind { Pink, Yellow, Red, Blue }
        readonly Kind _kind;
        public Pad(Kind kind) { _kind = kind; }
        public bool RequiresPress => false;
        public SimEventType EventType => SimEventType.Pad;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj)
        {
            var c = sim.Config.padOrb;
            // propellPlayer (GD 2.2081): 16 unit/frame × bumpMod × (mini 0.8); ball/spider/swing × 0.6.
            float v0 = c.padVelocity * (p.Mini ? sim.Config.cube.miniJumpFactor : 1f);
            if (p.Form == FormKind.Ball || p.Form == FormKind.Spider || p.Form == FormKind.Swing) v0 *= c.padBallFactor;
            if (obj.Reverse)
                sim.Direction = -sim.Direction;
            if (p.Form == FormKind.Wave && _kind != Kind.Blue)
                return; // Wave không nhận lực pad.
            switch (_kind)
            {
                case Kind.Pink: Launch(ref p, c.pinkPad * PinkMod(p.Form) * v0, false); break;
                case Kind.Yellow: Launch(ref p, c.yellowPad * v0, false); break;
                // Chỉ pad đỏ bật m_isVelocityUncapped: ship/UFO chưa bị kẹp vận tốc ngay.
                case Kind.Red: Launch(ref p, c.redPad * RedMod(p.Form, p.Mini) * v0, true); break;
                case Kind.Blue:
                    sim.FlipGravity(ref p);
                    Launch(ref p, -c.bluePad * v0, false);
                    break;
            }
        }

        // bumpMod theo form so với cube (GJBaseGameLayer::getBumpMod; suy từ vận tốc pad đo được, GD-Remake).
        static float PinkMod(FormKind f)
        {
            switch (f)
            {
                case FormKind.Ship: return 0.35f / 0.65f;
                case FormKind.Ufo: return 0.4f / 0.65f;
                case FormKind.Ball: return 0.7f / 0.65f;
                default: return 1f;
            }
        }

        static float RedMod(FormKind f, bool mini)
        {
            switch (f)
            {
                case FormKind.Ship: return (mini ? 0.95f : 0.63f) / 1.25f;
                case FormKind.Ufo: return (mini ? 0.98f : 0.6f) / 1.25f;
                default: return 1f;
            }
        }

        internal static void Launch(ref PlayerState p, float localVel, bool uncapped)
        {
            p.VelY = localVel * p.Gravity;
            p.OnGround = false;
            p.OnCeiling = false;
            p.RobotBoosting = false;
            p.Dashing = false;
            p.Boosted = uncapped;
        }
    }

    /// <summary>Orb: bấm khi đang chạm. Mỗi orb dùng một lần trừ khi bật Multi-Activate.</summary>
    public sealed class Orb : IInteractable
    {
        public enum Kind { Pink, Yellow, Red, Blue, Green, Black }
        readonly Kind _kind;
        public Orb(Kind kind) { _kind = kind; }
        public bool RequiresPress => true;
        public SimEventType EventType => SimEventType.Orb;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj)
        {
            var c = sim.Config.padOrb;
            // m_yStart đổi theo portal tốc độ (updateTimeMod).
            float v0 = sim.Config.CubeJumpVelocity(p.Mini, sim.SpeedIndex);
            // ringJump (GD 2.2081): ball/spider × 0.7, swing × 0.6 sau cùng (trước bước giảm nửa khi đảo của orb xanh).
            if (p.Form == FormKind.Ball || p.Form == FormKind.Spider) v0 *= c.orbBallFactor;
            else if (p.Form == FormKind.Swing) v0 *= c.orbSwingFactor;
            if (obj.Reverse)
                sim.Direction = -sim.Direction;
            if (p.Form == FormKind.Wave && _kind != Kind.Blue && _kind != Kind.Green)
                return;
            switch (_kind)
            {
                case Kind.Pink: Pad.Launch(ref p, c.pinkOrb * PinkFactor(p.Form) * v0, false); break;
                case Kind.Yellow: Pad.Launch(ref p, c.yellowOrb * (p.Form == FormKind.Robot ? 0.9f : 1f) * v0, false); break;
                // Orb đỏ và orb đen bật m_isVelocityUncapped.
                case Kind.Red: Pad.Launch(ref p, c.redOrb * RedFactor(p.Form, p.Mini) * v0, true); break;
                case Kind.Black: Pad.Launch(ref p, -c.blackOrbSpeed * BlackFactor(p.Form), true); break;
                case Kind.Blue:
                    sim.FlipGravity(ref p);
                    Pad.Launch(ref p, -c.blueFlip * v0, false);
                    break;
                case Kind.Green:
                    sim.FlipGravity(ref p);
                    Pad.Launch(ref p, c.greenOrb * (p.Form == FormKind.Ship ? 0.7f : 1f) * v0, false);
                    break;
            }
            if (p.Form == FormKind.Wave)
                p.VelY = 0f; // wave tự đặt vận tốc mỗi tick, chỉ giữ việc đảo trọng lực.
        }

        // Hệ số theo form so với cube (OpenGD PlayerObject::ringJump), chia cho hệ số cube trong PadOrbConfig.
        static float PinkFactor(FormKind f)
        {
            switch (f)
            {
                case FormKind.Ship: return 0.37f / 0.72f;
                case FormKind.Ufo: return 0.42f / 0.72f;
                case FormKind.Ball: return 0.77f / 0.72f;
                default: return 1f;
            }
        }

        static float RedFactor(FormKind f, bool mini)
        {
            switch (f)
            {
                case FormKind.Ship: return (mini ? 1.4f : 1f) / 1.38f;
                case FormKind.Ufo: return (mini ? 1.36f : 1.02f) / 1.38f;
                case FormKind.Ball:
                case FormKind.Spider: return 1.34f / 1.38f;
                case FormKind.Robot: return 1.28f / 1.38f;
                default: return 1f;
            }
        }

        static float BlackFactor(FormKind f)
        {
            switch (f)
            {
                case FormKind.Ufo: return 11.2f / 15f;
                case FormKind.Ship:
                case FormKind.Wave:
                case FormKind.Swing: return 14f / 15f; // isFlying()
                case FormKind.Spider: return 16.5f / 15f;
                default: return 1f;
            }
        }
    }

    /// <summary>
    /// Pad/orb Spider: dịch chuyển tới bề mặt đặc gần nhất phía "trên" (ngược trọng lực) rồi đảo trọng lực.
    /// Không có bề mặt trong tầm thì không làm gì và không bị tiêu thụ.
    /// </summary>
    public sealed class SpiderTrigger : IConditionalInteractable
    {
        readonly bool _orb;
        public SpiderTrigger(bool orb) { _orb = orb; }
        public bool RequiresPress => _orb;
        public SimEventType EventType => _orb ? SimEventType.Orb : SimEventType.Pad;

        public bool CanActivate(GameSimulation sim, in PlayerState p, in BakedObject obj)
            => sim.FindSpiderSurface(in p, sim.Config.padOrb.spiderRange, out _);

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj)
        {
            if (obj.Reverse)
                sim.Direction = -sim.Direction;
            if (p.Form == FormKind.Wave)
                return; // Wave chỉ nhận orb xanh dương/xanh lá và pad xanh dương.
            sim.TrySpiderTeleport(ref p, sim.Config.padOrb.spiderRange);
        }
    }

    /// <summary>Orb Toggle: bấm khi đang chạm để Toggle hoặc Spawn group đích; không đổi trạng thái người chơi.</summary>
    public sealed class ToggleOrb : IInteractable
    {
        public bool RequiresPress => true;
        public SimEventType EventType => SimEventType.Orb;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj)
        {
            if (obj.Reverse)
                sim.Direction = -sim.Direction;
            if (obj.SpawnMode)
                sim.QueueSpawn(obj.TargetGroup, obj.Delay);
            else
                sim.SetGroupVisible(obj.TargetGroup, obj.On);
        }
    }

    /// <summary>
    /// Orb teleport: bấm khi đang chạm để đặt y của icon bằng y của một object trong group đích (chọn ngẫu nhiên tất định
    /// nếu có nhiều). Group không còn object hiện thì orb không bị tiêu thụ. x và vận tốc giữ nguyên.
    /// </summary>
    public sealed class TeleportOrb : IConditionalInteractable
    {
        public bool RequiresPress => true;
        public SimEventType EventType => SimEventType.Teleport;

        public bool CanActivate(GameSimulation sim, in PlayerState p, in BakedObject obj)
            => sim.HasLiveGroupMember(obj.TargetGroup);

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj)
        {
            if (obj.Reverse)
                sim.Direction = -sim.Direction;
            sim.TeleportToGroupRandom(player, ref p, obj.TargetGroup, obj.SourceIndex);
        }
    }

    /// <summary>Khối Toggle: người chơi chạm vào thì Toggle hoặc Spawn group đích (một lần, hoặc mỗi lần chạm nếu multi).</summary>
    public sealed class TouchToggle : IInteractable
    {
        public bool RequiresPress => false;
        public SimEventType EventType => SimEventType.Special;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj)
        {
            if (obj.SpawnMode)
                sim.QueueSpawn(obj.TargetGroup, obj.Delay);
            else
                sim.SetGroupVisible(obj.TargetGroup, obj.On);
        }
    }

    /// <summary>
    /// Vùng lực: mỗi tick người chơi đang chạm, đẩy theo hướng "lên" của object quay theo góc xoay (chiều kim đồng hồ).
    /// Cường độ = strength × trọng lực cube (strength 1 triệt tiêu trọng lực khi đẩy lên). Thành phần dọc cộng vào vận tốc,
    /// thành phần ngang dịch vị trí mỗi tick (tốc độ chạy ngang vốn không đổi). Luôn Multi.
    /// </summary>
    public sealed class ForceField : IInteractable
    {
        public bool RequiresPress => false;
        public SimEventType EventType => SimEventType.Special;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj)
        {
            // DashAngle = -Rot (radian, Rot theo chiều kim đồng hồ): vector "lên" quay theo Rot là (sin Rot, cos Rot).
            float rot = -obj.DashAngle;
            float ux = (float)Math.Sin(rot), uy = (float)Math.Cos(rot);
            float accel = obj.Strength * sim.Config.cube.gravity;
            p.VelY += uy * accel * sim.DtY;
            p.X += ux * accel * PhysicsConfig.TickDt * PhysicsConfig.TickDt;
            if (uy * p.Gravity > 0f)
                p.OnGround = false;
        }
    }

    /// <summary>
    /// Xu: chạm là nhặt. Không đổi trạng thái người chơi; "đã nhặt" nằm ở cờ kích hoạt của mô phỏng
    /// (được chụp và hoàn tác cùng checkpoint), đếm bằng <see cref="GameSimulation.CoinsCollected"/>.
    /// </summary>
    public sealed class CoinPickup : IInteractable
    {
        public bool RequiresPress => false;
        public SimEventType EventType => SimEventType.Coin;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj) { }
    }

    /// <summary>
    /// Vật phẩm đếm: như xu, chạm là nhặt và "đã nhặt" nằm ở cờ kích hoạt (chụp/hoàn tác cùng checkpoint).
    /// Bộ đếm item được suy ra từ các pickup đã nhặt (<see cref="GameSimulation.ItemCount"/>), nên không có trạng thái riêng.
    /// </summary>
    public sealed class ItemPickup : IInteractable
    {
        public bool RequiresPress => false;
        public SimEventType EventType => SimEventType.Item;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj) { }
    }

    /// <summary>Dash orb: bay thẳng theo mũi tên khi còn giữ nút. Bản hồng đảo trọng lực.</summary>
    public sealed class DashOrb : IInteractable
    {
        const float MaxAngle = 70f * (float)Math.PI / 180f;
        readonly bool _flip;
        public DashOrb(bool flip) { _flip = flip; }
        public bool RequiresPress => true;
        public SimEventType EventType => SimEventType.Orb;

        public void Activate(GameSimulation sim, int player, ref PlayerState p, in BakedObject obj)
        {
            if (_flip)
                sim.FlipGravity(ref p);
            // Lấy sin của góc xoay gốc (không kẹp góc): xoay 270° vẫn bay lên, 180° bay ngang; chỉ kẹp độ dốc tối đa.
            float maxSin = (float)Math.Sin(MaxAngle);
            float s = FormMath.Clamp((float)Math.Sin(obj.DashAngle), -maxSin, maxSin);
            p.Dashing = true;
            // Tốc độ ngang giữ nguyên để đồng bộ nhạc; thành phần dọc = sin(góc) × tốc độ dash.
            p.DashVelY = s * sim.Config.padOrb.dashSpeedFactor * sim.HorizontalSpeed / sim.Config.verticalTimeScale;
            p.VelY = p.DashVelY;
            p.OnGround = false;
            p.RobotBoosting = false;
        }
    }
}
