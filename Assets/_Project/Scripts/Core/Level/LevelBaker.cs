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
                else if (src.Type != ObjectType.None)
                {
                    lastX = Math.Max(lastX, baked[k].Shape.Bounds.MaxX);
                }
            }

            PairTeleports(baked);

            if (!hasFinish)
                finishX = lastX + 10f;
            return new BakedLevel(level, baked, finishX, hasFinish, lastX);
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
                Multi = src.GetBool("multi", false),
                Reverse = src.GetBool("reverse", false),
                // Góc xoay trong level theo chiều kim đồng hồ (như editor gốc); dash bay theo mũi tên.
                DashAngle = (float)(-src.Rot * Math.PI / 180.0),
                CorridorBottom = src.HasParam("corridorBottom") ? src.GetFloat("corridorBottom", 0f) : float.NaN,
                TeleportDy = src.Type == ObjectType.PortalTeleportIn ? src.GetFloat("dy", float.NaN) : float.NaN,
                TargetGroup = (int)src.GetFloat("target", 0f),
                MoveX = src.GetFloat("dx", 0f),
                MoveY = src.GetFloat("dy", 0f),
                Duration = Math.Max(0f, src.GetFloat("duration", 0f)),
                Delay = Math.Max(0f, src.GetFloat("delay", 0f)),
                Easing = (byte)(src.GetString("easing", "linear") == "inOut" ? 1 : 0),
                On = src.GetBool("on", false),
                SpawnOnly = src.GetBool("spawnOnly", false),
                StartHidden = src.GetBool("hidden", false),
            };
            o.Shape = WorldShape(src, ObjectRegistry.HitboxOf(src.Type, hb));
            if (o.Category == ObjectCategory.Slope)
            {
                o.Slope = SlopeOf(src);
                o.Shape = Shape.Box(o.Slope.Bounds);
            }
            return o;
        }

        /// <summary>
        /// Tam giác dốc của object. Mặc định mặt dốc đi lên sang phải, khối nằm dưới; flipX đảo chiều dốc,
        /// flipY lật lên trần; xoay 180° = flipX + flipY. Góc khác bị bỏ qua (validator cảnh báo).
        /// </summary>
        public static SlopeTriangle SlopeOf(LevelObject src)
        {
            float s = src.Scale <= 0f ? 1f : src.Scale;
            float hw = (src.Type == ObjectType.SlopeWide ? 1f : 0.5f) * s;
            float hh = 0.5f * s;
            bool fx = src.FlipX, fy = src.FlipY;
            if (Math.Abs(NormalizeDeg(src.Rot) - 180f) < 0.001f) { fx = !fx; fy = !fy; }
            bool rising = true, below = true;
            if (fx) rising = !rising;
            if (fy) { below = false; rising = !rising; }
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
            for (int i = 0; i < objs.Length; i++)
            {
                if (objs[i].Type != ObjectType.PortalTeleportIn || !float.IsNaN(objs[i].TeleportDy))
                    continue;
                objs[i].TeleportDy = 0f;
                for (int j = i + 1; j < objs.Length; j++)
                {
                    if (objs[j].Type == ObjectType.PortalTeleportOut)
                    {
                        objs[i].TeleportDy = objs[j].Y - objs[i].Y;
                        break;
                    }
                }
            }
        }
    }

    /// <summary>Kiểm tra hợp lệ khi import level (TECH_PLAN 6).</summary>
    public static class LevelValidator
    {
        public static List<string> Validate(LevelData level)
        {
            var issues = new List<string>();
            if (string.IsNullOrWhiteSpace(level.Name))
                issues.Add("Level chưa có tên");
            if (level.StartSpeed < 0 || level.StartSpeed > 4)
                issues.Add($"startSpeed {level.StartSpeed} ngoài khoảng 0..4");

            int finishCount = 0;
            var seen = new HashSet<(ObjectType, int, int, int)>();
            for (int i = 0; i < level.Objects.Count; i++)
            {
                var o = level.Objects[i];
                if (o.Type == ObjectType.None)
                    issues.Add($"Object #{i} có id None");
                if (o.Type == ObjectType.FinishLine)
                    finishCount++;
                if (o.X < -10f || o.X > LevelData.MaxLength)
                    issues.Add($"Object #{i} ({o.Type}) ở x = {o.X}, ngoài 0..{LevelData.MaxLength}");
                if (o.Y < -1f)
                    issues.Add($"Object #{i} ({o.Type}) nằm dưới sàn (y = {o.Y})");
                if ((o.Type == ObjectType.Slope || o.Type == ObjectType.SlopeWide) && o.Rot % 180f != 0f)
                    issues.Add($"Object #{i} ({o.Type}) xoay {o.Rot}°: dốc chỉ hỗ trợ 0° hoặc 180° (dùng flipX/flipY)");
                if (o.Scale <= 0f)
                    issues.Add($"Object #{i} ({o.Type}) có scale {o.Scale}");
                // Trùng hoàn toàn (cùng loại, cùng vị trí, cùng góc) là vô nghĩa. Trigger thì được chồng
                // (mỗi cái mang tham số riêng, ví dụ đổi màu nền và màu sàn cùng lúc).
                if (ObjectRegistry.CategoryOf(o.Type) == ObjectCategory.Script) continue;
                var key = (o.Type, (int)Math.Round(o.X * 100), (int)Math.Round(o.Y * 100), (int)Math.Round(o.Rot));
                if (!seen.Add(key))
                    issues.Add($"Object #{i} ({o.Type}) trùng vị trí ({o.X}, {o.Y}) với object khác");
            }
            // Trigger cần group đích có thật (trừ Color, Pulse, Camera vốn tác động lên nền/camera).
            var groups = new HashSet<int>();
            foreach (var o in level.Objects)
                if (o.GroupIds != null) foreach (int g in o.GroupIds) groups.Add(g);
            for (int i = 0; i < level.Objects.Count; i++)
            {
                var o = level.Objects[i];
                bool needsGroup = o.Type == ObjectType.TriggerMove || o.Type == ObjectType.TriggerToggle
                    || o.Type == ObjectType.TriggerSpawn || o.Type == ObjectType.TriggerAlpha;
                if (!needsGroup) continue;
                int target = (int)o.GetFloat("target", 0f);
                if (target <= 0) issues.Add($"Object #{i} ({o.Type}) thiếu tham số target (group đích)");
                else if (!groups.Contains(target)) issues.Add($"Object #{i} ({o.Type}) trỏ tới group {target} không có object nào");
            }

            if (finishCount == 0)
                issues.Add("Level không có cột kết thúc (FinishLine)");
            else if (finishCount > 1)
                issues.Add($"Level có {finishCount} cột kết thúc");
            return issues;
        }
    }
}
