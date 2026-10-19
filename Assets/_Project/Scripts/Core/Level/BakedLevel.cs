using System;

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

            var bounds = new Aabb[objects.Length];
            for (int i = 0; i < objects.Length; i++)
                bounds[i] = objects[i].Shape.Bounds;
            Solids = new SpatialGrid(bounds, i => objects[i].Category == ObjectCategory.Solid);
            Slopes = new SpatialGrid(bounds, i => objects[i].Category == ObjectCategory.Slope);
            Hazards = new SpatialGrid(bounds, i => objects[i].Category == ObjectCategory.Hazard);
            Triggers = new SpatialGrid(bounds, i => objects[i].Category == ObjectCategory.Trigger);
            Zones = new SpatialGrid(bounds, i => objects[i].Category == ObjectCategory.Zone);
        }

        public int Count => Objects.Length;
    }
}
