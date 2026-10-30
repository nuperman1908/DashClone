using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>Nhóm object của palette, cùng thứ tự với cửa sổ Level Editor (FDD 6.1).</summary>
    public static class EditorPalette
    {
        public sealed class Group
        {
            public string Name;
            /// <summary>Nhãn ngắn cho tab của palette (vừa một nút ~84 px).</summary>
            public string Tab;
            public ObjectType[] Types;
        }

        public static readonly Group[] Groups =
        {
            new Group { Name = "Khối và hazard", Tab = "Khối", Types = new[] { ObjectType.Block, ObjectType.Slab, ObjectType.Slope, ObjectType.SlopeWide,
                ObjectType.Spike, ObjectType.SpikeSmall, ObjectType.Saw, ObjectType.FinishLine } },
            new Group { Name = "Portal form", Tab = "Form", Types = new[] { ObjectType.PortalCube, ObjectType.PortalShip, ObjectType.PortalBall, ObjectType.PortalUfo,
                ObjectType.PortalWave, ObjectType.PortalRobot, ObjectType.PortalSpider, ObjectType.PortalSwing } },
            new Group { Name = "Portal trạng thái", Tab = "Trạng thái", Types = new[] { ObjectType.PortalGravityNormal, ObjectType.PortalGravityFlip, ObjectType.PortalGravityToggle,
                ObjectType.PortalSizeMini, ObjectType.PortalSizeNormal, ObjectType.PortalMirrorOn, ObjectType.PortalMirrorOff,
                ObjectType.PortalDualOn, ObjectType.PortalDualOff, ObjectType.PortalTeleportIn, ObjectType.PortalTeleportOut } },
            new Group { Name = "Tốc độ", Tab = "Tốc độ", Types = new[] { ObjectType.SpeedHalf, ObjectType.Speed1x, ObjectType.Speed2x, ObjectType.Speed3x, ObjectType.Speed4x, ObjectType.PortalReverse } },
            new Group { Name = "Pad và orb", Tab = "Pad/Orb", Types = new[] { ObjectType.PadPink, ObjectType.PadYellow, ObjectType.PadRed, ObjectType.PadBlue,
                ObjectType.OrbPink, ObjectType.OrbYellow, ObjectType.OrbRed, ObjectType.OrbBlue, ObjectType.OrbGreen, ObjectType.OrbBlack,
                ObjectType.OrbDashGreen, ObjectType.OrbDashPink, ObjectType.PadSpider, ObjectType.OrbSpider, ObjectType.OrbToggle, ObjectType.OrbTeleport } },
            new Group { Name = "Khối đặc biệt (ẩn khi chơi)", Tab = "Đặc biệt", Types = new[] { ObjectType.BlockD, ObjectType.BlockJ, ObjectType.BlockS, ObjectType.BlockH, ObjectType.BlockF, ObjectType.CollisionBlock } },
            new Group { Name = "Khối chức năng", Tab = "Chức năng", Types = new[] { ObjectType.BreakableBlock, ObjectType.DamageBlock, ObjectType.DamageCircle,
                ObjectType.ForceBlock, ObjectType.ForceCircle, ObjectType.ToggleBlock } },
            new Group { Name = "Xu", Tab = "Xu/Item", Types = new[] { ObjectType.Coin, ObjectType.CoinUser, ObjectType.ItemPickup } },
            new Group { Name = "Trigger chuyển động (ẩn khi chơi)", Tab = "Vận động", Types = new[] { ObjectType.TriggerMove, ObjectType.TriggerRotate,
                ObjectType.TriggerScale, ObjectType.TriggerFollow, ObjectType.TriggerFollowPlayerY, ObjectType.TriggerStop,
                ObjectType.TriggerAreaMove, ObjectType.TriggerAreaRotate, ObjectType.TriggerAdvancedFollow, ObjectType.TriggerKeyframe } },
            new Group { Name = "Trigger hiệu ứng (ẩn khi chơi)", Tab = "Hiệu ứng", Types = new[] { ObjectType.TriggerColor, ObjectType.TriggerAlpha,
                ObjectType.TriggerPulse, ObjectType.TriggerCamera, ObjectType.TriggerShake,
                ObjectType.TriggerCameraOffset, ObjectType.TriggerCameraStatic, ObjectType.TriggerCameraFollow } },
            new Group { Name = "Trigger logic (ẩn khi chơi)", Tab = "Logic", Types = new[] { ObjectType.TriggerToggle, ObjectType.TriggerSpawn,
                ObjectType.TriggerTouch, ObjectType.TriggerCollision, ObjectType.TriggerCount, ObjectType.TriggerOnDeath, ObjectType.TriggerRandom,
                ObjectType.TriggerTime, ObjectType.TriggerTimeEvent, ObjectType.TriggerTimeControl, ObjectType.TriggerSequence, ObjectType.TriggerAdvancedRandom,
                ObjectType.TriggerEnd, ObjectType.TriggerReverse, ObjectType.TriggerTeleport,
                ObjectType.TriggerPlayerVisible, ObjectType.TriggerPlayerTrail,
                ObjectType.TriggerPlayerControl, ObjectType.TriggerGravity, ObjectType.TriggerTimeWarp,
                ObjectType.TriggerItemEdit, ObjectType.TriggerItemCompare, ObjectType.TriggerItemPersistent, ObjectType.TriggerResetGroup } },
            new Group { Name = "Trang trí", Tab = "Trang trí", Types = new[] { ObjectType.DecoSquare, ObjectType.DecoBlock, ObjectType.DecoCircle, ObjectType.DecoRing,
                ObjectType.DecoTriangle, ObjectType.DecoSlope, ObjectType.DecoGlow, ObjectType.DecoArrow, ObjectType.DecoGear, ObjectType.DecoLine } },
            new Group { Name = "Trang trí – khối", Tab = "Deco khối", Types = new[] { ObjectType.DecoSlab, ObjectType.DecoBlockBig, ObjectType.DecoBlockMini,
                ObjectType.DecoSquareBig, ObjectType.DecoPillar, ObjectType.DecoPillarTall, ObjectType.DecoSlopeWide, ObjectType.DecoSlopeSmall, ObjectType.DecoTriangleBig } },
            new Group { Name = "Trang trí – nét", Tab = "Deco nét", Types = new[] { ObjectType.DecoBar, ObjectType.DecoBeam, ObjectType.DecoChain,
                ObjectType.DecoSpikeTiny, ObjectType.DecoSpikeLow, ObjectType.DecoSpikeTall, ObjectType.DecoArrowLong } },
            new Group { Name = "Trang trí – tròn và sáng", Tab = "Deco tròn", Types = new[] { ObjectType.DecoDot, ObjectType.DecoCircleBig, ObjectType.DecoRingBig,
                ObjectType.DecoHalo, ObjectType.DecoGlowSmall, ObjectType.DecoGearBig, ObjectType.DecoGearSmall } },
        };

        static ObjectType[] _all;

        /// <summary>Mọi loại trong palette theo thứ tự hiển thị.</summary>
        public static IReadOnlyList<ObjectType> All
        {
            get
            {
                if (_all != null) return _all;
                var list = new List<ObjectType>();
                foreach (var g in Groups) list.AddRange(g.Types);
                return _all = list.ToArray();
            }
        }

        /// <summary>Tên hiển thị tiếng Việt của loại object (palette, inspector, danh sách lỗi).</summary>
        public static string DisplayName(ObjectType t)
        {
            switch (t)
            {
                case ObjectType.Block: return "Khối";
                case ObjectType.Slab: return "Tấm mỏng";
                case ObjectType.Slope: return "Dốc 1×1";
                case ObjectType.SlopeWide: return "Dốc 2×1";
                case ObjectType.Spike: return "Gai";
                case ObjectType.SpikeSmall: return "Gai nhỏ";
                case ObjectType.Saw: return "Cưa";
                case ObjectType.FinishLine: return "Cột kết thúc";
                case ObjectType.PortalCube: return "Cổng Cube";
                case ObjectType.PortalShip: return "Cổng Ship";
                case ObjectType.PortalBall: return "Cổng Ball";
                case ObjectType.PortalUfo: return "Cổng UFO";
                case ObjectType.PortalWave: return "Cổng Wave";
                case ObjectType.PortalRobot: return "Cổng Robot";
                case ObjectType.PortalSpider: return "Cổng Spider";
                case ObjectType.PortalSwing: return "Cổng Swing";
                case ObjectType.PortalGravityNormal: return "Trọng lực thường";
                case ObjectType.PortalGravityFlip: return "Trọng lực đảo";
                case ObjectType.PortalGravityToggle: return "Đổi trọng lực";
                case ObjectType.PortalSizeMini: return "Thu nhỏ";
                case ObjectType.PortalSizeNormal: return "Cỡ thường";
                case ObjectType.PortalMirrorOn: return "Gương bật";
                case ObjectType.PortalMirrorOff: return "Gương tắt";
                case ObjectType.PortalDualOn: return "Đôi bật";
                case ObjectType.PortalDualOff: return "Đôi tắt";
                case ObjectType.PortalTeleportIn: return "Dịch chuyển (vào)";
                case ObjectType.PortalTeleportOut: return "Dịch chuyển (ra)";
                case ObjectType.SpeedHalf: return "Tốc độ 0.5×";
                case ObjectType.Speed1x: return "Tốc độ 1×";
                case ObjectType.Speed2x: return "Tốc độ 2×";
                case ObjectType.Speed3x: return "Tốc độ 3×";
                case ObjectType.Speed4x: return "Tốc độ 4×";
                case ObjectType.PortalReverse: return "Cổng đổi hướng";
                case ObjectType.PadPink: return "Pad hồng";
                case ObjectType.PadYellow: return "Pad vàng";
                case ObjectType.PadRed: return "Pad đỏ";
                case ObjectType.PadBlue: return "Pad xanh dương";
                case ObjectType.OrbPink: return "Orb hồng";
                case ObjectType.OrbYellow: return "Orb vàng";
                case ObjectType.OrbRed: return "Orb đỏ";
                case ObjectType.OrbBlue: return "Orb xanh dương";
                case ObjectType.OrbGreen: return "Orb xanh lá";
                case ObjectType.OrbBlack: return "Orb đen";
                case ObjectType.OrbDashGreen: return "Dash orb xanh";
                case ObjectType.OrbDashPink: return "Dash orb hồng";
                case ObjectType.PadSpider: return "Pad nhện";
                case ObjectType.OrbSpider: return "Orb nhện";
                case ObjectType.OrbToggle: return "Orb kích hoạt";
                case ObjectType.OrbTeleport: return "Orb dịch chuyển";
                case ObjectType.BlockD: return "Khối D (chết)";
                case ObjectType.BlockJ: return "Khối J (nhảy)";
                case ObjectType.BlockS: return "Khối S";
                case ObjectType.BlockH: return "Khối H";
                case ObjectType.BlockF: return "Khối F";
                case ObjectType.TriggerMove: return "Trigger Move";
                case ObjectType.TriggerToggle: return "Trigger Toggle";
                case ObjectType.TriggerSpawn: return "Trigger Spawn";
                case ObjectType.TriggerColor: return "Trigger Color";
                case ObjectType.TriggerAlpha: return "Trigger Alpha";
                case ObjectType.TriggerPulse: return "Trigger Pulse";
                case ObjectType.TriggerCamera: return "Trigger Camera";
                case ObjectType.TriggerStop: return "Trigger Stop";
                case ObjectType.TriggerTouch: return "Trigger Touch";
                case ObjectType.TriggerCollision: return "Trigger Collision";
                case ObjectType.TriggerRotate: return "Trigger Rotate";
                case ObjectType.TriggerScale: return "Trigger Scale";
                case ObjectType.TriggerFollow: return "Trigger Follow";
                case ObjectType.TriggerShake: return "Trigger Shake";
                case ObjectType.TriggerCameraOffset: return "Trigger Camera Offset";
                case ObjectType.TriggerCameraStatic: return "Trigger Camera Static";
                case ObjectType.TriggerCameraFollow: return "Trigger Camera Follow";
                case ObjectType.TriggerEnd: return "Trigger End";
                case ObjectType.TriggerPlayerVisible: return "Trigger Hiện/Ẩn icon";
                case ObjectType.TriggerPlayerTrail: return "Trigger Vệt đuôi";
                case ObjectType.TriggerReverse: return "Trigger Reverse";
                case ObjectType.TriggerTeleport: return "Trigger Teleport";
                case ObjectType.TriggerPlayerControl: return "Trigger Player Control";
                case ObjectType.TriggerGravity: return "Trigger Gravity";
                case ObjectType.TriggerTimeWarp: return "Trigger Time Warp";
                case ObjectType.TriggerFollowPlayerY: return "Trigger Follow Player Y";
                case ObjectType.TriggerItemEdit: return "Trigger Item Edit";
                case ObjectType.TriggerItemCompare: return "Trigger Item Compare";
                case ObjectType.TriggerItemPersistent: return "Trigger Item Persistent";
                case ObjectType.TriggerResetGroup: return "Trigger Reset Group";
                case ObjectType.TriggerCount: return "Trigger Count";
                case ObjectType.TriggerOnDeath: return "Trigger On Death";
                case ObjectType.TriggerRandom: return "Trigger Random";
                case ObjectType.TriggerTime: return "Trigger Time";
                case ObjectType.TriggerTimeEvent: return "Trigger Time Event";
                case ObjectType.TriggerTimeControl: return "Trigger Time Control";
                case ObjectType.TriggerSequence: return "Trigger Sequence";
                case ObjectType.TriggerAdvancedRandom: return "Trigger Advanced Random";
                case ObjectType.TriggerAreaMove: return "Trigger Area Move";
                case ObjectType.TriggerAreaRotate: return "Trigger Area Rotate";
                case ObjectType.TriggerAdvancedFollow: return "Trigger Advanced Follow";
                case ObjectType.TriggerKeyframe: return "Trigger Keyframe";
                case ObjectType.ItemPickup: return "Vật phẩm (Item)";
                case ObjectType.CollisionBlock: return "Khối va chạm";
                case ObjectType.BreakableBlock: return "Khối vỡ";
                case ObjectType.DamageBlock: return "Khối sát thương";
                case ObjectType.DamageCircle: return "Khối sát thương tròn";
                case ObjectType.ForceBlock: return "Khối lực";
                case ObjectType.ForceCircle: return "Khối lực tròn";
                case ObjectType.ToggleBlock: return "Khối kích hoạt";
                case ObjectType.Coin: return "Xu bí mật";
                case ObjectType.CoinUser: return "Xu người dùng";
                case ObjectType.DecoSquare: return "Ô vuông màu";
                case ObjectType.DecoBlock: return "Khối trang trí";
                case ObjectType.DecoCircle: return "Hình tròn";
                case ObjectType.DecoRing: return "Vòng tròn";
                case ObjectType.DecoTriangle: return "Tam giác";
                case ObjectType.DecoSlope: return "Dốc trang trí";
                case ObjectType.DecoGlow: return "Đốm sáng";
                case ObjectType.DecoArrow: return "Mũi tên";
                case ObjectType.DecoGear: return "Bánh răng";
                case ObjectType.DecoLine: return "Thanh mảnh";
                case ObjectType.DecoSlab: return "Tấm trang trí";
                case ObjectType.DecoSlopeWide: return "Dốc rộng 2×1";
                case ObjectType.DecoPillar: return "Cột";
                case ObjectType.DecoPillarTall: return "Cột cao";
                case ObjectType.DecoBar: return "Thanh dài";
                case ObjectType.DecoBeam: return "Dầm";
                case ObjectType.DecoChain: return "Mắt xích";
                case ObjectType.DecoSpikeTiny: return "Gai li ti";
                case ObjectType.DecoSpikeLow: return "Gai thấp";
                case ObjectType.DecoSpikeTall: return "Gai dài";
                case ObjectType.DecoDot: return "Chấm nhỏ";
                case ObjectType.DecoCircleBig: return "Tròn lớn";
                case ObjectType.DecoRingBig: return "Vòng lớn";
                case ObjectType.DecoHalo: return "Quầng sáng";
                case ObjectType.DecoGlowSmall: return "Đốm sáng nhỏ";
                case ObjectType.DecoGearBig: return "Bánh răng lớn";
                case ObjectType.DecoGearSmall: return "Bánh răng nhỏ";
                case ObjectType.DecoBlockBig: return "Khối lớn";
                case ObjectType.DecoBlockMini: return "Khối mini";
                case ObjectType.DecoSquareBig: return "Ô vuông lớn";
                case ObjectType.DecoArrowLong: return "Mũi tên dài";
                case ObjectType.DecoTriangleBig: return "Tam giác lớn";
                case ObjectType.DecoSlopeSmall: return "Dốc nhỏ";
                default: return t.ToString();
            }
        }

        /// <summary>Bỏ dấu tiếng Việt và chữ hoa để tìm kiếm ("cong" khớp "Cổng").</summary>
        public static string Fold(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            // Bảng tay thay cho string.Normalize (không chắc có dữ liệu chuẩn hóa trên mọi nền tảng IL2CPP).
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char raw in s.ToLowerInvariant())
            {
                char c = raw;
                for (int i = 0; i < FoldFrom.Length; i++)
                {
                    if (FoldFrom[i].IndexOf(raw) >= 0) { c = FoldTo[i]; break; }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        static readonly string[] FoldFrom =
        {
            "àáảãạăằắẳẵặâầấẩẫậ", "èéẻẽẹêềếểễệ", "ìíỉĩị", "òóỏõọôồốổỗộơờớởỡợ", "ùúủũụưừứửữự", "ỳýỷỹỵ", "đ",
        };
        const string FoldTo = "aeiouyd";

        /// <summary>Loại khớp ô tìm kiếm (F3): theo tên hiển thị, tên kỹ thuật hoặc tên nhóm, không phân biệt dấu.</summary>
        public static List<ObjectType> Search(string query)
        {
            var result = new List<ObjectType>();
            string q = Fold(query).Trim();
            foreach (var g in Groups)
            {
                string group = Fold(g.Name);
                foreach (var t in g.Types)
                    if (q.Length == 0 || Fold(DisplayName(t)).Contains(q) || Fold(t.ToString()).Contains(q) || group.Contains(q))
                        result.Add(t);
            }
            return result;
        }

        /// <summary>Chỉ số nhóm chứa loại này, hoặc -1.</summary>
        public static int GroupOf(ObjectType t)
        {
            for (int i = 0; i < Groups.Length; i++)
                if (Array.IndexOf(Groups[i].Types, t) >= 0) return i;
            return -1;
        }

        /// <summary>Loại kế tiếp (step = 1) hoặc trước đó (step = -1) trong palette, vòng lại ở hai đầu.</summary>
        public static ObjectType Step(ObjectType current, int step)
        {
            var all = All;
            int i = Array.IndexOf(_all, current);
            if (i < 0) return all[0];
            int n = all.Count;
            return all[((i + step) % n + n) % n];
        }
    }
}
