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
    /// Bảng tra loại object → vai trò, hitbox (TECH_PLAN 5). Thêm object mới: thêm giá trị enum rồi khai báo ở đây.
    /// </summary>
    public static class ObjectRegistry
    {
        public static ObjectCategory CategoryOf(ObjectType t)
        {
            switch (t)
            {
                case ObjectType.Block:
                case ObjectType.Slab:
                    return ObjectCategory.Solid;
                case ObjectType.Slope:
                case ObjectType.SlopeWide:
                    return ObjectCategory.Slope;
                case ObjectType.Spike:
                case ObjectType.SpikeSmall:
                case ObjectType.Saw:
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
                    return ObjectCategory.Script;
                case ObjectType.None:
                case ObjectType.PortalTeleportOut: // chỉ là điểm đến của teleport
                    return ObjectCategory.None;
                default:
                    return ObjectCategory.Trigger;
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

        public static bool IsPortal(ObjectType t) => (int)t >= 10 && (int)t <= 35;
        public static bool IsPad(ObjectType t) => (int)t >= 40 && (int)t <= 43;
        public static bool IsOrb(ObjectType t) => (int)t >= 50 && (int)t <= 57;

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
            }
            if (IsPortal(t)) return LocalHitbox.Box(0f, 0f, h.portalWidth, h.portalHeight);
            if (IsPad(t)) return LocalHitbox.Box(0f, -0.5f + h.padHeight * 0.5f, h.padWidth, h.padHeight);
            if (IsOrb(t)) return LocalHitbox.Box(0f, 0f, h.orbSize, h.orbSize);
            return LocalHitbox.Box(0f, 0f, 1f, 1f);
        }
    }
}
