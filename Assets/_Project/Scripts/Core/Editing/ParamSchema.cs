using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DashClone.Core
{
    /// <summary>
    /// Int: số nguyên trong [Min, Max] (đếm, item ID...), khác Group ở chỗ không bị chặn bởi MaxGroupId.
    /// Channel: kênh màu, số 1..999 hoặc tên đặc biệt (bg, ground, line, object), xem <see cref="ColorChannel"/>.
    /// </summary>
    public enum ParamKind { Float, Bool, Group, Color, Choice, Int, Channel }

    /// <summary>Mô tả một tham số của object: kiểu, mặc định, khoảng cho phép (dùng cho inspector có kiểu).</summary>
    public sealed class ParamDef
    {
        public string Key;
        public string Label;
        public ParamKind Kind;
        public object Default;
        public float Min = float.NegativeInfinity;
        public float Max = float.PositiveInfinity;
        public string[] Options;
        /// <summary>Tham số bắt buộc được điền sẵn khi đặt object; tham số tùy chọn chỉ hiện trong inspector.</summary>
        public bool Required = true;
    }

    public static class ParamSchema
    {
        static ParamDef F(string key, string label, double def, float min = float.NegativeInfinity, float max = float.PositiveInfinity)
            => new ParamDef { Key = key, Label = label, Kind = ParamKind.Float, Default = def, Min = min, Max = max };
        static ParamDef G(string key, string label, double def)
            => new ParamDef { Key = key, Label = label, Kind = ParamKind.Group, Default = def, Min = 1, Max = MaxGroupId };
        static ParamDef I(string key, string label, double def, float min, float max, bool required = true)
            => new ParamDef { Key = key, Label = label, Kind = ParamKind.Int, Default = def, Min = min, Max = max, Required = required };
        static ParamDef B(string key, string label, bool def, bool required = true)
            => new ParamDef { Key = key, Label = label, Kind = ParamKind.Bool, Default = def, Required = required };
        static ParamDef C(string key, string label, string def)
            => new ParamDef { Key = key, Label = label, Kind = ParamKind.Color, Default = def };
        static ParamDef Ch(string key, string label, string def, params string[] options)
            => new ParamDef { Key = key, Label = label, Kind = ParamKind.Choice, Default = def, Options = options };

        static ParamDef Cn(string key, string label, string def, bool required = true)
            => new ParamDef { Key = key, Label = label, Kind = ParamKind.Channel, Default = def, Min = 1, Max = ColorChannel.MaxUser, Options = ColorChannel.SpecialNames, Required = required };

        static ParamDef Delay()
            => new ParamDef { Key = "delay", Label = "Trễ (mode spawn, s)", Kind = ParamKind.Float, Default = 0d, Min = 0, Max = 60, Required = false };

        /// <summary>Group tùy chọn trong danh sách g1..g6 của Sequence / Advanced Random (0 = không dùng).</summary>
        static ParamDef ListGroup(string key, string label)
            => new ParamDef { Key = key, Label = label + " (0 = bỏ trống)", Kind = ParamKind.Group, Default = 0d, Min = 0, Max = MaxGroupId, Required = false };

        /// <summary>Trọng số của một group trong Advanced Random: 0 = không bao giờ được chọn.</summary>
        static ParamDef Weight(string key, string label, bool required)
            => new ParamDef { Key = key, Label = label, Kind = ParamKind.Float, Default = 1d, Min = 0, Max = LevelBaker.MaxRandomWeight, Required = required };

        /// <summary>Tọa độ một điểm của Keyframe (block, độ dời từ vị trí lúc kích hoạt); chỉ điểm 1 là bắt buộc.</summary>
        static ParamDef PathPoint(string key, string label, bool required)
            => new ParamDef { Key = key, Label = label + " (block)", Kind = ParamKind.Float, Default = key[0] == 'x' ? 4d : 0d,
                Min = -LevelBaker.MaxKeyframeOffset, Max = LevelBaker.MaxKeyframeOffset, Required = required };

        static ParamDef RateDef()
            => new ParamDef { Key = "rate", Label = "Rate (easeIn/Out)", Kind = ParamKind.Float, Default = (double)Ease.DefaultRate, Min = 0.1f, Max = 20f, Required = false };

        public const int MaxGroupId = 9999;
        /// <summary>Mã item lớn nhất và số lượng/đích đếm lớn nhất (item, amount, count).</summary>
        public const int MaxItemId = 9999;
        /// <summary>Mã Collision Block lớn nhất (blockId, blockA, blockB).</summary>
        public const int MaxBlockId = 999;

        static readonly ParamDef[] None = new ParamDef[0];

        /// <summary>Easing của Move. Thứ tự giữ nguyên hai tên cũ ở đầu; chỉ được thêm vào cuối.</summary>
        public static readonly string[] EasingNames = { "linear", "inOut", "easeIn", "easeOut" };

        /// <summary>Chế độ của orb Toggle: hiện/ẩn group, hoặc gọi các trigger trong group (như Spawn).</summary>
        public static readonly string[] ToggleModes = { "toggle", "spawn" };

        /// <summary>Chế độ của trigger Stop: dừng hẳn, tạm dừng, tiếp tục các tác vụ chuyển động của group.</summary>
        public static readonly string[] StopModes = { "stop", "pause", "resume" };

        /// <summary>Kiểu hình của khối/gai. Chỉ đổi hình vẽ, không đổi va chạm.</summary>
        public static readonly string[] Skins = { "solid", "outline", "pixel", "3d" };

        static bool SupportsSkin(ObjectType t)
        {
            switch (t)
            {
                case ObjectType.Block:
                case ObjectType.Slab:
                case ObjectType.Slope:
                case ObjectType.SlopeWide:
                case ObjectType.Spike:
                case ObjectType.SpikeSmall:
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Loại có thể tô theo kênh màu (tham số tùy chọn "channel"): khối, dốc, gai, cưa và trang trí.</summary>
        public static bool SupportsChannel(ObjectType t)
            => SupportsSkin(t) || t == ObjectType.Saw || ObjectRegistry.IsDecoration(t);

        /// <summary>Loại có đổi được vai trò va chạm bằng noTouch: mọi thứ có va chạm, trừ trigger, cột kết thúc và trang trí.</summary>
        public static bool SupportsNoTouch(ObjectType t)
        {
            if (t == ObjectType.Coin || t == ObjectType.CoinUser || t == ObjectType.ItemPickup)
                return false; // xu, item mà không nhặt được thì vô nghĩa
            var c = ObjectRegistry.CategoryOf(t);
            return c == ObjectCategory.Solid || c == ObjectCategory.Slope || c == ObjectCategory.Hazard
                || c == ObjectCategory.Trigger || c == ObjectCategory.Zone;
        }

        static readonly ParamDef[] CommonVisual =
        {
            B("hidden", "Bắt đầu ẩn", false, false),
            new ParamDef { Key = "opacity", Label = "Độ mờ", Kind = ParamKind.Float, Default = 1d, Min = 0, Max = 1, Required = false },
        };

        /// <summary>Trigger chạy theo vị trí x (không phải trigger theo sự kiện): có thể đặt touch=true để chạy khi chạm.</summary>
        public static bool SupportsTouch(ObjectType t)
        {
            if (!ObjectRegistry.IsScriptTrigger(t)) return false;
            return t != ObjectType.TriggerTouch && t != ObjectType.TriggerCollision
                && t != ObjectType.TriggerCount && t != ObjectType.TriggerOnDeath && t != ObjectType.TriggerTimeEvent;
        }

        public static IReadOnlyList<ParamDef> For(ObjectType t)
        {
            var core = ForCore(t);
            if (!SupportsTouch(t)) return core;
            var list = new List<ParamDef>(core) { B("touch", "Chạy khi chạm (thay vì theo x)", false, false) };
            return list;
        }

        static IReadOnlyList<ParamDef> ForCore(ObjectType t)
        {
            switch (t)
            {
                case ObjectType.TriggerMove:
                    return new[] { G("target", "Group đích", 1), F("dx", "Dịch X (block)", 0), F("dy", "Dịch Y (block)", 2),
                        F("duration", "Thời gian (s)", 0.5, 0, 60), Ch("easing", "Easing", "inOut", EasingNames), RateDef(),
                        B("lockX", "Cộng thêm độ dời X của người chơi", false, false), B("lockY", "Cộng thêm độ dời Y của người chơi", false, false),
                        new ParamDef { Key = "dest", Label = "Group đích đến (0 = dùng dx / dy)", Kind = ParamKind.Group, Default = 0d, Min = 0, Max = MaxGroupId, Required = false },
                        new ParamDef { Key = "center", Label = "Group tâm khi Move tới đích (0 = object đầu của target)", Kind = ParamKind.Group, Default = 0d, Min = 0, Max = MaxGroupId, Required = false },
                        new ParamDef { Key = "destAxis", Label = "Trục khi Move tới đích", Kind = ParamKind.Choice, Default = "both", Options = new[] { "both", "x", "y" }, Required = false } };
                case ObjectType.TriggerToggle:
                    return new[] { G("target", "Group đích", 1), B("on", "Bật", false) };
                case ObjectType.TriggerSpawn:
                    return new[] { G("target", "Group đích", 2), F("delay", "Trễ (s)", 0.5, 0, 60) };
                case ObjectType.TriggerStop:
                    return new[] { G("target", "Group đích", 1), Ch("mode", "Chế độ", StopModes[0], StopModes) };
                case ObjectType.TriggerPlayerControl:
                    return new[] { B("stopJump", "Dừng nhảy (bỏ qua input)", true), B("stopMove", "Dừng chạy ngang", false, false) };
                case ObjectType.TriggerGravity:
                    return new[] { F("factor", "Hệ số trọng lực", 1, LevelBaker.MinScaleFactor, LevelBaker.MaxScaleFactor) };
                case ObjectType.TriggerTimeWarp:
                    return new[] { F("factor", "Hệ số thời gian", 1, LevelBaker.MinScaleFactor, LevelBaker.MaxScaleFactor) };
                case ObjectType.TriggerFollowPlayerY:
                    return new[] { G("target", "Group đích", 1), F("yMod", "Nhân Y", 1, -10, 10), F("duration", "Thời gian (s, 0 = tới khi Stop)", 0, 0, 60) };
                case ObjectType.TriggerItemEdit:
                    return new[] { I("item", "Mã item", 1, 1, MaxItemId), Ch("op", "Phép toán", LevelBaker.ItemEditOps[1], LevelBaker.ItemEditOps),
                        I("value", "Giá trị", 1, -LevelBaker.MaxItemValue, LevelBaker.MaxItemValue) };
                case ObjectType.TriggerItemCompare:
                    return new[] { I("item", "Mã item (vế trái)", 1, 1, MaxItemId), Ch("op", "So sánh", LevelBaker.ItemCompareOps[3], LevelBaker.ItemCompareOps),
                        I("itemB", "Mã item vế phải (0 = dùng hằng số)", 0, 0, MaxItemId, false),
                        I("value", "Hằng số vế phải", 1, -LevelBaker.MaxItemValue, LevelBaker.MaxItemValue),
                        G("target1", "Group khi đúng", 1), G("target2", "Group khi sai", 2), Delay() };
                case ObjectType.TriggerItemPersistent:
                    return new[] { I("item", "Mã item", 1, 1, MaxItemId), B("persistent", "Giữ giá trị qua lần chết", true) };
                case ObjectType.TriggerResetGroup:
                    return new[] { G("target", "Group đích", 1) };
                case ObjectType.TriggerTouch:
                    return new[] { G("target", "Group đích", 1), Ch("mode", "Chế độ", ToggleModes[0], ToggleModes), B("on", "Bật (mode toggle)", true),
                        Delay(), B("holdMode", "Thả nút thì đảo lại", false, false), B("dualMode", "Chỉ khi dual", false, false) };
                case ObjectType.TriggerCollision:
                    return new[] { I("blockA", "Khối A (0 = người chơi)", 1, 0, MaxBlockId), I("blockB", "Khối B (0 = người chơi)", 0, 0, MaxBlockId),
                        G("target", "Group đích", 1), Ch("mode", "Chế độ", ToggleModes[0], ToggleModes), B("on", "Bật (mode toggle)", true),
                        Delay(), B("onExit", "Kích hoạt khi thôi chạm", false, false),
                        B("instant", "Instant: kiểm tra một lần khi icon đi qua", false, false) };
                case ObjectType.CollisionBlock:
                    return new[] { I("blockId", "Mã khối", 1, 1, MaxBlockId), CommonVisual[0] };
                case ObjectType.TriggerColor:
                    return new[] { Cn("channel", "Kênh", "bg"), C("color", "Màu", "#FF3366"), F("duration", "Thời gian (s)", 0.5, 0, 60) };
                case ObjectType.TriggerAlpha:
                    return new[] { G("target", "Group đích", 1), F("opacity", "Độ mờ", 0.3, 0, 1), F("duration", "Thời gian (s)", 0.5, 0, 60) };
                case ObjectType.TriggerPulse:
                    return new[] { Cn("channel", "Kênh", "bg"), C("color", "Màu", "#FFFFFF"),
                        F("fadeIn", "Vào (s)", 0.05, 0, 60), F("hold", "Giữ (s)", 0.05, 0, 60), F("fadeOut", "Ra (s)", 0.3, 0, 60),
                        new ParamDef { Key = "group", Label = "Group (0 = sáng kênh màu)", Kind = ParamKind.Group, Default = 0d, Min = 0, Max = MaxGroupId, Required = false } };
                case ObjectType.TriggerCamera:
                    return new[] { F("zoom", "Zoom", 1.3, 0.4f, 3f), F("offsetY", "Lệch Y (block)", 0), F("duration", "Thời gian (s)", 1, 0, 60) };
                case ObjectType.TriggerCameraOffset:
                    return new[] { F("offsetX", "Lệch X (block)", 0, -100, 100), F("offsetY", "Lệch Y (block)", 0, -100, 100), F("duration", "Thời gian (s)", 0.5, 0, 60) };
                case ObjectType.TriggerCameraStatic:
                    return new[] { new ParamDef { Key = "target", Label = "Group đích (0 = vị trí camera hiện tại)", Kind = ParamKind.Group, Default = 0d, Min = 0, Max = MaxGroupId },
                        F("duration", "Thời gian (s)", 0.5, 0, 60), B("follow", "Theo group khi group di chuyển", false, false),
                        B("xOnly", "Chỉ khóa trục X", false, false), B("yOnly", "Chỉ khóa trục Y", false, false) };
                case ObjectType.TriggerCameraFollow:
                    return new[] { F("duration", "Thời gian (s)", 0.5, 0, 60) };
                case ObjectType.TriggerEnd:
                    return new[] { F("delay", "Trễ (s)", 0, 0, 60) };
                case ObjectType.TriggerPlayerVisible:
                    return new[] { B("on", "Hiện icon", true) };
                case ObjectType.TriggerPlayerTrail:
                    return new[] { B("on", "Bật vệt đuôi", true) };
                case ObjectType.TriggerReverse:
                    return System.Array.Empty<ParamDef>();
                case ObjectType.TriggerTeleport:
                    return new[] { G("target", "Group đích (dịch Y tới group)", 1) };
                case ObjectType.TriggerRotate:
                    return new[] { G("target", "Group đích", 1), F("degrees", "Góc (độ, + = theo chiều kim đồng hồ)", 90, -LevelBaker.MaxRotateDegrees, LevelBaker.MaxRotateDegrees),
                        F("duration", "Thời gian (s)", 1, 0, 60), Ch("easing", "Easing", "inOut", EasingNames), RateDef(),
                        new ParamDef { Key = "center", Label = "Group tâm (0 = tâm riêng)", Kind = ParamKind.Group, Default = 0d, Min = 0, Max = MaxGroupId, Required = false },
                        B("lockRot", "Không tự xoay", false, false) };
                case ObjectType.TriggerScale:
                    return new[] { G("target", "Group đích", 1), F("factor", "Hệ số", 2, LevelBaker.MinScaleFactor, LevelBaker.MaxScaleFactor),
                        F("duration", "Thời gian (s)", 1, 0, 60), Ch("easing", "Easing", "inOut", EasingNames), RateDef(),
                        new ParamDef { Key = "center", Label = "Group tâm (0 = tâm riêng)", Kind = ParamKind.Group, Default = 0d, Min = 0, Max = MaxGroupId, Required = false } };
                case ObjectType.TriggerFollow:
                    return new[] { G("target", "Group đích", 1), G("follow", "Group được theo", 2),
                        F("xMod", "Nhân X", 1, -10, 10), F("yMod", "Nhân Y", 1, -10, 10), F("duration", "Thời gian (s, 0 = tới khi Stop)", 0, 0, 60) };
                case ObjectType.TriggerShake:
                    return new[] { F("strength", "Biên độ", 1, 0, LevelBaker.MaxShakeStrength), F("interval", "Chu kỳ (s, 0 = mặc định)", 0, 0, 5),
                        F("duration", "Thời gian (s)", 0.5, 0, 60) };
                case ObjectType.TriggerCount:
                    return new[] { I("item", "Mã item", 1, 1, MaxItemId), G("target", "Group đích", 1), I("count", "Số item cần đạt", 1, 1, MaxItemId),
                        B("activate", "Bật group (mode toggle)", true), B("spawn", "Spawn group thay vì hiện/ẩn", false), Delay(),
                        B("instant", "Instant: kiểm tra một lần khi icon đi qua", false, false) };
                case ObjectType.TriggerOnDeath:
                    return new[] { G("target", "Group đích", 1), Ch("mode", "Chế độ", ToggleModes[0], ToggleModes), B("on", "Bật (mode toggle)", true), Delay() };
                case ObjectType.TriggerRandom:
                    return new[] { F("chance", "Xác suất trúng (%)", 50, 0, 100), G("target1", "Group khi trúng", 1), G("target2", "Group khi trượt", 2), Delay() };
                case ObjectType.TriggerTime:
                    return new[] { I("timer", "Mã bộ đếm giờ", 1, 1, MaxItemId), F("start", "Giờ bắt đầu (s)", 0, 0, LevelBaker.MaxTimerSeconds),
                        F("mult", "Tốc độ chạy", 1, LevelBaker.MinScaleFactor, LevelBaker.MaxScaleFactor),
                        new ParamDef { Key = "stop", Label = "Dừng ở giờ (s, 0 = không dừng)", Kind = ParamKind.Float, Default = 0d, Min = 0, Max = LevelBaker.MaxTimerSeconds, Required = false } };
                case ObjectType.TriggerTimeEvent:
                    return new[] { I("timer", "Mã bộ đếm giờ", 1, 1, MaxItemId), F("time", "Giờ kích hoạt (s)", 1, 0, LevelBaker.MaxTimerSeconds),
                        G("target", "Group đích", 1), B("activate", "Bật group (mode toggle)", true), B("spawn", "Spawn group thay vì hiện/ẩn", false), Delay() };
                case ObjectType.TriggerTimeControl:
                    return new[] { I("timer", "Mã bộ đếm giờ", 1, 1, MaxItemId), B("pause", "Tạm dừng (tắt = chạy tiếp)", true) };
                case ObjectType.TriggerSequence:
                    return new[] { G("g1", "Group 1", 2), G("g2", "Group 2", 3), ListGroup("g3", "Group 3"), ListGroup("g4", "Group 4"), ListGroup("g5", "Group 5"),
                        ListGroup("g6", "Group 6"), Ch("mode", "Hết dãy thì", LevelBaker.SequenceModes[0], LevelBaker.SequenceModes), Delay() };
                case ObjectType.TriggerAdvancedRandom:
                    return new[] { G("g1", "Group 1", 2), Weight("w1", "Trọng số 1", true), G("g2", "Group 2", 3), Weight("w2", "Trọng số 2", true),
                        ListGroup("g3", "Group 3"), Weight("w3", "Trọng số 3", false), ListGroup("g4", "Group 4"), Weight("w4", "Trọng số 4", false),
                        ListGroup("g5", "Group 5"), Weight("w5", "Trọng số 5", false), ListGroup("g6", "Group 6"), Weight("w6", "Trọng số 6", false), Delay() };
                case ObjectType.TriggerAreaMove:
                    return new[] { G("target", "Group đích", 1), F("dx", "Vận tốc X (block/s)", 2, -LevelBaker.MaxMotionSpeed, LevelBaker.MaxMotionSpeed),
                        F("dy", "Vận tốc Y (block/s)", 0, -LevelBaker.MaxMotionSpeed, LevelBaker.MaxMotionSpeed),
                        F("range", "Tầm ảnh hưởng quanh icon (block, 0 = mọi nơi)", 8, 0, LevelBaker.MaxMotionRange),
                        F("duration", "Thời gian (s, 0 = tới khi Stop)", 0, 0, 600) };
                case ObjectType.TriggerAreaRotate:
                    return new[] { G("target", "Group đích", 1), F("speed", "Tốc độ quay (độ/s, + = theo chiều kim đồng hồ)", 90, -LevelBaker.MaxMotionSpeed, LevelBaker.MaxMotionSpeed),
                        F("range", "Tầm ảnh hưởng quanh icon (block, 0 = mọi nơi)", 8, 0, LevelBaker.MaxMotionRange),
                        F("duration", "Thời gian (s, 0 = tới khi Stop)", 0, 0, 600),
                        new ParamDef { Key = "center", Label = "Group tâm (0 = tâm riêng)", Kind = ParamKind.Group, Default = 0d, Min = 0, Max = MaxGroupId, Required = false },
                        B("lockRot", "Không tự xoay", false, false) };
                case ObjectType.TriggerAdvancedFollow:
                    return new[] { G("target", "Group đích", 1), G("follow", "Group được đuổi", 2),
                        F("speed", "Tốc độ tối đa (block/s)", 8, 0, LevelBaker.MaxMotionSpeed),
                        new ParamDef { Key = "accel", Label = "Gia tốc (block/s², 0 = đạt tốc độ tối đa ngay)", Kind = ParamKind.Float, Default = 0d, Min = 0, Max = LevelBaker.MaxMotionAccel, Required = false },
                        new ParamDef { Key = "range", Label = "Dừng khi còn cách (block)", Kind = ParamKind.Float, Default = 0d, Min = 0, Max = LevelBaker.MaxMotionRange, Required = false },
                        F("duration", "Thời gian (s, 0 = tới khi Stop)", 0, 0, 600) };
                case ObjectType.TriggerKeyframe:
                    return new[] { G("target", "Group đích", 1), F("duration", "Thời gian (s)", 2, 0.01f, 600), Ch("easing", "Easing", "inOut", EasingNames), RateDef(),
                        B("loop", "Lặp: quay về điểm xuất phát rồi đi lại tới khi Stop", false, false),
                        PathPoint("x1", "Điểm 1: X", true), PathPoint("y1", "Điểm 1: Y", true),
                        PathPoint("x2", "Điểm 2: X", false), PathPoint("y2", "Điểm 2: Y", false), PathPoint("x3", "Điểm 3: X", false), PathPoint("y3", "Điểm 3: Y", false),
                        PathPoint("x4", "Điểm 4: X", false), PathPoint("y4", "Điểm 4: Y", false), PathPoint("x5", "Điểm 5: X", false), PathPoint("y5", "Điểm 5: Y", false),
                        PathPoint("x6", "Điểm 6: X", false), PathPoint("y6", "Điểm 6: Y", false) };
            }
            if (ObjectRegistry.CategoryOf(t) == ObjectCategory.Finish || t == ObjectType.None) return None;
            var list = new List<ParamDef>(CommonVisual);
            if (ObjectRegistry.IsDecoration(t))
            {
                list.Insert(0, C("color", "Màu", "#FFFFFF"));
                list.Insert(1, Ch("z", "Lớp vẽ", ObjectRegistry.DefaultDecoLayer, ObjectRegistry.DecoLayers));
                list.Add(new ParamDef { Key = "spin", Label = "Quay (độ/s)", Kind = ParamKind.Float, Default = 0d, Min = -3600, Max = 3600, Required = false });
            }
            if (SupportsChannel(t)) list.Add(Cn("channel", "Kênh màu", "1", false));
            if (SupportsNoTouch(t)) list.Add(B("noTouch", "Không va chạm", false, false));
            if (SupportsSkin(t)) list.Add(new ParamDef { Key = "skin", Label = "Kiểu hình", Kind = ParamKind.Choice, Default = Skins[0], Options = Skins, Required = false });
            if (ObjectRegistry.IsForceField(t))
                list.Insert(0, F("strength", "Lực (× trọng lực cube)", 1, 0, LevelBaker.MaxShakeStrength));
            if (t == ObjectType.OrbToggle || t == ObjectType.ToggleBlock)
            {
                list.Insert(0, G("target", "Group đích", 1));
                list.Insert(1, Ch("mode", "Chế độ", ToggleModes[0], ToggleModes));
                list.Insert(2, B("on", "Bật (mode toggle)", true));
                list.Insert(3, new ParamDef { Key = "delay", Label = "Trễ (mode spawn, s)", Kind = ParamKind.Float, Default = 0d, Min = 0, Max = 60, Required = false });
            }
            if (t == ObjectType.OrbTeleport)
                list.Insert(0, G("target", "Group đích (dịch Y tới một object trong group)", 1));
            if (t == ObjectType.ItemPickup)
            {
                list.Insert(0, I("item", "Mã item", 1, 1, MaxItemId));
                list.Insert(1, I("amount", "Số lượng mỗi lần nhặt", 1, 1, MaxItemId, false));
            }
            if (ObjectRegistry.IsOrb(t)) list.Add(B("multi", "Dùng lặp", false, false));
            if (ObjectRegistry.IsOrb(t) || ObjectRegistry.IsPad(t)) list.Add(B("reverse", "Đảo chiều", false, false));
            if (ObjectRegistry.HasFreeMode(t)) list.Add(B("freeMode", "Free Mode (không đáy/trần)", false, false));
            if (ObjectRegistry.IsPortal(t)) list.Add(new ParamDef { Key = "corridorBottom", Label = "Đáy hành lang", Kind = ParamKind.Float, Default = 0d, Required = false });
            return list;
        }

        /// <summary>Định nghĩa tham số <paramref name="key"/> của loại <paramref name="t"/>, hoặc null.</summary>
        public static ParamDef Find(ObjectType t, string key)
        {
            foreach (var p in For(t)) if (p.Key == key) return p;
            return null;
        }

        /// <summary>Loại có cho đổi scale không (14.1): mọi thứ có hình, trừ cột kết thúc và trigger.</summary>
        public static bool SupportsScale(ObjectType t)
        {
            var c = ObjectRegistry.CategoryOf(t);
            return t != ObjectType.None && c != ObjectCategory.Finish && c != ObjectCategory.Script;
        }

        public static Dictionary<string, object> Defaults(ObjectType t)
        {
            Dictionary<string, object> d = null;
            foreach (var p in For(t))
            {
                if (!p.Required) continue;
                if (d == null) d = new Dictionary<string, object>();
                d[p.Key] = p.Default;
            }
            return d;
        }

        public static string Help(ObjectType t)
        {
            string h = HelpCore(t);
            return SupportsTouch(t) ? h + " touch=true: chạy một lần khi người chơi chạm vào trigger, không chạy theo x." : h;
        }

        static string HelpCore(ObjectType t)
        {
            if (ObjectRegistry.IsDecoration(t))
                return "Trang trí, không va chạm. color=#RRGGBB, z=B4..B1 (sau khối) | T1..T3 (trước khối), opacity, spin (độ/s), hidden.";
            switch (t)
            {
                case ObjectType.TriggerMove: return "target, dx, dy (block), duration (s), easing=linear|inOut|easeIn|easeOut, rate (0.1..20, số mũ của easeIn/easeOut), lockX / lockY=true (group đi theo người chơi theo trục đó trong suốt duration, cộng với dx / dy). dest (group đích, GD: Move to target): lúc kích hoạt group target dời tới vị trí object đầu của dest (center = group tâm thay cho object đầu của target, destAxis=both|x|y), thay cho dx / dy; dest di chuyển sau đó thì không bị đuổi theo. Group bị Move trở thành object động.";
                case ObjectType.TriggerToggle: return "target, on=true|false. Object có hidden=true bắt đầu ẩn.";
                case ObjectType.TriggerSpawn: return "target (group chứa trigger spawnOnly=true), delay (s).";
                case ObjectType.TriggerStop: return "target, mode=stop|pause|resume. stop: dừng hẳn mọi Move, Rotate, Scale và Follow đang chạy trên group, object giữ nguyên trạng thái hiện tại. pause / resume: tạm dừng rồi chạy tiếp từ chỗ đã dừng.";
                case ObjectType.TriggerPlayerControl: return "stopJump=true: icon không nhảy (form và orb coi như không có input). stopMove=true: icon đứng yên theo trục ngang. Mỗi trigger đặt lại cả hai trạng thái.";
                case ObjectType.TriggerGravity: return "factor 0.1..10: nhân trọng lực của mọi form (1 = bình thường, wave không bị ảnh hưởng). Giữ tới trigger Gravity kế tiếp.";
                case ObjectType.TriggerTimeWarp: return "factor 0.1..10: nhân tốc độ chạy thật của game (0.5 = chậm một nửa). Chỉ đổi nhịp thời gian, mô phỏng giữ nguyên.";
                case ObjectType.TriggerItemEdit: return "item (mã), op=set|add|sub|mul|div, value. Sửa bộ đếm của item (cộng thêm vào số pickup đã nhặt); chia cho 0 thì giữ nguyên. Gồm cả trigger Pickup của GD (op=add). Bộ đếm theo checkpoint.";
                case ObjectType.TriggerItemCompare: return "item (vế trái), op=eq|ne|gt|ge|lt|le, itemB (vế phải là bộ đếm item khác, 0 = dùng hằng số value), target1 (group spawn khi đúng), target2 (khi sai), delay (s).";
                case ObjectType.TriggerItemPersistent: return "item, persistent=true|false. Item được đánh dấu giữ bộ đếm và các pickup đã nhặt qua lần chết và khởi động lại (không qua level mới). Dấu hiệu không nằm trong checkpoint.";
                case ObjectType.TriggerResetGroup: return "target. Đưa mọi object trong group về trạng thái ban đầu: hiện/ẩn theo hidden, về vị trí, góc, cỡ gốc, chưa kích hoạt (orb, pad, xu, pickup dùng lại được) và dừng các chuyển động đang chạy trên group.";
                case ObjectType.TriggerFollowPlayerY: return "target (group), yMod (nhân độ dời dọc của icon chính), duration (s, 0 = tới khi Stop). Group đích đi lên xuống theo icon kể từ lúc kích hoạt.";
                case ObjectType.TriggerCameraOffset: return "offsetX, offsetY (block), duration (s). Dịch khung nhìn camera so với vị trí bám người chơi. Chỉ hình ảnh.";
                case ObjectType.TriggerCameraStatic: return "target (group để camera nhìn vào, 0 = đứng yên tại vị trí hiện tại), duration (s), follow=true (theo group khi nó di chuyển), xOnly / yOnly (chỉ khóa một trục). Dùng Camera Follow để thoát. Chỉ hình ảnh.";
                case ObjectType.TriggerCameraFollow: return "duration (s). Thoát Camera Static: camera bám người chơi lại. Chỉ hình ảnh.";
                case ObjectType.TriggerEnd: return "delay (s). Kết thúc level (hoàn thành) sau delay giây, như chạm cột đích.";
                case ObjectType.TriggerPlayerVisible: return "on=true|false: hiện hoặc ẩn icon người chơi. Chỉ hình ảnh, vật lý và va chạm giữ nguyên.";
                case ObjectType.TriggerPlayerTrail: return "on=true|false: bật (luôn vẽ vệt) hoặc tắt vệt đuôi của icon. Chỉ hình ảnh.";
                case ObjectType.TriggerReverse: return "Không tham số. Đảo hướng chạy ngang như Reverse Portal.";
                case ObjectType.TriggerTeleport: return "target (group đích). Đặt y của icon chính bằng y của object đầu tiên trong group (kể cả khi đã bị Move); x và vận tốc giữ nguyên.";
                case ObjectType.TriggerRotate: return "target, degrees (-36000..36000, + = theo chiều kim đồng hồ), duration (s), easing, rate, center (group tâm quay, 0 = tâm riêng), lockRot=true (quay quanh tâm nhưng không tự xoay). Hitbox xoay theo (hộp có hướng); dốc không tự xoay.";
                case ObjectType.TriggerScale: return "target, factor (0.1..10), duration (s), easing, rate, center (group tâm phóng, 0 = tâm riêng). Chỉ đổi hình ảnh, hitbox giữ nguyên; cỡ hiển thị bị chặn trong [1/16, 16].";
                case ObjectType.TriggerFollow: return "target (group đi theo), follow (group được theo), xMod, yMod (nhân độ dời), duration (s, 0 = tới khi Stop). Theo độ dời của group follow kể từ lúc kích hoạt.";
                case ObjectType.TriggerShake: return "strength 0..50, interval (s, 0 = mặc định), duration (s). Chỉ rung camera, giảm dần về 0.";
                case ObjectType.TriggerTouch: return "target, mode=toggle|spawn, on=true|false, delay (s, mode spawn), holdMode=true (mode toggle: thả nút thì đặt ngược lại), dualMode=true (chỉ khi dual). Không chạy theo x: mỗi lần bấm nút khi trigger nằm trong khoảng nhìn quanh icon.";
                case ObjectType.TriggerCollision: return "blockA, blockB (mã Collision Block, 0 = người chơi), target, mode=toggle|spawn, on, delay (s), onExit=true (kích hoạt lúc thôi chạm). Theo dõi suốt level, chạy mỗi lần bắt đầu chạm.";
                case ObjectType.CollisionBlock: return "blockId 1..999. Không vẽ khi chơi, không gây chết; chỉ để Trigger Collision đo va chạm. hidden=true bắt đầu ẩn (ẩn thì không tính va chạm).";
                case ObjectType.Coin: return "Xu bí mật: chạm để nhặt (hiện trong thống kê level). Không có tham số riêng; hidden, opacity.";
                case ObjectType.CoinUser: return "Xu người dùng: giống xu bí mật, tính riêng. Không có tham số riêng; hidden, opacity.";
                case ObjectType.ItemPickup: return "Vật phẩm đếm: chạm để nhặt, cộng amount (mặc định 1) vào bộ đếm của mã item (1..9999). Bộ đếm theo checkpoint. hidden, opacity.";
                case ObjectType.TriggerCount: return "item (mã item), count (số cần đạt), target, activate=true|false (hiện/ẩn group), spawn=true (gọi trigger trong group thay vì hiện/ẩn), delay (s, mode spawn). Theo dõi suốt level, chạy đúng một lần khi bộ đếm đạt count.";
                case ObjectType.TriggerOnDeath: return "target, mode=toggle|spawn, on=true|false. Chạy ngay lúc người chơi chết (mode spawn gọi thẳng trigger trong group, bỏ qua delay). Hiệu ứng được hoàn tác khi hồi checkpoint.";
                case ObjectType.TriggerRandom: return "chance 0..100 (%), target1 (group spawn khi trúng), target2 (group spawn khi trượt), delay (s). Tất định: kết quả phụ thuộc hạt giống, tick và chỉ số trigger.";
                case ObjectType.TriggerTime: return "timer (mã bộ đếm 1..9999), start (giờ bắt đầu, s), mult (tốc độ chạy 0.1..10), stop (dừng ở giờ này, 0 = không dừng). Bắt đầu hoặc chạy lại bộ đếm; chạy theo tick của mô phỏng, không phụ thuộc Time Warp. Chạy lại cũng cho các Time Event của bộ đếm kích hoạt lần nữa.";
                case ObjectType.TriggerTimeEvent: return "timer, time (giờ kích hoạt, s), target, activate=true|false (hiện/ẩn group), spawn=true (gọi trigger trong group), delay (s, mode spawn). Theo dõi suốt level: chạy đúng một lần khi bộ đếm đạt time; chỉ chạy lại sau khi Trigger Time chạy lại bộ đếm.";
                case ObjectType.TriggerTimeControl: return "timer, pause=true (tạm dừng) | false (chạy tiếp). Chỉ tác dụng khi bộ đếm đã được Trigger Time khởi động.";
                case ObjectType.TriggerSequence: return "g1..g6 (group, 0 = bỏ trống), mode=stop|loop|last (hết dãy thì dừng, quay lại đầu, hoặc lặp group cuối), delay (s). Mỗi lần chạy spawn group kế tiếp trong dãy; vị trí được hoàn tác khi hồi checkpoint.";
                case ObjectType.TriggerAdvancedRandom: return "g1..g6 (group, 0 = bỏ trống), w1..w6 (trọng số, mặc định 1), delay (s). Mỗi lần chạy spawn một group chọn theo tỉ lệ trọng số. Tất định: kết quả phụ thuộc hạt giống, tick và chỉ số trigger.";
                case ObjectType.TriggerAreaMove: return "target (group), dx, dy (vận tốc block/s), range (block, 0 = mọi nơi), duration (s, 0 = tới khi Stop). Mỗi tick object trong tầm trôi theo (dx, dy); càng gần icon càng nhanh, sát mép tầm thì đứng yên. Hợp với Stop / Pause.";
                case ObjectType.TriggerAreaRotate: return "target (group), speed (độ/s, + = theo chiều kim đồng hồ), range (block, 0 = mọi nơi), duration (s, 0 = tới khi Stop), center (group tâm, tùy chọn), lockRot. Object trong tầm quay quanh tâm; càng gần icon càng nhanh.";
                case ObjectType.TriggerAdvancedFollow: return "target (group), follow (group được đuổi, lấy object đầu), speed (block/s), accel (block/s², 0 = tức thì), range (dừng khi còn cách, block), duration (s, 0 = tới khi Stop). Cả group đích tịnh tiến về phía object được đuổi, theo object đầu của group đích.";
                case ObjectType.TriggerKeyframe: return "target (group), duration (s), easing, rate, loop, x1,y1..x6,y6 (block, độ dời so với vị trí lúc kích hoạt; điểm 1 bắt buộc). Group đi qua các điểm theo thứ tự; loop = quay về điểm xuất phát rồi lặp tới khi Stop.";
                case ObjectType.TriggerColor: return "channel=1..999|bg|ground|line|object|3dl|p1|p2|lbg, color=#RRGGBB, duration (s). Màu gốc của kênh đặt trong thông tin level.";
                case ObjectType.TriggerAlpha: return "target, opacity 0..1, duration (s). Chỉ ảnh hưởng hình ảnh.";
                case ObjectType.TriggerPulse: return "channel=1..999|bg|ground|line|object|3dl|p1|p2|lbg, color, fadeIn, hold, fadeOut (s). group (>0): nháy màu lên các object của group thay vì kênh màu (kênh bị bỏ qua).";
                case ObjectType.TriggerCamera: return "zoom (nhân độ rộng khung nhìn), offsetY (block), duration (s).";
                case ObjectType.OrbTeleport: return "target (group đích), multi, reverse. Bấm khi đang chạm: đặt y của icon bằng y của một object đang hiện trong group (nhiều object thì chọn ngẫu nhiên tất định); x và vận tốc giữ nguyên. Group không còn object hiện thì orb không bị tiêu thụ.";
                case ObjectType.BreakableBlock: return "Khối vỡ: va ngang thì vỡ (ẩn) và không làm người chơi chết, đáp lên mặt trên vẫn đứng được. Hoàn tác khi hồi checkpoint.";
                case ObjectType.DamageBlock:
                case ObjectType.DamageCircle: return "Gây chết khi chạm (hitbox vuông hoặc tròn).";
                case ObjectType.ForceBlock:
                case ObjectType.ForceCircle: return "strength 0..50 (× trọng lực cube, 1 = triệt tiêu trọng lực khi đẩy lên). Đẩy người chơi mỗi tick khi đang chạm, theo hướng 'lên' của object quay theo góc xoay (chiều kim đồng hồ). Vận tốc dọc được cộng thêm; thành phần ngang dịch vị trí. Không vẽ khi chơi.";
                case ObjectType.ToggleBlock: return "target (group), mode=toggle|spawn, on=true|false, delay (s, mode spawn), multi. Chạm vào là kích hoạt, không cần bấm. Không vẽ khi chơi.";
                case ObjectType.OrbToggle: return "target (group), mode=toggle|spawn, on=true|false (mode toggle: hiện/ẩn group), delay (s, mode spawn), multi, reverse. Bấm khi đang chạm; không đổi trạng thái người chơi.";
                case ObjectType.PadSpider:
                case ObjectType.OrbSpider: return "Dịch tới bề mặt đặc gần nhất phía trên (theo trọng lực) trong tầm padOrb.spiderRange rồi đảo trọng lực; không có bề mặt thì không làm gì và không bị tiêu thụ. multi (orb), reverse.";
                default: return "Tham số chung: multi=true (orb dùng lặp), reverse=true, hidden=true, opacity, noTouch=true (vẫn vẽ nhưng không va chạm), skin=solid|outline|pixel|3d (khối, dốc, gai), corridorBottom (portal form), freeMode=true (portal form, Dual bật: bỏ đáy và trần).";
            }
        }

        /// <summary>Tham số dạng "khóa=giá trị; ...". Số → double, true/false → bool, còn lại là chuỗi.</summary>
        public static Dictionary<string, object> Parse(string text)
        {
            var d = new Dictionary<string, object>();
            foreach (var part in text.Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) continue;
                string k = part.Substring(0, eq).Trim();
                string v = part.Substring(eq + 1).Trim();
                if (bool.TryParse(v, out bool b)) d[k] = b;
                else if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double n)
                         && !double.IsNaN(n) && !double.IsInfinity(n)) d[k] = n;
                else d[k] = v;
            }
            return d.Count > 0 ? d : null;
        }

        public static string Format(Dictionary<string, object> p)
        {
            if (p == null) return "";
            return string.Join("; ", p.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv =>
                kv.Key + "=" + (kv.Value is double d ? d.ToString("R", CultureInfo.InvariantCulture)
                    : kv.Value is bool b ? (b ? "true" : "false") : kv.Value?.ToString())));
        }

        /// <summary>Kiểm tra một giá trị theo định nghĩa. Trả về null nếu hợp lệ, ngược lại là thông báo lỗi.</summary>
        public static string Validate(ParamDef def, object value)
        {
            switch (def.Kind)
            {
                case ParamKind.Bool:
                    return value is bool ? null : $"{def.Key} phải là true/false";
                case ParamKind.Float:
                case ParamKind.Group:
                case ParamKind.Int:
                    if (!(value is double d) || double.IsNaN(d) || double.IsInfinity(d)) return $"{def.Key} phải là số hữu hạn";
                    if (d < def.Min || d > def.Max) return $"{def.Key} ngoài khoảng {def.Min}..{def.Max}";
                    if (def.Kind != ParamKind.Float && d != Math.Floor(d)) return $"{def.Key} phải là số nguyên";
                    return null;
                case ParamKind.Color:
                    return value is string s && LevelSerializer.TryParseColor(s, out _, out _, out _) ? null : $"{def.Key} phải có dạng #RRGGBB";
                case ParamKind.Channel:
                    return ColorChannel.TryParse(value, out _) ? null : $"{def.Key} phải là số 1..{ColorChannel.MaxUser} hoặc {string.Join("|", ColorChannel.SpecialNames)}";
                case ParamKind.Choice:
                    return value is string c && Array.IndexOf(def.Options, c) >= 0 ? null : $"{def.Key} phải là một trong: {string.Join(", ", def.Options)}";
            }
            return null;
        }
    }
}
