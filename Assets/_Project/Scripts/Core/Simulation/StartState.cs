using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>
    /// Thiết lập lúc bắt đầu một lượt: form, tốc độ, trọng lực, cỡ. Mặc định lấy từ đầu level; với điểm xuất phát của
    /// editor (FDD 14.4) thì tính bằng <see cref="At"/> từ các portal nằm trước điểm đó.
    /// </summary>
    public readonly struct StartState
    {
        public readonly FormKind Form;
        public readonly int Speed;
        public readonly bool GravityFlipped;
        public readonly bool Mini;
        /// <summary>Portal form cuối cùng trước điểm xuất phát có Free Mode: không dựng đáy/trần.</summary>
        public readonly bool FreeMode;

        public StartState(FormKind form, int speed, bool gravityFlipped, bool mini, bool freeMode = false)
        {
            FreeMode = freeMode;
            Form = form;
            Speed = speed < 0 ? 0 : speed > 4 ? 4 : speed;
            GravityFlipped = gravityFlipped;
            Mini = mini;
        }

        public StartState(LevelData level)
            : this(level.StartForm, level.StartSpeed, level.StartGravityFlipped, level.StartMini) { }

        /// <summary>
        /// Trạng thái khi tới x: áp lần lượt (theo x, rồi theo thứ tự trong file) các portal form, tốc độ, trọng lực và cỡ
        /// có x &lt; <paramref name="x"/>. Không tính gương, đôi, dịch chuyển, orb/pad hay trigger (cần input mới biết).
        /// </summary>
        public static StartState At(LevelData level, float x)
        {
            var form = level.StartForm;
            int speed = level.StartSpeed;
            bool flipped = level.StartGravityFlipped, mini = level.StartMini, free = false;

            var before = new List<(float x, int i)>();
            for (int i = 0; i < level.Objects.Count; i++)
                if (level.Objects[i].X < x) before.Add((level.Objects[i].X, i));
            before.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.i.CompareTo(b.i));

            foreach (var (_, i) in before)
            {
                var o = level.Objects[i];
                if (ObjectRegistry.IsFormPortal(o.Type))
                    free = o.GetBool("freeMode", false);
                switch (o.Type)
                {
                    case ObjectType.PortalCube: form = FormKind.Cube; break;
                    case ObjectType.PortalShip: form = FormKind.Ship; break;
                    case ObjectType.PortalBall: form = FormKind.Ball; break;
                    case ObjectType.PortalUfo: form = FormKind.Ufo; break;
                    case ObjectType.PortalWave: form = FormKind.Wave; break;
                    case ObjectType.PortalRobot: form = FormKind.Robot; break;
                    case ObjectType.PortalSpider: form = FormKind.Spider; break;
                    case ObjectType.PortalSwing: form = FormKind.Swing; break;
                    case ObjectType.SpeedHalf: speed = 0; break;
                    case ObjectType.Speed1x: speed = 1; break;
                    case ObjectType.Speed2x: speed = 2; break;
                    case ObjectType.Speed3x: speed = 3; break;
                    case ObjectType.Speed4x: speed = 4; break;
                    case ObjectType.PortalGravityNormal: flipped = false; break;
                    case ObjectType.PortalGravityFlip: flipped = true; break;
                    case ObjectType.PortalGravityToggle: flipped = !flipped; break;
                    case ObjectType.PortalSizeMini: mini = true; break;
                    case ObjectType.PortalSizeNormal: mini = false; break;
                }
            }
            return new StartState(form, speed, flipped, mini, free);
        }
    }
}
