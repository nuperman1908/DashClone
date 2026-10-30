using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    public enum IssueSeverity
    {
        /// <summary>Level chưa sẵn sàng để chơi (ví dụ thiếu cột kết thúc). Vẫn được lưu nháp.</summary>
        Error,
        /// <summary>Đáng xem lại nhưng không chặn (ví dụ object trùng vị trí).</summary>
        Warning,
    }

    /// <summary>Một vấn đề của level, có object liên quan để editor nhảy tới (FDD F12).</summary>
    public sealed class LevelIssue
    {
        public IssueSeverity Severity;
        public string Message;
        /// <summary>Chỉ số trong <see cref="LevelData.Objects"/>, hoặc -1 nếu là vấn đề của cả level.</summary>
        public int ObjectIndex = -1;

        public override string ToString() => Message;
    }

    /// <summary>Giới hạn cho level người dùng (FDD 8). Mặc định không giới hạn số object / trigger; độ dài bằng trần engine.</summary>
    public sealed class LevelLimits
    {
        public float MaxLength = LevelData.MaxLength;
        public int MaxObjects = int.MaxValue;
        public int MaxTriggers = int.MaxValue;
        public int MaxNameLength = UserLevelStore.MaxNameLength;

        public static readonly LevelLimits User = new LevelLimits();
    }

    /// <summary>Kiểm tra hợp lệ khi import level (TECH_PLAN 6) và trong editor (FDD 8: hai mức Lỗi / Cảnh báo).</summary>
    public static class LevelValidator
    {
        /// <summary>Số xu bí mật tối đa mỗi level trong game gốc.</summary>
        public const int MaxSecretCoins = 3;

        /// <summary>Danh sách thông báo (giữ cho cửa sổ Unity Editor và test cũ).</summary>
        public static List<string> Validate(LevelData level)
        {
            var issues = Check(level);
            var list = new List<string>(issues.Count);
            foreach (var i in issues) list.Add(i.Message);
            return list;
        }

        public static int CountErrors(List<LevelIssue> issues)
        {
            int n = 0;
            foreach (var i in issues) if (i.Severity == IssueSeverity.Error) n++;
            return n;
        }

        /// <summary>Kiểm tra đầy đủ. <paramref name="limits"/> khác null thì thêm giới hạn của level người dùng.</summary>
        public static List<LevelIssue> Check(LevelData level, LevelLimits limits = null)
        {
            var issues = new List<LevelIssue>();
            void Add(IssueSeverity s, string msg, int index = -1) => issues.Add(new LevelIssue { Severity = s, Message = msg, ObjectIndex = index });

            if (string.IsNullOrWhiteSpace(level.Name))
                Add(IssueSeverity.Warning, "Level chưa có tên");
            if (level.StartSpeed < 0 || level.StartSpeed > 4)
                Add(IssueSeverity.Error, $"startSpeed {level.StartSpeed} ngoài khoảng 0..4");
            if (limits != null)
            {
                if (level.Objects.Count > limits.MaxObjects)
                    Add(IssueSeverity.Error, $"Level có {level.Objects.Count} object, tối đa {limits.MaxObjects}");
                if (level.Name != null && level.Name.Length > limits.MaxNameLength)
                    Add(IssueSeverity.Warning, $"Tên level dài hơn {limits.MaxNameLength} ký tự");
            }

            int finishCount = 0, triggerCount = 0;
            var seen = new HashSet<(ObjectType, int, int, int)>();
            for (int i = 0; i < level.Objects.Count; i++)
            {
                var o = level.Objects[i];
                if (o.Type == ObjectType.None)
                    Add(IssueSeverity.Error, $"Object #{i} có id None", i);
                if (o.Type == ObjectType.FinishLine)
                    finishCount++;
                if (ObjectRegistry.CategoryOf(o.Type) == ObjectCategory.Script)
                    triggerCount++;
                float maxX = limits != null ? limits.MaxLength : LevelData.MaxLength;
                if (o.X < -10f || o.X > maxX)
                    Add(IssueSeverity.Error, $"Object #{i} ({o.Type}) ở x = {o.X}, ngoài 0..{maxX}", i);
                if (o.Y < -1f)
                    Add(IssueSeverity.Warning, $"Object #{i} ({o.Type}) nằm dưới sàn (y = {o.Y})", i);
                if ((o.Type == ObjectType.Slope || o.Type == ObjectType.SlopeWide) && o.Rot % 90f != 0f)
                    Add(IssueSeverity.Error, $"Object #{i} ({o.Type}) xoay {o.Rot}°: dốc chỉ hỗ trợ bội số của 90°", i);
                if (o.Scale <= 0f)
                    Add(IssueSeverity.Error, $"Object #{i} ({o.Type}) có scale {o.Scale}", i);
                if (o.GroupIds != null)
                    foreach (int g in o.GroupIds)
                        if (g < 1 || g > ParamSchema.MaxGroupId)
                        {
                            Add(IssueSeverity.Error, $"Object #{i} ({o.Type}) có group {g}, ngoài 1..{ParamSchema.MaxGroupId}", i);
                            break;
                        }
                if (ColorChannel.HasChannelParam(o) && !ColorChannel.TryRead(o, out _))
                    Add(IssueSeverity.Error, $"Object #{i} ({o.Type}) có channel không hợp lệ: phải là số 1..{ColorChannel.MaxUser} hoặc {string.Join("|", ColorChannel.SpecialNames)}", i);
                // Trùng hoàn toàn (cùng loại, cùng vị trí, cùng góc) là vô nghĩa. Trigger thì được chồng
                // (mỗi cái mang tham số riêng, ví dụ đổi màu nền và màu sàn cùng lúc). Trang trí chồng nhiều lớp là bình thường.
                if (ObjectRegistry.CategoryOf(o.Type) == ObjectCategory.Script || ObjectRegistry.IsDecoration(o.Type)) continue;
                var key = (o.Type, (int)Math.Round(o.X * 100), (int)Math.Round(o.Y * 100), (int)Math.Round(o.Rot));
                if (!seen.Add(key))
                    Add(IssueSeverity.Warning, $"Object #{i} ({o.Type}) trùng vị trí ({o.X}, {o.Y}) với object khác", i);
            }
            if (limits != null && triggerCount > limits.MaxTriggers)
                Add(IssueSeverity.Error, $"Level có {triggerCount} trigger, tối đa {limits.MaxTriggers}");

            // Trigger cần group đích có thật (trừ Color, Pulse, Camera vốn tác động lên nền/camera).
            var groups = new HashSet<int>();
            foreach (var o in level.Objects)
                if (o.GroupIds != null) foreach (int g in o.GroupIds) groups.Add(g);
            for (int i = 0; i < level.Objects.Count; i++)
            {
                var o = level.Objects[i];
                if (!EditorQueries.TargetsGroup(o.Type)) continue;
                // Count cần item để đếm; thiếu thì không bao giờ đạt.
                if (o.Type == ObjectType.TriggerCount && (int)o.GetFloat("item", 0f) <= 0)
                    Add(IssueSeverity.Warning, $"Object #{i} (TriggerCount) thiếu tham số item: không bao giờ kích hoạt", i);
                // Random có hai group đích (target1 khi trúng, target2 khi trượt); chỉ kiểm tra group đã đặt.
                if (o.Type == ObjectType.TriggerRandom || o.Type == ObjectType.TriggerItemCompare)
                {
                    foreach (string key in EditorQueries.GroupKeys(o.Type))
                    {
                        int g = (int)o.GetFloat(key, 0f);
                        if (g > 0 && !groups.Contains(g))
                            Add(IssueSeverity.Warning, $"Object #{i} ({o.Type}) có {key} trỏ tới group {g} không có object nào", i);
                    }
                    if ((int)o.GetFloat("target1", 0f) <= 0 && (int)o.GetFloat("target2", 0f) <= 0)
                        Add(IssueSeverity.Warning, $"Object #{i} ({o.Type}) thiếu cả target1 lẫn target2", i);
                    continue;
                }
                // Sequence và Advanced Random mang danh sách g1..g6 (0 = bỏ trống): cần ít nhất một group, group đã đặt phải có thật.
                if (EditorQueries.TargetsGroupList(o.Type))
                {
                    bool any = false;
                    foreach (string key in EditorQueries.GroupKeys(o.Type))
                    {
                        int g = (int)o.GetFloat(key, 0f);
                        if (g <= 0) continue;
                        any = true;
                        if (!groups.Contains(g))
                            Add(IssueSeverity.Warning, $"Object #{i} ({o.Type}) có {key} trỏ tới group {g} không có object nào", i);
                    }
                    if (!any) Add(IssueSeverity.Warning, $"Object #{i} ({o.Type}) chưa đặt group nào (g1..g6)", i);
                    continue;
                }
                // Time Event cần một trigger Time cùng mã timer để khởi động bộ đếm, không thì không bao giờ chạy.
                if (o.Type == ObjectType.TriggerTimeEvent)
                {
                    int timer = (int)o.GetFloat("timer", 1f);
                    bool started = false;
                    foreach (var other in level.Objects)
                        if (other.Type == ObjectType.TriggerTime && (int)other.GetFloat("timer", 1f) == timer) { started = true; break; }
                    if (!started)
                        Add(IssueSeverity.Warning, $"Object #{i} (TriggerTimeEvent) dùng timer {timer} nhưng không có Trigger Time nào khởi động: không bao giờ kích hoạt", i);
                }
                int target = (int)o.GetFloat("target", 0f);
                if (target <= 0) Add(IssueSeverity.Warning, $"Object #{i} ({o.Type}) thiếu tham số target (group đích)", i);
                else if (!groups.Contains(target)) Add(IssueSeverity.Warning, $"Object #{i} ({o.Type}) trỏ tới group {target} không có object nào", i);

                // Move tới đích: dest và center (0 = không dùng) nếu có đặt thì phải có thật.
                if (o.Type == ObjectType.TriggerMove)
                {
                    foreach (string key in new[] { "dest", "center" })
                    {
                        int g = (int)o.GetFloat(key, 0f);
                        if (g > 0 && !groups.Contains(g))
                            Add(IssueSeverity.Warning, $"Object #{i} ({o.Type}) có {key} trỏ tới group {g} không có object nào", i);
                    }
                    continue;
                }

                // Rotate/Scale: center (0 = tâm riêng) và Follow: follow là group tham chiếu, phải có thật.
                // Keyframe không có điểm nào thì đứng yên. Area Rotate dùng center như Rotate; Advanced Follow dùng follow như Follow.
                if (o.Type == ObjectType.TriggerKeyframe && !o.HasParam("x1") && !o.HasParam("y1"))
                    Add(IssueSeverity.Warning, $"Object #{i} ({o.Type}) chưa đặt điểm nào (x1, y1): không có chuyển động", i);
                bool followLike = o.Type == ObjectType.TriggerFollow || o.Type == ObjectType.TriggerAdvancedFollow;
                string refKey = followLike ? "follow"
                    : o.Type == ObjectType.TriggerRotate || o.Type == ObjectType.TriggerScale || o.Type == ObjectType.TriggerAreaRotate ? "center" : null;
                if (refKey == null) continue;
                int refGroup = (int)o.GetFloat(refKey, 0f);
                if (refGroup > 0 && !groups.Contains(refGroup))
                    Add(IssueSeverity.Warning, $"Object #{i} ({o.Type}) có {refKey} trỏ tới group {refGroup} không có object nào", i);
                else if (followLike && refGroup <= 0)
                    Add(IssueSeverity.Warning, $"Object #{i} ({o.Type}) thiếu tham số follow (group tham chiếu)", i);
                else if (followLike && refGroup == target)
                    Add(IssueSeverity.Warning, $"Object #{i} ({o.Type}) có follow trùng target: không có chuyển động", i);
            }

            // Collision: mỗi mã khối (khác 0 = người chơi) cần có Collision Block mang mã đó, không thì không bao giờ chạm.
            var blockIds = new HashSet<int>();
            foreach (var o in level.Objects)
                if (o.Type == ObjectType.CollisionBlock) blockIds.Add((int)o.GetFloat("blockId", 0f));
            for (int i = 0; i < level.Objects.Count; i++)
            {
                var o = level.Objects[i];
                if (o.Type != ObjectType.TriggerCollision) continue;
                int a = (int)o.GetFloat("blockA", 0f), b = (int)o.GetFloat("blockB", 0f);
                if (a == b)
                    Add(IssueSeverity.Warning, $"Object #{i} (TriggerCollision) có blockA = blockB = {a}: không bao giờ kích hoạt", i);
                else
                {
                    if (a != 0 && !blockIds.Contains(a)) Add(IssueSeverity.Warning, $"Object #{i} (TriggerCollision) có blockA = {a} không có Collision Block nào", i);
                    if (b != 0 && !blockIds.Contains(b)) Add(IssueSeverity.Warning, $"Object #{i} (TriggerCollision) có blockB = {b} không có Collision Block nào", i);
                }
            }

            int secretCoins = 0;
            foreach (var o in level.Objects)
                if (o.Type == ObjectType.Coin) secretCoins++;
            if (secretCoins > MaxSecretCoins)
                Add(IssueSeverity.Warning, $"Level có {secretCoins} xu bí mật, game gốc chỉ có tối đa {MaxSecretCoins}");

            int cycle = FindSpawnCycle(level);
            if (cycle >= 0)
                Add(IssueSeverity.Error, $"Object #{cycle} (TriggerSpawn) nằm trong vòng Spawn gọi lẫn nhau (A gọi B gọi A)", cycle);

            if (finishCount == 0)
                Add(IssueSeverity.Error, "Level không có cột kết thúc (FinishLine)");
            else if (finishCount > 1)
                Add(IssueSeverity.Error, $"Level có {finishCount} cột kết thúc");
            return issues;
        }

        /// <summary>
        /// Tìm vòng Spawn (FDD 8): trigger Spawn A gọi group chứa Spawn B, B gọi group chứa A... Trả về chỉ số
        /// một trigger trong vòng, hoặc -1.
        /// </summary>
        public static int FindSpawnCycle(LevelData level)
        {
            var spawns = new List<int>();
            for (int i = 0; i < level.Objects.Count; i++)
                if (level.Objects[i].Type == ObjectType.TriggerSpawn) spawns.Add(i);
            if (spawns.Count == 0) return -1;

            // Spawn A → mọi Spawn thuộc group đích của A.
            var edges = new Dictionary<int, List<int>>();
            foreach (int a in spawns)
            {
                int target = (int)level.Objects[a].GetFloat("target", 0f);
                var list = new List<int>();
                foreach (int b in spawns)
                {
                    var ids = level.Objects[b].GroupIds;
                    if (target > 0 && ids != null && Array.IndexOf(ids, target) >= 0) list.Add(b);
                }
                edges[a] = list;
            }
            // DFS ba màu, không đệ quy (level độc có thể có chuỗi rất dài).
            var color = new Dictionary<int, byte>();
            foreach (int start in spawns)
            {
                if (color.ContainsKey(start)) continue;
                var stack = new Stack<(int node, int next)>();
                stack.Push((start, 0));
                color[start] = 1;
                while (stack.Count > 0)
                {
                    var (node, next) = stack.Pop();
                    var outs = edges[node];
                    if (next < outs.Count)
                    {
                        stack.Push((node, next + 1));
                        int m = outs[next];
                        if (!color.TryGetValue(m, out byte c)) { color[m] = 1; stack.Push((m, 0)); }
                        else if (c == 1) return m;
                    }
                    else color[node] = 2;
                }
            }
            return -1;
        }
    }
}
