using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>Cách vẽ một loại object: sprite, màu, kích thước và lệch tâm cục bộ (block).</summary>
    public struct VisualDef
    {
        public Sprite Sprite;
        public Color Color;
        public Vector2 Size;
        public Vector2 Offset;
        public int Order;
        /// <summary>Khối đặc biệt: ẩn khi chơi, chỉ hiện trong editor hoặc khi bật hitbox (GDD 5.4).</summary>
        public bool EditorOnly;
        public float SpinDegPerSec;
        public bool Pulse;
    }

    public static class Palette
    {
        public static readonly Color Green = Hex("#4CFF6A");
        public static readonly Color Pink = Hex("#FF6AD5");
        public static readonly Color Purple = Hex("#B45CFF");
        public static readonly Color Red = Hex("#FF4A3D");
        public static readonly Color Amber = Hex("#FFB300");
        public static readonly Color Yellow = Hex("#FFE14A");
        public static readonly Color Blue = Hex("#3D8BFF");
        public static readonly Color Cyan = Hex("#3DD8FF");
        public static readonly Color Orange = Hex("#FF9A3D");
        public static readonly Color White = Color.white;
        public static readonly Color Black = Hex("#151515");

        public static readonly Color PlayerPrimary = Hex("#7CFF4F");
        public static readonly Color PlayerSecondary = Hex("#46E6FF");

        public static Color Hex(string hex)
            => LevelSerializer.TryParseColor(hex, out float r, out float g, out float b) ? new Color(r, g, b, 1f) : Color.magenta;

        public static Color WithAlpha(this Color c, float a) => new Color(c.r, c.g, c.b, a);
    }

    /// <summary>Bảng tra hình ảnh theo <see cref="ObjectType"/> (phía Presentation của ObjectRegistry).</summary>
    public sealed class ObjectVisuals
    {
        readonly VisualDef[] _defs = new VisualDef[256]; // cùng cỡ với bảng handler của ObjectRegistry: ID tới 255 (trigger nằm ở 200+)

        public ObjectVisuals(SpriteFactory s)
        {
            // Sprite portal đã cao 3 unit, sprite pad đã thấp 0.25 unit: Size chỉ là hệ số nhân.
            var portal = new Vector2(1.2f, 1f);
            Def(ObjectType.Block, s.Block, Color.white, Vector2.one, order: 10);
            Def(ObjectType.Slab, s.Block, Color.white, new Vector2(1f, 0.5f), new Vector2(0f, -0.25f), 10);
            Def(ObjectType.Slope, s.Slope, Color.white, Vector2.one, order: 10);
            Def(ObjectType.SlopeWide, s.Slope, Color.white, new Vector2(2f, 1f), order: 10);
            Def(ObjectType.Spike, s.Spike, Color.white, Vector2.one, order: 11);
            Def(ObjectType.SpikeSmall, s.Spike, Color.white, new Vector2(1f, 0.5f), new Vector2(0f, -0.25f), 11);
            Def(ObjectType.Saw, s.Saw, Color.white, Vector2.one, order: 9);
            _defs[(int)ObjectType.Saw].SpinDegPerSec = -360f;
            Def(ObjectType.FinishLine, s.White, Palette.White.WithAlpha(0.85f), new Vector2(0.25f, 60f), new Vector2(0f, 30f), 5);

            Def(ObjectType.PortalCube, s.Portal, Palette.Green, portal, order: 20);
            Def(ObjectType.PortalShip, s.Portal, Palette.Pink, portal, order: 20);
            Def(ObjectType.PortalBall, s.Portal, Palette.Red, portal, order: 20);
            Def(ObjectType.PortalUfo, s.Portal, Palette.Amber, portal, order: 20);
            Def(ObjectType.PortalWave, s.Portal, Palette.Cyan, portal, order: 20);
            Def(ObjectType.PortalRobot, s.Portal, Palette.White, portal, order: 20);
            Def(ObjectType.PortalSpider, s.Portal, Palette.Purple, portal, order: 20);
            Def(ObjectType.PortalSwing, s.Portal, Palette.Yellow, portal, order: 20);

            Def(ObjectType.PortalGravityNormal, s.Portal, Palette.Blue, portal, order: 20);
            Def(ObjectType.PortalGravityFlip, s.Portal, Palette.Yellow, portal, order: 20);
            Def(ObjectType.PortalGravityToggle, s.Portal, Palette.Green, portal, order: 20);
            Def(ObjectType.PortalSizeMini, s.Portal, Palette.Pink, new Vector2(1f, 0.8f), order: 20);
            Def(ObjectType.PortalSizeNormal, s.Portal, Palette.Green, new Vector2(1f, 0.8f), order: 20);
            Def(ObjectType.PortalMirrorOn, s.Portal, Palette.Orange, portal, order: 20);
            Def(ObjectType.PortalMirrorOff, s.Portal, Palette.Blue, portal, order: 20);
            Def(ObjectType.PortalDualOn, s.Portal, Palette.Orange, portal, order: 20);
            Def(ObjectType.PortalDualOff, s.Portal, Palette.Blue, portal, order: 20);
            Def(ObjectType.PortalTeleportIn, s.Portal, Palette.Blue, portal, order: 20);
            Def(ObjectType.PortalTeleportOut, s.Portal, Palette.Orange, portal, order: 20);

            var speed = new Vector2(1.4f, 1.4f);
            Def(ObjectType.SpeedHalf, s.Arrow, Palette.Yellow, speed, order: 20);
            Def(ObjectType.Speed1x, s.Arrow, Palette.Cyan, speed, order: 20);
            Def(ObjectType.Speed2x, s.Arrow, Palette.Green, speed, order: 20);
            Def(ObjectType.Speed3x, s.Arrow, Palette.Pink, speed, order: 20);
            Def(ObjectType.Speed4x, s.Arrow, Palette.Red, speed, order: 20);

            Def(ObjectType.PortalReverse, s.Portal, Palette.Purple, portal, order: 20);

            var pad = new Vector2(0.9f, 1f);
            var padOffset = new Vector2(0f, -0.375f);
            Def(ObjectType.PadPink, s.Pad, Palette.Pink, pad, padOffset, 15);
            Def(ObjectType.PadYellow, s.Pad, Palette.Yellow, pad, padOffset, 15);
            Def(ObjectType.PadRed, s.Pad, Palette.Red, pad, padOffset, 15);
            Def(ObjectType.PadBlue, s.Pad, Palette.Cyan, pad, padOffset, 15);
            Def(ObjectType.PadSpider, s.Pad, Palette.Purple, pad, padOffset, 15);

            var orb = new Vector2(0.85f, 0.85f);
            Orb(ObjectType.OrbPink, s.Circle, Palette.Pink, orb);
            Orb(ObjectType.OrbYellow, s.Circle, Palette.Yellow, orb);
            Orb(ObjectType.OrbRed, s.Circle, Palette.Red, orb);
            Orb(ObjectType.OrbBlue, s.Circle, Palette.Cyan, orb);
            Orb(ObjectType.OrbGreen, s.Circle, Palette.Green, orb);
            Orb(ObjectType.OrbBlack, s.Circle, Palette.Black, orb);
            Orb(ObjectType.OrbSpider, s.Circle, Palette.Purple, orb);
            Orb(ObjectType.OrbToggle, s.Circle, Palette.White, orb);
            Orb(ObjectType.OrbTeleport, s.Circle, Palette.Orange, orb);
            Orb(ObjectType.OrbDashGreen, s.Arrow, Palette.Green, Vector2.one);
            Orb(ObjectType.OrbDashPink, s.Arrow, Palette.Pink, Vector2.one);

            Zone(ObjectType.BlockD, s, Palette.Cyan);
            Zone(ObjectType.BlockJ, s, Palette.Yellow);
            Zone(ObjectType.BlockS, s, Palette.Orange);
            Zone(ObjectType.BlockH, s, Palette.Green);
            Zone(ObjectType.BlockF, s, Palette.Purple);

            // Trigger: chỉ hiện khi bật hitbox, như khối đặc biệt.
            Zone(ObjectType.TriggerMove, s, Palette.Cyan);
            Zone(ObjectType.TriggerToggle, s, Palette.Red);
            Zone(ObjectType.TriggerColor, s, Palette.Pink);
            Zone(ObjectType.TriggerAlpha, s, Palette.White);
            Zone(ObjectType.TriggerPulse, s, Palette.Yellow);
            Zone(ObjectType.TriggerSpawn, s, Palette.Green);
            Zone(ObjectType.TriggerCamera, s, Palette.Orange);
            Zone(ObjectType.TriggerStop, s, Palette.Red);
            Zone(ObjectType.TriggerTouch, s, Palette.Green);
            Zone(ObjectType.TriggerCollision, s, Palette.Purple);
            Zone(ObjectType.TriggerRotate, s, Palette.Blue);
            Zone(ObjectType.TriggerScale, s, Palette.Pink);
            Zone(ObjectType.TriggerFollow, s, Palette.Cyan);
            Zone(ObjectType.TriggerShake, s, Palette.Orange);
            Zone(ObjectType.TriggerCameraOffset, s, Palette.Orange);
            Zone(ObjectType.TriggerCameraStatic, s, Palette.Orange);
            Zone(ObjectType.TriggerCameraFollow, s, Palette.Orange);
            Zone(ObjectType.TriggerEnd, s, Palette.Green);
            Zone(ObjectType.TriggerPlayerVisible, s, Palette.White);
            Zone(ObjectType.TriggerPlayerTrail, s, Palette.Cyan);
            Zone(ObjectType.TriggerReverse, s, Palette.Purple);
            Zone(ObjectType.TriggerTeleport, s, Palette.Blue);
            Zone(ObjectType.TriggerPlayerControl, s, Palette.Red);
            Zone(ObjectType.TriggerGravity, s, Palette.Blue);
            Zone(ObjectType.TriggerTimeWarp, s, Palette.Amber);
            Zone(ObjectType.TriggerFollowPlayerY, s, Palette.Cyan);
            Zone(ObjectType.TriggerItemEdit, s, Palette.Yellow);
            Zone(ObjectType.TriggerItemCompare, s, Palette.Yellow);
            Zone(ObjectType.TriggerItemPersistent, s, Palette.Amber);
            Zone(ObjectType.TriggerResetGroup, s, Palette.Red);
            Zone(ObjectType.TriggerCount, s, Palette.Yellow);
            Zone(ObjectType.TriggerOnDeath, s, Palette.Red);
            Zone(ObjectType.TriggerRandom, s, Palette.Purple);
            Zone(ObjectType.TriggerTime, s, Palette.Amber);
            Zone(ObjectType.TriggerTimeEvent, s, Palette.Amber);
            Zone(ObjectType.TriggerTimeControl, s, Palette.Amber);
            Zone(ObjectType.TriggerSequence, s, Palette.Purple);
            Zone(ObjectType.TriggerAdvancedRandom, s, Palette.Purple);
            Zone(ObjectType.TriggerAreaMove, s, Palette.Cyan);
            Zone(ObjectType.TriggerAreaRotate, s, Palette.Blue);
            Zone(ObjectType.TriggerAdvancedFollow, s, Palette.Cyan);
            Zone(ObjectType.TriggerKeyframe, s, Palette.Pink);
            Zone(ObjectType.CollisionBlock, s, Palette.Blue);
            Zone(ObjectType.ForceBlock, s, Palette.Cyan);
            Zone(ObjectType.ForceCircle, s, Palette.Cyan);
            Zone(ObjectType.ToggleBlock, s, Palette.Green);

            // Khối chức năng nhìn thấy khi chơi: khối vỡ (tô cam, mờ), khối sát thương (đỏ).
            Def(ObjectType.BreakableBlock, s.Block, Palette.Orange.WithAlpha(0.85f), Vector2.one, order: 10);
            Def(ObjectType.DamageBlock, s.White, Palette.Red, Vector2.one, order: 11);
            Def(ObjectType.DamageCircle, s.Circle, Palette.Red, Vector2.one, order: 11);

            // Xu: bí mật vàng, người dùng bạc. Nhặt rồi thì mờ đi (xem LevelView.AnimateOne).
            var coin = new Vector2(0.8f, 0.8f);
            Orb(ObjectType.Coin, s.Circle, Palette.Yellow, coin);
            Orb(ObjectType.CoinUser, s.Circle, Palette.White, coin);
            Orb(ObjectType.ItemPickup, s.Circle, Palette.Cyan, coin);

            // Trang trí: sprite trắng, tô theo tham số "color"; thứ tự vẽ theo tham số "z" (DecoOrder).
            int deco = DecoOrder(ObjectRegistry.DefaultDecoLayer);
            Def(ObjectType.DecoSquare, s.White, Color.white, Vector2.one, order: deco);
            Def(ObjectType.DecoBlock, s.Block, Color.white, Vector2.one, order: deco);
            Def(ObjectType.DecoCircle, s.Circle, Color.white, Vector2.one, order: deco);
            Def(ObjectType.DecoRing, s.Ring, Color.white, Vector2.one, order: deco);
            Def(ObjectType.DecoTriangle, s.Spike, Color.white, Vector2.one, order: deco);
            Def(ObjectType.DecoSlope, s.Slope, Color.white, Vector2.one, order: deco);
            Def(ObjectType.DecoGlow, s.Glow, Color.white.WithAlpha(0.8f), new Vector2(1.5f, 1.5f), order: deco);
            Def(ObjectType.DecoArrow, s.Arrow, Color.white, Vector2.one, order: deco);
            Def(ObjectType.DecoGear, s.Saw, Color.white, Vector2.one, order: deco);
            _defs[(int)ObjectType.DecoGear].SpinDegPerSec = -180f;
            Def(ObjectType.DecoLine, s.White, Color.white, new Vector2(1f, 0.12f), order: deco);

            // Trang trí kiểu GD: mỗi loại một sprite riêng (Tools/DrawSprites.ps1), vẽ đúng tỉ lệ nên Size = (rộng, rộng):
            // cao thật = rộng * (cao png / rộng png). Tham số "scale" nhân thêm lên trên.
            Def(ObjectType.DecoSlab, s.DecoSlab, Color.white, new Vector2(1f, 1f), order: deco);
            Def(ObjectType.DecoSlopeWide, s.DecoSlopeWide, Color.white, new Vector2(2f, 2f), order: deco);
            Def(ObjectType.DecoSlopeSmall, s.DecoSlopeSmall, Color.white, new Vector2(0.5f, 0.5f), order: deco);
            Def(ObjectType.DecoPillar, s.DecoPillar, Color.white, new Vector2(0.5f, 0.5f), order: deco);
            Def(ObjectType.DecoPillarTall, s.DecoPillarTall, Color.white, new Vector2(0.5f, 0.5f), order: deco);
            Def(ObjectType.DecoBar, s.DecoBar, Color.white, new Vector2(3f, 3f), order: deco);
            Def(ObjectType.DecoBeam, s.DecoBeam, Color.white, new Vector2(2f, 2f), order: deco);
            Def(ObjectType.DecoChain, s.DecoChain, Color.white, new Vector2(0.35f, 0.35f), order: deco);
            Def(ObjectType.DecoSpikeTiny, s.DecoSpikeTiny, Color.white, new Vector2(0.4f, 0.4f), order: deco);
            Def(ObjectType.DecoSpikeLow, s.DecoSpikeLow, Color.white, new Vector2(1f, 1f), order: deco);
            Def(ObjectType.DecoSpikeTall, s.DecoSpikeTall, Color.white, new Vector2(0.6f, 0.6f), order: deco);
            Def(ObjectType.DecoDot, s.DecoDot, Color.white, new Vector2(0.25f, 0.25f), order: deco);
            Def(ObjectType.DecoCircleBig, s.DecoCircleBig, Color.white, new Vector2(2f, 2f), order: deco);
            Def(ObjectType.DecoRingBig, s.DecoRingBig, Color.white, new Vector2(2f, 2f), order: deco);
            Def(ObjectType.DecoHalo, s.DecoHalo, Color.white, new Vector2(3f, 3f), order: deco);
            Def(ObjectType.DecoGlowSmall, s.DecoGlowSmall, Color.white, new Vector2(0.6f, 0.6f), order: deco);
            Def(ObjectType.DecoGearBig, s.DecoGearBig, Color.white, new Vector2(2f, 2f), order: deco);
            _defs[(int)ObjectType.DecoGearBig].SpinDegPerSec = -90f;
            Def(ObjectType.DecoGearSmall, s.DecoGearSmall, Color.white, new Vector2(0.5f, 0.5f), order: deco);
            _defs[(int)ObjectType.DecoGearSmall].SpinDegPerSec = 240f;
            Def(ObjectType.DecoBlockBig, s.DecoBlockBig, Color.white, new Vector2(2f, 2f), order: deco);
            Def(ObjectType.DecoBlockMini, s.DecoBlockMini, Color.white, new Vector2(0.5f, 0.5f), order: deco);
            Def(ObjectType.DecoSquareBig, s.DecoSquareBig, Color.white, new Vector2(2f, 2f), order: deco);
            Def(ObjectType.DecoArrowLong, s.DecoArrowLong, Color.white, new Vector2(1.5f, 1.5f), order: deco);
            Def(ObjectType.DecoTriangleBig, s.DecoTriangleBig, Color.white, new Vector2(2f, 2f), order: deco);
        }

        /// <summary>
        /// Thứ tự vẽ của lớp trang trí: B4..B1 sau mọi object (khối 9..11), T1 ngay trước khối/gai,
        /// T2, T3 trước portal và orb nhưng vẫn sau mặt đất (35) và player (40+) để không che lối chơi.
        /// </summary>
        public static int DecoOrder(string layer)
        {
            switch (layer)
            {
                case "B4": return 0;
                case "B3": return 1;
                case "B2": return 2;
                case "T1": return 12;
                case "T2": return 32;
                case "T3": return 34;
                default: return 3; // B1
            }
        }

        VisualDef Def(ObjectType t, Sprite sprite, Color c, Vector2 size, Vector2 offset = default, int order = 10)
        {
            var d = new VisualDef { Sprite = sprite, Color = c, Size = size, Offset = offset, Order = order };
            _defs[(int)t] = d;
            return d;
        }

        void Orb(ObjectType t, Sprite sprite, Color c, Vector2 size)
        {
            Def(t, sprite, c, size, order: 18);
            _defs[(int)t].Pulse = true;
        }

        void Zone(ObjectType t, SpriteFactory s, Color c)
        {
            Def(t, s.Block, c.WithAlpha(0.45f), Vector2.one, order: 30);
            _defs[(int)t].EditorOnly = true;
        }

        public ref readonly VisualDef Get(ObjectType t) => ref _defs[(int)t];

        public bool Has(ObjectType t) => (int)t >= 0 && (int)t < _defs.Length && _defs[(int)t].Sprite != null;
    }
}
