using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>Object đã bake: hình va chạm thế giới và tham số runtime tính sẵn.</summary>
    public struct BakedObject
    {
        public ObjectType Type;
        public ObjectCategory Category;
        public ZoneFlags Zone;
        public Shape Shape;
        public float X;
        public float Y;
        /// <summary>Chỉ số trong <see cref="LevelData.Objects"/> gốc.</summary>
        public int SourceIndex;
        /// <summary>Cho phép kích hoạt lặp (Multi-Activate).</summary>
        public bool Multi;
        /// <summary>Tùy chọn Reverse của pad/orb.</summary>
        public bool Reverse;
        /// <summary>Dash orb: hướng bay (radian, 0 = sang phải, dương = hướng lên).</summary>
        public float DashAngle;
        /// <summary>Teleport: độ lệch y tới portal ra.</summary>
        public float TeleportDy;
        /// <summary>Portal form: đáy vùng chơi đặt tay (NaN = tự tính).</summary>
        public float CorridorBottom;
        /// <summary>Dữ liệu dốc (chỉ dùng khi Category = Slope).</summary>
        public SlopeTriangle Slope;

        // ---- Trigger (Category = Script), đọc từ params của object nguồn ----
        /// <summary>Group đích (tham số "target").</summary>
        public int TargetGroup;
        /// <summary>Move: độ dời (block).</summary>
        public float MoveX;
        public float MoveY;
        /// <summary>Thời lượng (giây) của Move/Color/Alpha/Camera.</summary>
        public float Duration;
        /// <summary>Spawn: độ trễ (giây).</summary>
        public float Delay;
        /// <summary>Move: 0 = tuyến tính, 1 = ease in-out.</summary>
        public byte Easing;
        /// <summary>Toggle: bật (true) hay tắt group.</summary>
        public bool On;
        /// <summary>Chỉ chạy khi được Spawn gọi, không kích hoạt theo x.</summary>
        public bool SpawnOnly;
        /// <summary>Object bắt đầu ở trạng thái ẩn (tham số "hidden"), hiện ra bằng Toggle.</summary>
        public bool StartHidden;
    }

    /// <summary>Level ở dạng chạy được: object sắp theo x, lưới không gian theo nhóm.</summary>
    public sealed class BakedLevel
    {
        public readonly LevelData Source;
        public readonly BakedObject[] Objects;
        public readonly SpatialGrid Solids;
        public readonly SpatialGrid Slopes;
        public readonly SpatialGrid Hazards;
        public readonly SpatialGrid Triggers;
        public readonly SpatialGrid Zones;
        /// <summary>Object bị trigger Move tác động: không nằm trong lưới tĩnh, được duyệt riêng.</summary>
        public readonly bool[] IsDynamic;
        /// <summary>Object động theo từng loại (chỉ số theo ObjectCategory).</summary>
        public readonly int[][] DynamicByCategory;
        /// <summary>Group ID → chỉ số object (tăng dần).</summary>
        public readonly Dictionary<int, int[]> Groups;
        /// <summary>Trigger kích hoạt theo x, sắp theo x.</summary>
        public readonly int[] XTriggers;
        public readonly float FinishX;
        public readonly bool HasFinish;
        public readonly float LastObjectX;

        public BakedLevel(LevelData source, BakedObject[] objects, float finishX, bool hasFinish, float lastObjectX)
        {
            Source = source;
            Objects = objects;
            FinishX = finishX;
            HasFinish = hasFinish;
            LastObjectX = lastObjectX;

            Groups = BuildGroups(source, objects);

            // Group bị Move thì mọi object trong group là động.
            IsDynamic = new bool[objects.Length];
            for (int i = 0; i < objects.Length; i++)
                if (objects[i].Type == ObjectType.TriggerMove && Groups.TryGetValue(objects[i].TargetGroup, out var moved))
                    foreach (int m in moved) IsDynamic[m] = true;
            var dyn = new List<int>[8];
            for (int c = 0; c < dyn.Length; c++) dyn[c] = new List<int>();
            for (int i = 0; i < objects.Length; i++)
                if (IsDynamic[i]) dyn[(int)objects[i].Category].Add(i);
            DynamicByCategory = new int[dyn.Length][];
            for (int c = 0; c < dyn.Length; c++) DynamicByCategory[c] = dyn[c].ToArray();

            var xt = new List<int>();
            for (int i = 0; i < objects.Length; i++)
                if (objects[i].Category == ObjectCategory.Script && !objects[i].SpawnOnly) xt.Add(i);
            XTriggers = xt.ToArray();

            var bounds = new Aabb[objects.Length];
            for (int i = 0; i < objects.Length; i++)
                bounds[i] = objects[i].Shape.Bounds;
            bool[] dynamicFlags = IsDynamic;
            Solids = new SpatialGrid(bounds, i => objects[i].Category == ObjectCategory.Solid && !dynamicFlags[i]);
            Slopes = new SpatialGrid(bounds, i => objects[i].Category == ObjectCategory.Slope && !dynamicFlags[i]);
            Hazards = new SpatialGrid(bounds, i => objects[i].Category == ObjectCategory.Hazard && !dynamicFlags[i]);
            Triggers = new SpatialGrid(bounds, i => objects[i].Category == ObjectCategory.Trigger && !dynamicFlags[i]);
            Zones = new SpatialGrid(bounds, i => objects[i].Category == ObjectCategory.Zone && !dynamicFlags[i]);
        }

        public int Count => Objects.Length;

        static Dictionary<int, int[]> BuildGroups(LevelData source, BakedObject[] objects)
        {
            var tmp = new Dictionary<int, List<int>>();
            for (int i = 0; i < objects.Length; i++)
            {
                var ids = source.Objects[objects[i].SourceIndex].GroupIds;
                if (ids == null) continue;
                foreach (int g in ids)
                {
                    if (!tmp.TryGetValue(g, out var list)) tmp[g] = list = new List<int>();
                    list.Add(i);
                }
            }
            var result = new Dictionary<int, int[]>();
            foreach (var kv in tmp) result[kv.Key] = kv.Value.ToArray();
            return result;
        }

        public int[] GroupMembers(int group) => Groups.TryGetValue(group, out var m) ? m : System.Array.Empty<int>();
    }
}
