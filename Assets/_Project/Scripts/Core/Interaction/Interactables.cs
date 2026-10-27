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
                p.Form = _form;
                // Đổi form thì giảm một nửa vận tốc dọc và xóa trạng thái riêng của form cũ.
                p.VelY *= 0.5f;
                p.RobotBoosting = false;
                p.Dashing = false;
                sim.Emit(SimEventType.FormChanged, ref p, obj.SourceIndex);
            }
            sim.ApplyCorridor(ref p, obj.Y, obj.CorridorBottom);
        }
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
            // OpenGD propellPlayer: 16 unit/frame × lực × (mini 0.8); ball/spider × 0.6.
            float v0 = sim.Config.CubeJumpVelocity(p.Mini);
            if (p.Form == FormKind.Ball || p.Form == FormKind.Spider) v0 *= c.padBallFactor;
            if (obj.Reverse)
                sim.Direction = -sim.Direction;
            if (p.Form == FormKind.Wave && _kind != Kind.Blue)
                return; // Wave không nhận lực pad.
            switch (_kind)
            {
                case Kind.Pink: Launch(ref p, c.pinkPad * v0); break;
                case Kind.Yellow: Launch(ref p, c.yellowPad * v0); break;
                case Kind.Red: Launch(ref p, c.redPad * v0); break;
                case Kind.Blue:
                    sim.FlipGravity(ref p);
                    Launch(ref p, -c.bluePad * v0);
                    break;
            }
        }

        internal static void Launch(ref PlayerState p, float localVel)
        {
            p.VelY = localVel * p.Gravity;
            p.OnGround = false;
            p.OnCeiling = false;
            p.RobotBoosting = false;
            p.Dashing = false;
            p.Boosted = true;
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
            float v0 = sim.Config.CubeJumpVelocity(p.Mini);
            // OpenGD ringJump: ball/spider nhận × 0.7 sau cùng (trước bước giảm nửa khi đảo của orb xanh).
            if (p.Form == FormKind.Ball || p.Form == FormKind.Spider) v0 *= c.orbBallFactor;
            if (obj.Reverse)
                sim.Direction = -sim.Direction;
            if (p.Form == FormKind.Wave && _kind != Kind.Blue && _kind != Kind.Green)
                return;
            switch (_kind)
            {
                case Kind.Pink: Pad.Launch(ref p, c.pinkOrb * PinkFactor(p.Form) * v0); break;
                case Kind.Yellow: Pad.Launch(ref p, c.yellowOrb * (p.Form == FormKind.Robot ? 0.9f : 1f) * v0); break;
                case Kind.Red: Pad.Launch(ref p, c.redOrb * RedFactor(p.Form, p.Mini) * v0); break;
                case Kind.Black: Pad.Launch(ref p, -c.blackOrbSpeed * BlackFactor(p.Form)); break;
                case Kind.Blue:
                    sim.FlipGravity(ref p);
                    Pad.Launch(ref p, -c.blueFlip * v0);
                    break;
                case Kind.Green:
                    sim.FlipGravity(ref p);
                    Pad.Launch(ref p, c.greenOrb * (p.Form == FormKind.Ship ? 0.7f : 1f) * v0);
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
                case FormKind.Wave: return 14f / 15f;
                case FormKind.Spider: return 16.5f / 15f;
                default: return 1f;
            }
        }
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
            float a = FormMath.Clamp(obj.DashAngle, -MaxAngle, MaxAngle);
            p.Dashing = true;
            // Tốc độ ngang giữ nguyên để đồng bộ nhạc; thành phần dọc = sin(góc) × tốc độ dash.
            p.DashVelY = (float)Math.Sin(a) * sim.Config.padOrb.dashSpeedFactor * sim.HorizontalSpeed;
            p.VelY = p.DashVelY;
            p.OnGround = false;
            p.RobotBoosting = false;
        }
    }
}
