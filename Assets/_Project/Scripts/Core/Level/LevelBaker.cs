using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>
    /// Bake level nguồn thành <see cref="BakedLevel"/>: sắp theo x (rồi theo thứ tự gốc),
    /// tính hình va chạm thế giới, ghép cặp teleport, dựng lưới không gian (TECH_PLAN 6).
    /// </summary>
    public static class LevelBaker
    {
        public static BakedLevel Bake(LevelData level, PhysicsConfig config)
        {
            int n = level.Objects.Count;
            var order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            // Sắp ổn định theo x, hòa thì theo chỉ số gốc để kết quả tất định.
            Array.Sort(order, (a, b) =>
            {
                int c = level.Objects[a].X.CompareTo(level.Objects[b].X);
                return c != 0 ? c : a.CompareTo(b);
            });

            var baked = new BakedObject[n];
            bool hasFinish = false;
            float finishX = float.MaxValue;
            float lastX = 0f;
            for (int k = 0; k < n; k++)
            {
                var src = level.Objects[order[k]];
                baked[k] = BakeOne(src, order[k], config.hitboxes);
                if (src.Type == ObjectType.FinishLine)
                {
                    hasFinish = true;
                    finishX = Math.Min(finishX, src.X);
                }
                else if (src.Type != ObjectType.None && !ObjectRegistry.IsDecoration(src.Type))
                {
                    lastX = Math.Max(lastX, baked[k].Shape.Bounds.MaxX);
                }
            }

            PairTeleports(baked);

            if (!hasFinish)
                finishX = lastX + 10f;
            return new BakedLevel(level, baked, finishX, hasFinish, lastX);
        }

        /// <summary>Miền tham số của trigger chuyển động (E16); schema editor dùng cùng các hằng này.</summary>
        public const float MaxRotateDegrees = 36000f, MinScaleFactor = 0.1f, MaxScaleFactor = 10f, MaxShakeStrength = 50f;

        static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);

        /// <summary>Giá trị tối đa của bộ đếm item và hằng số trong Item Edit / Item Compare.</summary>
        public const int MaxItemValue = 999999;

        /// <summary>Tên phép toán của Item Edit và phép so sánh của Item Compare, theo thứ tự mã <see cref="BakedObject.ItemOp"/>.</summary>
        public static readonly string[] ItemEditOps = { "set", "add", "sub", "mul", "div" };
        public static readonly string[] ItemCompareOps = { "eq", "ne", "gt", "ge", "lt", "le" };

        static byte ItemOpOf(LevelObject src)
        {
            string[] names = src.Type == ObjectType.TriggerItemEdit ? ItemEditOps
                : src.Type == ObjectType.TriggerItemCompare ? ItemCompareOps : null;
            if (names == null) return 0;
            string op = src.GetString("op", names[src.Type == ObjectType.TriggerItemEdit ? 1 : 0]);
            int i = System.Array.IndexOf(names, op);
            return (byte)(i < 0 ? 0 : i);
        }

        static BakedObject BakeOne(LevelObject src, int sourceIndex, HitboxConfig hb)
        {
            var o = new BakedObject
            {
                Type = src.Type,
                Category = ObjectRegistry.CategoryOf(src.Type),
                Zone = ObjectRegistry.ZoneOf(src.Type),
                X = src.X,
                Y = src.Y,
                SourceIndex = sourceIndex,
                Multi = src.GetBool("multi", false) || ObjectRegistry.IsForceField(src.Type),
                Reverse = src.GetBool("reverse", false),
                // Góc xoay trong level theo chiều kim đồng hồ (như editor gốc); dash bay theo mũi tên.
                DashAngle = (float)(-src.Rot * Math.PI / 180.0),
                CorridorBottom = src.HasParam("corridorBottom") ? src.GetFloat("corridorBottom", 0f) : float.NaN,
                FreeMode = src.GetBool("freeMode", false),
                TeleportDy = src.Type == ObjectType.PortalTeleportIn ? src.GetFloat("dy", float.NaN) : float.NaN,
                TargetGroup = (int)src.GetFloat(src.Type == ObjectType.TriggerRandom || src.Type == ObjectType.TriggerItemCompare ? "target1" : "target", 0f),
                TargetGroup2 = (int)src.GetFloat("target2", 0f),
                MoveX = src.GetFloat("dx", 0f),
                MoveY = src.GetFloat("dy", 0f),
                LockX = src.GetBool("lockX", false),
                LockY = src.GetBool("lockY", false),
                DestGroup = (int)src.GetFloat("dest", 0f),
                DestAxis = (byte)(src.GetString("destAxis", "both") == "x" ? 1 : src.GetString("destAxis", "both") == "y" ? 2 : 0),
                Duration = Math.Max(0f, src.GetFloat("duration", 0f)),
                Delay = Math.Max(0f, src.GetFloat("delay", 0f)),
                Easing = Ease.Mode(src.GetString("easing", "linear")),
                Rate = Math.Max(0.1f, src.GetFloat("rate", Ease.DefaultRate)),
                On = src.Type == ObjectType.TriggerCount ? src.GetBool("activate", true)
                    : src.GetBool("on", src.Type == ObjectType.TriggerOnDeath
                        || src.Type == ObjectType.TriggerPlayerVisible || src.Type == ObjectType.TriggerPlayerTrail),
                SpawnMode = src.Type == ObjectType.TriggerCount
                    ? src.GetBool("spawn", false)
                    : (src.Type == ObjectType.OrbToggle || src.Type == ObjectType.ToggleBlock || src.Type == ObjectType.TriggerTouch || src.Type == ObjectType.TriggerCollision || src.Type == ObjectType.TriggerOnDeath)
                        && src.GetString("mode", "toggle") == "spawn",
                Hold = src.GetBool("holdMode", false),
                DualOnly = src.GetBool("dualMode", false),
                OnExit = src.GetBool("onExit", false),
                BlockId = (int)src.GetFloat("blockId", 0f),
                BlockA = (int)src.GetFloat("blockA", 0f),
                BlockB = (int)src.GetFloat("blockB", 0f),
                SpawnOnly = src.GetBool("spawnOnly", false),
                TouchOnly = src.GetBool("touch", false),
                StartHidden = src.GetBool("hidden", false),
                Degrees = Clamp(src.GetFloat("degrees", 90f), -MaxRotateDegrees, MaxRotateDegrees),
                Factor = Clamp(src.GetFloat("factor", 1f), MinScaleFactor, MaxScaleFactor),
                CenterGroup = (int)src.GetFloat("center", 0f),
                FollowGroup = (int)src.GetFloat("follow", 0f),
                XMod = src.GetFloat("xMod", 1f),
                YMod = src.GetFloat("yMod", 1f),
                LockRot = src.GetBool("lockRot", false),
                Strength = Clamp(src.GetFloat("strength", 1f), 0f, MaxShakeStrength),
                Interval = Math.Max(0f, src.GetFloat("interval", 0f)),
                Item = (int)src.GetFloat("item", 0f),
                Count = Math.Max(1, (int)src.GetFloat(src.Type == ObjectType.TriggerCount ? "count" : "amount", 1f)),
                Chance = Clamp(src.GetFloat("chance", 50f), 0f, 100f),
                StopJump = src.GetBool("stopJump", false),
                StopMove = src.GetBool("stopMove", false),
                Instant = src.GetBool("instant", false),
                ItemOp = ItemOpOf(src),
                ItemValue = (int)Clamp(src.GetFloat("value", 0f), -MaxItemValue, MaxItemValue),
                ItemB = (int)src.GetFloat("itemB", 0f),
                Persistent = src.GetBool("persistent", true),
                StopMode = src.Type == ObjectType.TriggerStop
                    ? (byte)(src.GetString("mode", "stop") == "pause" ? 1 : src.GetString("mode", "stop") == "resume" ? 2 : 0)
                    : (byte)0,
            };
            o.Shape = WorldShape(src, LocalHitboxOf(src, hb));
            // noTouch: chỉ hạ vai trò va chạm; trigger và cột kết thúc không bị ảnh hưởng.
            if (src.GetBool("noTouch", false) && o.Category != ObjectCategory.Script && o.Category != ObjectCategory.Finish)
            {
                o.NoTouch = true;
                o.Category = ObjectCategory.None;
                o.Zone = ZoneFlags.None;
            }
            if (o.Category == ObjectCategory.Slope)
            {
                o.Slope = SlopeOf(src);
                o.Shape = Shape.Box(o.Slope.Bounds);
            }
            return o;
        }

        /// <summary>
        /// Hitbox cục bộ của object: theo loại, hoặc theo tham số ghi đè (block, trước scale/xoay):
        /// "hbR" = hình tròn bán kính hbR; "hbW", "hbH" (+ "hbX", "hbY" lệch tâm) = hình hộp.
        /// Dùng cho level nhập từ Geometry Dash, nơi mỗi loại khối có hitbox riêng.
        /// </summary>
        public static LocalHitbox LocalHitboxOf(LevelObject src, HitboxConfig hb)
        {
            if (src.Params != null)
            {
                float r = src.GetFloat(HitboxRadiusParam, 0f);
                if (r > 0f) return LocalHitbox.Circle(r);
                float w = src.GetFloat(HitboxWidthParam, 0f), h = src.GetFloat(HitboxHeightParam, 0f);
                if (w > 0f && h > 0f)
                    return LocalHitbox.Box(src.GetFloat(HitboxOffsetXParam, 0f), src.GetFloat(HitboxOffsetYParam, 0f), w, h);
            }
            return ObjectRegistry.HitboxOf(src.Type, hb);
        }

        public const string HitboxWidthParam = "hbW", HitboxHeightParam = "hbH",
            HitboxOffsetXParam = "hbX", HitboxOffsetYParam = "hbY", HitboxRadiusParam = "hbR";

        /// <summary>
        /// Tam giác dốc của object. Mặc định mặt dốc đi lên sang phải, khối nằm dưới; flipX đảo chiều dốc,
        /// flipY lật lên trần; xoay theo bội 90° (chiều kim đồng hồ, sau khi lật), 90°/270° đổi chỗ rộng và cao
        /// (dốc 2×1 thành dốc đứng 1×2). Góc khác bị bỏ qua (validator cảnh báo).
        /// </summary>
        public static SlopeTriangle SlopeOf(LevelObject src)
        {
            float s = src.Scale <= 0f ? 1f : src.Scale;
            float hw = (src.Type == ObjectType.SlopeWide ? 1f : 0.5f) * s;
            float hh = 0.5f * s;
            float rot = NormalizeDeg(src.Rot);
            int k = (int)Math.Round(rot / 90f) & 3;
            if (Math.Abs(rot - k * 90f) > 0.001f && Math.Abs(rot - 360f) > 0.001f) k = 0;
            if ((k & 1) == 1) { float t = hw; hw = hh; hh = t; }
            // Góc vuông cục bộ (mặc định dưới-phải), lật rồi xoay theo chiều kim đồng hồ: (x, y) → (y, -x).
            int cx = src.FlipX ? -1 : 1, cy = src.FlipY ? 1 : -1;
            for (int i = 0; i < k; i++) { int t = cx; cx = cy; cy = -t; }
            bool below = cy < 0;
            bool rising = (cx > 0) == below;
            return new SlopeTriangle
            {
                Left = src.X - hw,
                Right = src.X + hw,
                Bottom = src.Y - hh,
                Top = src.Y + hh,
                Rising = rising,
                SolidBelow = below,
            };
        }

        static float NormalizeDeg(float d) => ((d % 360f) + 360f) % 360f;

        /// <summary>Áp flip, scale, xoay (độ, chiều kim đồng hồ) lên hitbox cục bộ.</summary>
        public static Shape WorldShape(LevelObject src, LocalHitbox lh)
        {
            float s = src.Scale <= 0f ? 1f : src.Scale;
            float ox = (src.FlipX ? -lh.OffsetX : lh.OffsetX) * s;
            float oy = (src.FlipY ? -lh.OffsetY : lh.OffsetY) * s;

            double rad = src.Rot * Math.PI / 180.0;
            float c = (float)Math.Cos(rad);
            float sn = (float)Math.Sin(rad);
            // Xoay theo chiều kim đồng hồ.
            float wx = src.X + ox * c + oy * sn;
            float wy = src.Y - ox * sn + oy * c;

            if (lh.IsCircle)
                return Shape.CircleShape(wx, wy, lh.Radius * s);

            float hw = lh.HalfW * s;
            float hh = lh.HalfH * s;
            float rot = ((src.Rot % 360f) + 360f) % 360f;
            if (Math.Abs(rot % 90f) < 0.001f || Math.Abs(rot % 90f - 90f) < 0.001f)
            {
                bool swap = Math.Abs(rot - 90f) < 0.001f || Math.Abs(rot - 270f) < 0.001f;
                return swap
                    ? Shape.Box(Aabb.FromCenter(wx, wy, hh, hw))
                    : Shape.Box(Aabb.FromCenter(wx, wy, hw, hh));
            }
            return Shape.Oriented(wx, wy, hw, hh, (float)-rad);
        }

        /// <summary>Mỗi portal vào ghép với portal ra gần nhất phía sau nó (nếu chưa đặt tham số "dy").</summary>
        static void PairTeleports(BakedObject[] objs)
        {
            // Duyệt ngược, nhớ portal ra gần nhất phía sau: O(n) thay vì quét lại từ mỗi portal vào.
            bool hasOut = false;
            float outY = 0f;
            for (int i = objs.Length - 1; i >= 0; i--)
            {
                if (objs[i].Type == ObjectType.PortalTeleportOut)
                {
                    hasOut = true;
                    outY = objs[i].Y;
                }
                else if (objs[i].Type == ObjectType.PortalTeleportIn && float.IsNaN(objs[i].TeleportDy))
                {
                    objs[i].TeleportDy = hasOut ? outY - objs[i].Y : 0f;
                }
            }
        }
    }
}
