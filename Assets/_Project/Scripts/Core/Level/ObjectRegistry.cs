namespace DashClone.Core
{
    /// <summary>Hitbox cục bộ của một loại object (tâm lệch và nửa kích thước, trước scale/xoay).</summary>
    public struct LocalHitbox
    {
        public float OffsetX;
        public float OffsetY;
        public float HalfW;
        public float HalfH;
        public bool IsCircle;
        public float Radius;

        public static LocalHitbox Box(float ox, float oy, float w, float h)
            => new LocalHitbox { OffsetX = ox, OffsetY = oy, HalfW = w * 0.5f, HalfH = h * 0.5f };

        public static LocalHitbox Circle(float r)
            => new LocalHitbox { IsCircle = true, Radius = r };
    }

    /// <summary>
    /// Bảng tra loại object → vai trò, hitbox, hành vi tương tác (TECH_PLAN 5).
    /// Thêm object mới: thêm giá trị enum, khai báo ở đây và đăng ký <see cref="IInteractable"/> nếu cần.
    /// </summary>
    public static class ObjectRegistry
    {
        public static ObjectCategory CategoryOf(ObjectType t)
        {
            switch (t)
            {
                case ObjectType.Block:
                case ObjectType.Slab:
                case ObjectType.BreakableBlock:
                    return ObjectCategory.Solid;
                case ObjectType.Slope:
                case ObjectType.SlopeWide:
                    return ObjectCategory.Slope;
                case ObjectType.Spike:
                case ObjectType.SpikeSmall:
                case ObjectType.Saw:
                case ObjectType.DamageBlock:
                case ObjectType.DamageCircle:
                    return ObjectCategory.Hazard;
                case ObjectType.FinishLine:
                    return ObjectCategory.Finish;
                case ObjectType.BlockD:
                case ObjectType.BlockJ:
                case ObjectType.BlockS:
                case ObjectType.BlockH:
                case ObjectType.BlockF:
                    return ObjectCategory.Zone;
                case ObjectType.TriggerMove:
                case ObjectType.TriggerToggle:
                case ObjectType.TriggerColor:
                case ObjectType.TriggerAlpha:
                case ObjectType.TriggerPulse:
                case ObjectType.TriggerSpawn:
                case ObjectType.TriggerCamera:
                case ObjectType.TriggerStop:
                case ObjectType.TriggerTouch:
                case ObjectType.TriggerCollision:
                case ObjectType.TriggerRotate:
                case ObjectType.TriggerScale:
                case ObjectType.TriggerFollow:
                case ObjectType.TriggerShake:
                case ObjectType.TriggerCameraOffset:
                case ObjectType.TriggerCameraStatic:
                case ObjectType.TriggerCameraFollow:
                case ObjectType.TriggerEnd:
                case ObjectType.TriggerPlayerVisible:
                case ObjectType.TriggerPlayerTrail:
                case ObjectType.TriggerReverse:
                case ObjectType.TriggerTeleport:
                case ObjectType.TriggerPlayerControl:
                case ObjectType.TriggerGravity:
                case ObjectType.TriggerTimeWarp:
                case ObjectType.TriggerFollowPlayerY:
                case ObjectType.TriggerItemEdit:
                case ObjectType.TriggerItemCompare:
                case ObjectType.TriggerItemPersistent:
                case ObjectType.TriggerResetGroup:
                case ObjectType.TriggerCount:
                case ObjectType.TriggerOnDeath:
                case ObjectType.TriggerRandom:
                case ObjectType.TriggerTime:
                case ObjectType.TriggerTimeEvent:
                case ObjectType.TriggerTimeControl:
                case ObjectType.TriggerSequence:
                case ObjectType.TriggerAdvancedRandom:
                case ObjectType.TriggerAreaMove:
                case ObjectType.TriggerAreaRotate:
                case ObjectType.TriggerAdvancedFollow:
                case ObjectType.TriggerKeyframe:
                    return ObjectCategory.Script;
                case ObjectType.CollisionBlock: // chỉ GameSimulation đọc để báo va chạm, không vào lưới
                case ObjectType.None:
                case ObjectType.PortalTeleportOut: // chỉ là điểm đến của teleport
                    return ObjectCategory.None;
                default:
                    return IsDecoration(t) ? ObjectCategory.None : ObjectCategory.Trigger;
            }
        }

        public static ZoneFlags ZoneOf(ObjectType t)
        {
            switch (t)
            {
                case ObjectType.BlockD: return ZoneFlags.D;
                case ObjectType.BlockJ: return ZoneFlags.J;
                case ObjectType.BlockS: return ZoneFlags.S;
                case ObjectType.BlockH: return ZoneFlags.H;
                case ObjectType.BlockF: return ZoneFlags.F;
                default: return ZoneFlags.None;
            }
        }

        public static bool IsPortal(ObjectType t) => (int)t >= 10 && (int)t <= 36;
        /// <summary>Portal đổi form (cube … swing).</summary>
        public static bool IsFormPortal(ObjectType t) => (int)t >= 10 && (int)t <= 17;
        /// <summary>Object có tùy chọn Free Mode: portal form và Dual bật (GD: Free Fly Mode).</summary>
        public static bool HasFreeMode(ObjectType t) => IsFormPortal(t) || t == ObjectType.PortalDualOn;
        /// <summary>Khối lực: tác dụng mỗi tick khi đang chạm (luôn Multi).</summary>
        public static bool IsForceField(ObjectType t) => t == ObjectType.ForceBlock || t == ObjectType.ForceCircle;
        public static bool IsPad(ObjectType t) => (int)t >= 40 && (int)t <= 49;
        public static bool IsOrb(ObjectType t) => ((int)t >= 50 && (int)t <= 59) || t == ObjectType.OrbTeleport;
        /// <summary>Object có thể đảo trọng lực khi chạm (dùng cho <see cref="PlayerState.GravityLock"/>).</summary>
        public static bool FlipsGravity(ObjectType t)
        {
            switch (t)
            {
                case ObjectType.PadBlue:
                case ObjectType.OrbBlue:
                case ObjectType.OrbGreen:
                case ObjectType.PortalGravityNormal:
                case ObjectType.PortalGravityFlip:
                case ObjectType.PortalGravityToggle:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Trigger chạy theo vị trí x: nhóm 70..76 cũ và dải 200..249 dành cho trigger mới.</summary>
        public static bool IsScriptTrigger(ObjectType t)
            => ((int)t >= 70 && (int)t <= 76) || ((int)t >= 200 && (int)t <= 249);
        /// <summary>Object trang trí (90..99 và 110..139): chỉ vẽ, không va chạm.</summary>
        public static bool IsDecoration(ObjectType t)
        {
            int i = (int)t;
            return (i >= 90 && i <= 99) || (i >= 110 && i <= 139);
        }

        /// <summary>Lớp vẽ của trang trí (tham số "z"), cùng tên với lớp Z của Geometry Dash. B = sau khối, T = trước khối.</summary>
        public static readonly string[] DecoLayers = { "B4", "B3", "B2", "B1", "T1", "T2", "T3" };
        public const string DefaultDecoLayer = "B1";

        public static LocalHitbox HitboxOf(ObjectType t, HitboxConfig h)
        {
            switch (t)
            {
                case ObjectType.Block: return LocalHitbox.Box(0f, 0f, 1f, 1f);
                case ObjectType.Slab: return LocalHitbox.Box(0f, -0.25f, 1f, 0.5f);
                case ObjectType.Slope: return LocalHitbox.Box(0f, 0f, 1f, 1f);
                case ObjectType.SlopeWide: return LocalHitbox.Box(0f, 0f, 2f, 1f);
                case ObjectType.Spike: return LocalHitbox.Box(0f, -0.5f + h.spikeHeight * 0.5f, h.spikeWidth, h.spikeHeight);
                case ObjectType.SpikeSmall: return LocalHitbox.Box(0f, -0.5f + h.smallSpikeHeight * 0.5f, h.smallSpikeWidth, h.smallSpikeHeight);
                case ObjectType.Saw: return LocalHitbox.Circle(0.5f * h.sawRadiusRatio);
                case ObjectType.FinishLine: return LocalHitbox.Box(0f, 0f, 1f, 1000f);
                case ObjectType.Coin:
                case ObjectType.CoinUser:
                case ObjectType.ItemPickup:
                case ObjectType.ForceCircle:
                case ObjectType.DamageCircle: return LocalHitbox.Circle(0.5f);
            }
            if (IsPortal(t)) return PortalHitbox(t);
            if (IsPad(t)) return LocalHitbox.Box(0f, -0.5f + h.padHeight * 0.5f, h.padWidth, h.padHeight);
            if (IsOrb(t)) return LocalHitbox.Box(0f, 0f, h.orbSize, h.orbSize);
            return LocalHitbox.Box(0f, 0f, 1f, 1f);
        }

        const float GdUnit = 30f;

        /// <summary>
        /// Hitbox portal theo bảng của Geometry Dash (đơn vị GD, 30 = 1 block; Open-GD LongData _pHitboxes, gd-sim).
        /// Mỗi loại một cỡ để thời điểm chạm portal khớp game gốc: portal tốc độ thấp và rộng dần theo tốc độ
        /// (3x rộng 65 nên chạm sớm hơn), portal trọng lực hẹp hơn portal form.
        /// </summary>
        static LocalHitbox PortalHitbox(ObjectType t)
        {
            float w, h;
            switch (t)
            {
                case ObjectType.PortalGravityNormal:
                case ObjectType.PortalGravityFlip:
                case ObjectType.PortalGravityToggle: w = 25f; h = 75f; break;
                case ObjectType.PortalSizeMini:
                case ObjectType.PortalSizeNormal: w = 31f; h = 90f; break;
                case ObjectType.PortalMirrorOn:
                case ObjectType.PortalMirrorOff: w = 44f; h = 92f; break;
                case ObjectType.PortalDualOn:
                case ObjectType.PortalDualOff: w = 41f; h = 91f; break;
                case ObjectType.PortalTeleportIn:
                case ObjectType.PortalTeleportOut: w = 25f; h = 90f; break;
                case ObjectType.SpeedHalf: w = 35f; h = 44f; break;
                case ObjectType.Speed1x: w = 33f; h = 56f; break;
                case ObjectType.Speed2x: w = 51f; h = 56f; break;
                case ObjectType.Speed3x: w = 65f; h = 56f; break;
                case ObjectType.Speed4x: w = 69f; h = 56f; break;
                default: w = 34f; h = 86f; break; // portal form (cube, ship, ...) và portal đảo chiều
            }
            return LocalHitbox.Box(0f, 0f, w / GdUnit, h / GdUnit);
        }

        static readonly IInteractable[] Handlers = BuildHandlers();

        public static IInteractable HandlerOf(ObjectType t)
        {
            int i = (int)t;
            return i >= 0 && i < Handlers.Length ? Handlers[i] : null;
        }

        static IInteractable[] BuildHandlers()
        {
            var a = new IInteractable[256];
            a[(int)ObjectType.PortalCube] = new FormPortal(FormKind.Cube);
            a[(int)ObjectType.PortalShip] = new FormPortal(FormKind.Ship);
            a[(int)ObjectType.PortalBall] = new FormPortal(FormKind.Ball);
            a[(int)ObjectType.PortalUfo] = new FormPortal(FormKind.Ufo);
            a[(int)ObjectType.PortalWave] = new FormPortal(FormKind.Wave);
            a[(int)ObjectType.PortalRobot] = new FormPortal(FormKind.Robot);
            a[(int)ObjectType.PortalSpider] = new FormPortal(FormKind.Spider);
            a[(int)ObjectType.PortalSwing] = new FormPortal(FormKind.Swing);

            a[(int)ObjectType.PortalGravityNormal] = new GravityPortal(GravityPortal.Mode.Normal);
            a[(int)ObjectType.PortalGravityFlip] = new GravityPortal(GravityPortal.Mode.Flip);
            a[(int)ObjectType.PortalGravityToggle] = new GravityPortal(GravityPortal.Mode.Toggle);
            a[(int)ObjectType.PortalSizeMini] = new SizePortal(true);
            a[(int)ObjectType.PortalSizeNormal] = new SizePortal(false);
            a[(int)ObjectType.PortalMirrorOn] = new MirrorPortal(true);
            a[(int)ObjectType.PortalMirrorOff] = new MirrorPortal(false);
            a[(int)ObjectType.PortalDualOn] = new DualPortal(true);
            a[(int)ObjectType.PortalDualOff] = new DualPortal(false);
            a[(int)ObjectType.PortalTeleportIn] = new TeleportPortal();

            a[(int)ObjectType.SpeedHalf] = new SpeedPortal(0);
            a[(int)ObjectType.Speed1x] = new SpeedPortal(1);
            a[(int)ObjectType.Speed2x] = new SpeedPortal(2);
            a[(int)ObjectType.Speed3x] = new SpeedPortal(3);
            a[(int)ObjectType.Speed4x] = new SpeedPortal(4);
            a[(int)ObjectType.PortalReverse] = new ReversePortal();

            a[(int)ObjectType.PadPink] = new Pad(Pad.Kind.Pink);
            a[(int)ObjectType.PadYellow] = new Pad(Pad.Kind.Yellow);
            a[(int)ObjectType.PadRed] = new Pad(Pad.Kind.Red);
            a[(int)ObjectType.PadBlue] = new Pad(Pad.Kind.Blue);
            a[(int)ObjectType.PadSpider] = new SpiderTrigger(false);

            a[(int)ObjectType.OrbPink] = new Orb(Orb.Kind.Pink);
            a[(int)ObjectType.OrbYellow] = new Orb(Orb.Kind.Yellow);
            a[(int)ObjectType.OrbRed] = new Orb(Orb.Kind.Red);
            a[(int)ObjectType.OrbBlue] = new Orb(Orb.Kind.Blue);
            a[(int)ObjectType.OrbGreen] = new Orb(Orb.Kind.Green);
            a[(int)ObjectType.OrbBlack] = new Orb(Orb.Kind.Black);
            a[(int)ObjectType.OrbDashGreen] = new DashOrb(false);
            a[(int)ObjectType.OrbDashPink] = new DashOrb(true);
            a[(int)ObjectType.OrbSpider] = new SpiderTrigger(true);
            a[(int)ObjectType.OrbToggle] = new ToggleOrb();
            a[(int)ObjectType.OrbTeleport] = new TeleportOrb();

            a[(int)ObjectType.ForceBlock] = new ForceField();
            a[(int)ObjectType.ForceCircle] = new ForceField();
            a[(int)ObjectType.ToggleBlock] = new TouchToggle();

            a[(int)ObjectType.Coin] = new CoinPickup();
            a[(int)ObjectType.CoinUser] = new CoinPickup();
            a[(int)ObjectType.ItemPickup] = new ItemPickup();
            return a;
        }
    }
}
