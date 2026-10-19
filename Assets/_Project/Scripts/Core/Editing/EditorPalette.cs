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
            public ObjectType[] Types;
        }

        public static readonly Group[] Groups =
        {
            new Group { Name = "Khối và hazard", Types = new[] { ObjectType.Block, ObjectType.Slab, ObjectType.Slope, ObjectType.SlopeWide,
                ObjectType.Spike, ObjectType.SpikeSmall, ObjectType.Saw, ObjectType.FinishLine } },
            new Group { Name = "Portal form", Types = new[] { ObjectType.PortalCube, ObjectType.PortalShip, ObjectType.PortalBall, ObjectType.PortalUfo,
                ObjectType.PortalWave, ObjectType.PortalRobot, ObjectType.PortalSpider, ObjectType.PortalSwing } },
            new Group { Name = "Portal trạng thái", Types = new[] { ObjectType.PortalGravityNormal, ObjectType.PortalGravityFlip, ObjectType.PortalGravityToggle,
                ObjectType.PortalSizeMini, ObjectType.PortalSizeNormal, ObjectType.PortalMirrorOn, ObjectType.PortalMirrorOff,
                ObjectType.PortalDualOn, ObjectType.PortalDualOff, ObjectType.PortalTeleportIn, ObjectType.PortalTeleportOut } },
            new Group { Name = "Tốc độ", Types = new[] { ObjectType.SpeedHalf, ObjectType.Speed1x, ObjectType.Speed2x, ObjectType.Speed3x, ObjectType.Speed4x } },
            new Group { Name = "Pad và orb", Types = new[] { ObjectType.PadPink, ObjectType.PadYellow, ObjectType.PadRed, ObjectType.PadBlue,
                ObjectType.OrbPink, ObjectType.OrbYellow, ObjectType.OrbRed, ObjectType.OrbBlue, ObjectType.OrbGreen, ObjectType.OrbBlack,
                ObjectType.OrbDashGreen, ObjectType.OrbDashPink } },
            new Group { Name = "Khối đặc biệt (ẩn khi chơi)", Types = new[] { ObjectType.BlockD, ObjectType.BlockJ, ObjectType.BlockS, ObjectType.BlockH, ObjectType.BlockF } },
            new Group { Name = "Trigger (ẩn khi chơi)", Types = new[] { ObjectType.TriggerMove, ObjectType.TriggerToggle, ObjectType.TriggerSpawn,
                ObjectType.TriggerColor, ObjectType.TriggerAlpha, ObjectType.TriggerPulse, ObjectType.TriggerCamera } },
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
