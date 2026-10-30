using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>Phép tính hình học thuần cho editor: snap, chọn object tại điểm.</summary>
    public static class EditorQueries
    {
        public static readonly float[] SnapSteps = { 1f, 0.5f, 0.25f };

        /// <summary>Snap về ô lưới. Bước 1 khối snap vào tâm ô; bước nhỏ hơn snap vào bội số.</summary>
        public static void Snap(float x, float y, float step, out float sx, out float sy)
        {
            if (step >= 1f)
            {
                sx = (float)Math.Floor(x) + 0.5f;
                sy = Math.Max(0.5f, (float)Math.Floor(y) + 0.5f);
            }
            else
            {
                sx = (float)Math.Round(x / step) * step;
                sy = Math.Max(0f, (float)Math.Round(y / step) * step);
            }
        }

        public static bool Hits(LevelObject o, float x, float y)
        {
            float half = 0.5f * Math.Max(1f, o.Scale);
            if (o.Type == ObjectType.FinishLine) return Math.Abs(x - o.X) < 0.5f;
            return Math.Abs(x - o.X) <= half && Math.Abs(y - o.Y) <= half;
        }

        public static bool IsSlope(ObjectType t) => t == ObjectType.Slope || t == ObjectType.SlopeWide;

        /// <summary>
        /// Dốc chỉ nhận góc 0°; góc bội 90° được quy về lật (FDD 4.3). Mặc định góc vuông ở dưới-phải:
        /// xoay 90° (chiều kim đồng hồ) = lật X, 180° = lật X + Y, 270° = lật Y.
        /// </summary>
        public static void NormalizeSlope(ref float rot, ref bool flipX, ref bool flipY)
        {
            int quarter = (int)Math.Round((((rot % 360f) + 360f) % 360f) / 90f) % 4;
            if (quarter == 1 || quarter == 2) flipX = !flipX;
            if (quarter == 2 || quarter == 3) flipY = !flipY;
            rot = 0f;
        }

        /// <summary>Object trên cùng (thêm sau cùng) tại điểm, hoặc null. <paramref name="filter"/> bỏ qua object không thỏa (lớp khóa...).</summary>
        public static LevelObject HitTest(LevelData level, float x, float y, Func<LevelObject, bool> filter = null)
        {
            for (int i = level.Objects.Count - 1; i >= 0; i--)
            {
                var o = level.Objects[i];
                if (Hits(o, x, y) && (filter == null || filter(o))) return o;
            }
            return null;
        }

        /// <summary>Mọi object tại điểm, trên cùng trước.</summary>
        public static List<LevelObject> HitTestAll(LevelData level, float x, float y, Func<LevelObject, bool> filter = null)
        {
            var list = new List<LevelObject>();
            for (int i = level.Objects.Count - 1; i >= 0; i--)
            {
                var o = level.Objects[i];
                if (Hits(o, x, y) && (filter == null || filter(o))) list.Add(o);
            }
            return list;
        }

        // ------------------------------------------------------------ Group (F10, F21)

        public const int MaxGroupsPerObject = 10;

        /// <summary>Trigger có tham số "target" trỏ tới một group.</summary>
        public static bool TargetsGroup(ObjectType t)
            => t == ObjectType.TriggerMove || t == ObjectType.TriggerToggle || t == ObjectType.TriggerSpawn || t == ObjectType.TriggerAlpha
                || t == ObjectType.OrbToggle || t == ObjectType.OrbTeleport || t == ObjectType.ToggleBlock || t == ObjectType.TriggerStop || t == ObjectType.TriggerTouch || t == ObjectType.TriggerCollision
                || t == ObjectType.TriggerRotate || t == ObjectType.TriggerScale || t == ObjectType.TriggerFollow
                || t == ObjectType.TriggerFollowPlayerY || t == ObjectType.TriggerItemCompare || t == ObjectType.TriggerResetGroup
                || t == ObjectType.TriggerCount || t == ObjectType.TriggerOnDeath || t == ObjectType.TriggerRandom
                || t == ObjectType.TriggerTimeEvent || t == ObjectType.TriggerSequence || t == ObjectType.TriggerAdvancedRandom
                || t == ObjectType.TriggerAreaMove || t == ObjectType.TriggerAreaRotate || t == ObjectType.TriggerAdvancedFollow || t == ObjectType.TriggerKeyframe;

        /// <summary>Trigger mang danh sách group (g1..g6) thay vì một "target": Sequence và Advanced Random.</summary>
        public static bool TargetsGroupList(ObjectType t) => t == ObjectType.TriggerSequence || t == ObjectType.TriggerAdvancedRandom;

        static readonly string[] TargetKeys = { "target" };
        static readonly string[] ListKeys = { "g1", "g2", "g3", "g4", "g5", "g6" };
        static readonly string[] TargetRandomKeys = { "target1", "target2" };
        static readonly string[] TargetCenterKeys = { "target", "center" };
        static readonly string[] TargetFollowKeys = { "target", "follow" };
        static readonly string[] TargetMoveKeys = { "target", "dest", "center" };

        /// <summary>Mọi tham số của trigger trỏ tới group: "target", thêm "center" (Rotate, Scale, Move tới đích), "follow" (Follow) hay "dest" (Move tới đích).</summary>
        public static string[] GroupKeys(ObjectType t)
        {
            if (!TargetsGroup(t)) return Array.Empty<string>();
            if (TargetsGroupList(t)) return ListKeys;
            if (t == ObjectType.TriggerRotate || t == ObjectType.TriggerScale || t == ObjectType.TriggerAreaRotate) return TargetCenterKeys;
            if (t == ObjectType.TriggerRandom || t == ObjectType.TriggerItemCompare) return TargetRandomKeys;
            if (t == ObjectType.TriggerMove) return TargetMoveKeys;
            return t == ObjectType.TriggerFollow || t == ObjectType.TriggerAdvancedFollow ? TargetFollowKeys : TargetKeys;
        }

        /// <summary>Group đích của trigger, hoặc 0. Random có hai đích: lấy đích khi trúng (target1). Sequence và Advanced Random lấy g1.</summary>
        public static int TargetOf(LevelObject o)
            => TargetsGroup(o.Type) ? (int)o.GetFloat(TargetsGroupList(o.Type) ? "g1" : o.Type == ObjectType.TriggerRandom || o.Type == ObjectType.TriggerItemCompare ? "target1" : "target", 0f) : 0;

        /// <summary>Mọi group ID đang được object mang hoặc trigger trỏ tới.</summary>
        public static HashSet<int> UsedGroups(LevelData level)
        {
            var used = new HashSet<int>();
            foreach (var o in level.Objects)
            {
                if (o.GroupIds != null) foreach (int g in o.GroupIds) used.Add(g);
                foreach (string key in GroupKeys(o.Type))
                {
                    int t = (int)o.GetFloat(key, 0f);
                    if (t > 0) used.Add(t);
                }
            }
            return used;
        }

        public static int SmallestFreeGroup(HashSet<int> used, int from)
        {
            for (int g = Math.Max(1, from); g <= ParamSchema.MaxGroupId; g++)
                if (!used.Contains(g)) return g;
            return 0;
        }

        /// <summary>Các object thuộc group <paramref name="group"/>.</summary>
        public static List<LevelObject> InGroup(LevelData level, int group)
        {
            var list = new List<LevelObject>();
            if (group <= 0) return list;
            foreach (var o in level.Objects)
                if (o.GroupIds != null && Array.IndexOf(o.GroupIds, group) >= 0) list.Add(o);
            return list;
        }

        /// <summary>Số đường nối tối đa <see cref="CollectLinks"/> trả về (vẽ quá nhiều làm rối canvas và chậm).</summary>
        public const int MaxLinks = 2000;

        /// <summary>
        /// Một đường nối giữa trigger và object trong group mà tham số <see cref="Key"/> ("target", "center", "follow")
        /// của trigger trỏ tới. <see cref="Incoming"/> = trigger không nằm trong vùng chọn, chỉ trỏ vào object được chọn.
        /// </summary>
        public readonly struct GroupLink
        {
            public readonly LevelObject Trigger, Member;
            public readonly string Key;
            public readonly bool Incoming;

            public GroupLink(LevelObject trigger, LevelObject member, string key, bool incoming)
            {
                Trigger = trigger; Member = member; Key = key; Incoming = incoming;
            }
        }

        /// <summary>
        /// Đường nối để gỡ lỗi logic trigger (FDD 4.3, F10): từ mỗi trigger đang chọn tới mọi object trong group của từng tham số
        /// group (<see cref="GroupKeys"/>: target, center, follow), và ngược lại, từ trigger chưa chọn tới object đang chọn mà nó
        /// trỏ vào ("ai điều khiển object này"). Tham số 0 (Rotate/Scale center = tâm riêng) không có đường nối.
        /// Ghi vào <paramref name="into"/> (không xóa trước), tối đa <paramref name="cap"/> đường; trả về số đường đã thêm.
        /// </summary>
        public static int CollectLinks(LevelData level, IReadOnlyList<LevelObject> selection, List<GroupLink> into, int cap = MaxLinks)
        {
            int start = into.Count;
            if (selection.Count == 0) return 0;

            var needed = new HashSet<int>();
            var selByGroup = new Dictionary<int, List<LevelObject>>();
            var selected = new HashSet<LevelObject>(selection);
            foreach (var s in selection)
            {
                foreach (string key in GroupKeys(s.Type))
                {
                    int g = (int)s.GetFloat(key, 0f);
                    if (g > 0) needed.Add(g);
                }
                if (s.GroupIds == null) continue;
                foreach (int g in s.GroupIds)
                {
                    if (!selByGroup.TryGetValue(g, out var list)) selByGroup[g] = list = new List<LevelObject>();
                    list.Add(s);
                }
            }

            // Một lượt qua level để gom thành viên của các group đích (tránh quét lại cho từng trigger).
            var members = new Dictionary<int, List<LevelObject>>();
            if (needed.Count > 0)
                foreach (var o in level.Objects)
                {
                    if (o.GroupIds == null) continue;
                    foreach (int g in o.GroupIds)
                    {
                        if (!needed.Contains(g)) continue;
                        if (!members.TryGetValue(g, out var list)) members[g] = list = new List<LevelObject>();
                        list.Add(o);
                    }
                }

            foreach (var t in selection)
                foreach (string key in GroupKeys(t.Type))
                {
                    int g = (int)t.GetFloat(key, 0f);
                    if (g <= 0 || !members.TryGetValue(g, out var list)) continue;
                    foreach (var m in list)
                    {
                        if (m == t) continue;
                        if (into.Count - start >= cap) return into.Count - start;
                        into.Add(new GroupLink(t, m, key, false));
                    }
                }

            if (selByGroup.Count == 0) return into.Count - start;
            foreach (var t in level.Objects)
            {
                if (selected.Contains(t)) continue;
                foreach (string key in GroupKeys(t.Type))
                {
                    int g = (int)t.GetFloat(key, 0f);
                    if (g <= 0 || !selByGroup.TryGetValue(g, out var list)) continue;
                    foreach (var m in list)
                    {
                        if (into.Count - start >= cap) return into.Count - start;
                        into.Add(new GroupLink(t, m, key, true));
                    }
                }
            }
            return into.Count - start;
        }

        /// <summary>
        /// Ánh xạ group khi dán (FDD 14.3): mỗi group ID mà object trong <paramref name="pasted"/> mang được đổi sang ID trống
        /// nhỏ nhất chưa có trong <paramref name="used"/> (ID cũ tăng dần nhận ID mới tăng dần); trigger trong bản dán trỏ
        /// tới group cũ được trỏ sang group mới. Trigger trỏ tới group không có trong bản dán giữ nguyên.
        /// Trả về bảng ánh xạ cũ → mới.
        /// </summary>
        public static Dictionary<int, int> RemapGroups(List<LevelObject> pasted, HashSet<int> used)
        {
            var old = new SortedSet<int>();
            foreach (var o in pasted)
                if (o.GroupIds != null) foreach (int g in o.GroupIds) old.Add(g);
            var map = new Dictionary<int, int>();
            var taken = new HashSet<int>(used);
            int next = 1;
            foreach (int g in old)
            {
                int n = SmallestFreeGroup(taken, next);
                if (n == 0) break; // hết ID: giữ nguyên phần còn lại
                map[g] = n;
                taken.Add(n);
                next = n + 1;
            }
            if (map.Count == 0) return map;
            foreach (var o in pasted)
            {
                if (o.GroupIds != null && o.GroupIds.Length > 0)
                {
                    var g = (int[])o.GroupIds.Clone();
                    for (int k = 0; k < g.Length; k++) if (map.TryGetValue(g[k], out int n)) g[k] = n;
                    Array.Sort(g);
                    o.GroupIds = g;
                }
                foreach (string key in GroupKeys(o.Type))
                {
                    int t = (int)o.GetFloat(key, 0f);
                    if (t > 0 && map.TryGetValue(t, out int nt))
                    {
                        o.Params = o.Params == null ? new Dictionary<string, object>() : new Dictionary<string, object>(o.Params);
                        o.Params[key] = (double)nt;
                    }
                }
            }
            return map;
        }

        // ------------------------------------------------------------ Vùng

        /// <summary>Khung bao tâm object (bỏ cột kết thúc). False nếu không có object nào.</summary>
        public static bool Bounds(IReadOnlyList<LevelObject> objs, out float minX, out float minY, out float maxX, out float maxY)
        {
            minX = minY = float.MaxValue;
            maxX = maxY = float.MinValue;
            for (int i = 0; i < objs.Count; i++)
            {
                var o = objs[i];
                if (o.Type == ObjectType.FinishLine) continue;
                minX = Math.Min(minX, o.X); maxX = Math.Max(maxX, o.X);
                minY = Math.Min(minY, o.Y); maxY = Math.Max(maxY, o.Y);
            }
            return minX <= maxX;
        }

        /// <summary>x của object xa nhất (để nhảy tới cuối level).</summary>
        public static float EndX(LevelData level)
        {
            float end = 0f;
            foreach (var o in level.Objects) end = Math.Max(end, o.X);
            return end;
        }
    }
}
