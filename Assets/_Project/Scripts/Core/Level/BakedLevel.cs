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
        /// <summary>Portal form / Dual bật: Free Mode của GD 2.2 (bỏ đáy và trần vùng chơi).</summary>
        public bool FreeMode;
        /// <summary>Dữ liệu dốc (chỉ dùng khi Category = Slope).</summary>
        public SlopeTriangle Slope;

        // ---- Trigger (Category = Script), đọc từ params của object nguồn ----
        /// <summary>Group đích (tham số "target").</summary>
        public int TargetGroup;
        /// <summary>Move: độ dời (block).</summary>
        public float MoveX;
        public float MoveY;
        /// <summary>Move cộng thêm độ dời của người chơi theo trục X / Y trong suốt thời gian chạy (GD: lock to player).</summary>
        public bool LockX, LockY;
        /// <summary>Move tới group đích (tham số "dest", 0 = Move theo dx / dy): group target dời sao cho tâm (CenterGroup hoặc object đầu) trùng object đầu của dest.</summary>
        public int DestGroup;
        /// <summary>Move tới group đích: 0 cả hai trục, 1 chỉ X, 2 chỉ Y.</summary>
        public byte DestAxis;
        /// <summary>Thời lượng (giây) của Move/Color/Alpha/Camera.</summary>
        public float Duration;
        /// <summary>Spawn: độ trễ (giây).</summary>
        public float Delay;
        /// <summary>Move: mã easing, xem <see cref="Ease"/> (0 tuyến tính, 1 in-out, 2 easeIn, 3 easeOut).</summary>
        public byte Easing;
        /// <summary>Move: số mũ của easeIn/easeOut.</summary>
        public float Rate;
        /// <summary>Tham số "noTouch": vẫn vẽ nhưng không va chạm; <see cref="Category"/> đã bị hạ về None khi bake.</summary>
        public bool NoTouch;
        /// <summary>Toggle: bật (true) hay tắt group.</summary>
        public bool On;
        /// <summary>Orb Toggle, Touch, Collision: tham số "mode" = spawn (gọi trigger trong group) thay vì toggle (hiện/ẩn group).</summary>
        public bool SpawnMode;
        /// <summary>Touch: tham số "holdMode", thả nút thì làm ngược lại (Toggle đặt group về !On).</summary>
        public bool Hold;
        /// <summary>Touch: tham số "dualMode", chỉ hoạt động khi đang dual.</summary>
        public bool DualOnly;
        /// <summary>Collision: tham số "onExit", kích hoạt lúc hai khối thôi chạm thay vì lúc bắt đầu chạm.</summary>
        public bool OnExit;
        /// <summary>Collision Block: mã khối (tham số "blockId").</summary>
        public int BlockId;
        /// <summary>Collision: mã hai khối cần theo dõi (blockA, blockB). 0 = người chơi.</summary>
        public int BlockA;
        public int BlockB;
        /// <summary>Chỉ chạy khi được Spawn gọi, không kích hoạt theo x.</summary>
        public bool SpawnOnly;
        /// <summary>Trigger chạy khi người chơi chạm vào chính nó (tham số "touch"), một lần, không theo x.</summary>
        public bool TouchOnly;
        /// <summary>Object bắt đầu ở trạng thái ẩn (tham số "hidden"), hiện ra bằng Toggle.</summary>
        public bool StartHidden;

        // ---- Trigger chuyển động (E16) ----
        /// <summary>Rotate: góc xoay (độ, dương = theo chiều kim đồng hồ như Rot của object).</summary>
        public float Degrees;
        /// <summary>Scale: hệ số phóng (tham số "factor").</summary>
        public float Factor;
        /// <summary>Rotate, Scale: group làm tâm quay/phóng (tham số "center"), 0 = mỗi object quanh tâm riêng.</summary>
        public int CenterGroup;
        /// <summary>Follow: group được theo dõi (tham số "follow").</summary>
        public int FollowGroup;
        /// <summary>Follow: hệ số nhân độ dời theo x và y.</summary>
        public float XMod;
        public float YMod;
        /// <summary>Rotate: tham số "lockRot", object quay quanh tâm nhưng không tự xoay.</summary>
        public bool LockRot;
        /// <summary>Shake: biên độ (0..50) và chu kỳ lấy mẫu (giây, 0 = mặc định).</summary>
        public float Strength;
        public float Interval;

        // ---- Item, Count, Random (E18) ----
        /// <summary>Item pickup, Count: mã item (tham số "item"), 0 = chưa đặt.</summary>
        public int Item;
        /// <summary>Item pickup: số lượng cộng thêm mỗi lần nhặt ("amount"). Count: số item cần đạt ("count"). Luôn ≥ 1.</summary>
        public int Count;
        /// <summary>Random: xác suất trúng (0..100, tham số "chance"); trúng thì spawn <see cref="TargetGroup"/> (target1), trượt thì <see cref="TargetGroup2"/> (target2).</summary>
        public float Chance;
        public int TargetGroup2;

        // ---- Điều khiển player, Instant, Stop (giai đoạn 4) ----
        /// <summary>Player Control: dừng nhảy / dừng chạy ngang (tham số "stopJump", "stopMove").</summary>
        public bool StopJump, StopMove;
        /// <summary>Count, Collision: tham số "instant", kiểm tra một lần khi icon đi qua x thay vì theo dõi suốt level.</summary>
        public bool Instant;
        /// <summary>Stop: 0 dừng hẳn, 1 tạm dừng, 2 tiếp tục (tham số "mode" = stop | pause | resume).</summary>
        public byte StopMode;

        // ---- Hệ item (giai đoạn 5) ----
        /// <summary>Item Edit: 0 đặt, 1 cộng, 2 trừ, 3 nhân, 4 chia. Item Compare: 0 ==, 1 !=, 2 &gt;, 3 &gt;=, 4 &lt;, 5 &lt;= (tham số "op").</summary>
        public byte ItemOp;
        /// <summary>Item Edit: giá trị ("value"). Item Compare: hằng số vế phải khi <see cref="ItemB"/> = 0.</summary>
        public int ItemValue;
        /// <summary>Item Compare: mã item vế phải ("itemB"), 0 = dùng hằng số <see cref="ItemValue"/>.</summary>
        public int ItemB;
        /// <summary>Item Persistent: bật (true) hay tắt giữ giá trị qua lần chết (tham số "persistent").</summary>
        public bool Persistent;

        // ---- Logic thời gian và ngẫu nhiên (giai đoạn 6) ----
        /// <summary>Time, Time Event, Time Control: mã bộ đếm giờ (tham số "timer").</summary>
        public int TimerId;
        /// <summary>Chỉ số dày đặc của bộ đếm giờ trong <see cref="BakedLevel.TimerCount"/>; BakedLevel gán khi dựng.</summary>
        public int TimerSlot;
        /// <summary>Time: giờ bắt đầu ("start"). Time Event: giờ kích hoạt ("time"), tính bằng giây mô phỏng.</summary>
        public float TimeValue;
        /// <summary>Time: tốc độ chạy của bộ đếm ("mult").</summary>
        public float TimeMult;
        /// <summary>Time: giờ dừng hẳn ("stop"), 0 = không dừng.</summary>
        public float TimeStop;
        /// <summary>Time Control: true tạm dừng, false chạy tiếp (tham số "pause").</summary>
        public bool Halt;
        /// <summary>Sequence, Advanced Random: các group trong g1..g6 (đã bỏ ô trống).</summary>
        public int[] Targets;
        /// <summary>Advanced Random: trọng số tương ứng từng phần tử của <see cref="Targets"/>.</summary>
        public float[] Weights;
        /// <summary>Sequence: 0 dừng khi hết dãy, 1 quay lại đầu, 2 lặp group cuối (tham số "mode").</summary>
        public byte SeqMode;

        // ---- Chuyển động nâng cao (giai đoạn 7) ----
        /// <summary>Area Move, Area Rotate, Advanced Follow: tầm ảnh hưởng/khoảng dừng tính bằng block ("range"). 0 = không giới hạn (Advanced Follow: bám sát).</summary>
        public float Range;
        /// <summary>Area Rotate: tốc độ quay độ/s ("speed"). Advanced Follow: tốc độ tối đa block/s ("speed").</summary>
        public float Speed;
        /// <summary>Advanced Follow: gia tốc block/s² ("accel"); 0 = đạt tốc độ tối đa ngay.</summary>
        public float Accel;
        /// <summary>Keyframe: true thì sau điểm cuối quay về điểm xuất phát rồi lặp lại đến khi bị Stop ("loop").</summary>
        public bool Loop;
        /// <summary>Keyframe: các điểm đi qua, xen kẽ x,y (block, độ dời từ vị trí lúc kích hoạt); x1,y1..x6,y6.</summary>
        public float[] Path;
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
        /// <summary>Trigger Touch: luôn theo dõi nút bấm, không chạy theo x.</summary>
        public readonly int[] TouchTriggers;
        /// <summary>Trigger vị trí có touch=true: chạy một lần khi người chơi chạm vào hộp của nó, không chạy theo x.</summary>
        public readonly int[] TouchActivated;
        /// <summary>Trigger Collision: luôn theo dõi va chạm, không chạy theo x.</summary>
        public readonly int[] CollisionTriggers;
        /// <summary>Các Collision Block.</summary>
        public readonly int[] CollisionBlocks;
        /// <summary>Xu bí mật và xu người dùng.</summary>
        public readonly int[] Coins;
        /// <summary>Vật phẩm đếm (<see cref="ObjectType.ItemPickup"/>).</summary>
        public readonly int[] Items;
        /// <summary>Trigger Count: luôn theo dõi bộ đếm item, không chạy theo x.</summary>
        public readonly int[] CountTriggers;
        /// <summary>Trigger On Death: chạy lúc người chơi chết, không chạy theo x.</summary>
        public readonly int[] DeathTriggers;
        /// <summary>Trigger Time Event: luôn theo dõi bộ đếm giờ, không chạy theo x.</summary>
        public readonly int[] TimeEvents;
        /// <summary>Số bộ đếm giờ khác nhau trong level (Time, Time Event, Time Control dùng chung mã).</summary>
        public readonly int TimerCount;
        readonly Dictionary<int, int> _timerSlots = new Dictionary<int, int>();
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

            // Group bị Move, Rotate, Scale hay Follow thì mọi object trong group là động.
            IsDynamic = new bool[objects.Length];
            for (int i = 0; i < objects.Length; i++)
                if (IsMotionTrigger(objects[i].Type) && Groups.TryGetValue(objects[i].TargetGroup, out var moved))
                    foreach (int m in moved) IsDynamic[m] = true;
            var dyn = new List<int>[8];
            for (int c = 0; c < dyn.Length; c++) dyn[c] = new List<int>();
            for (int i = 0; i < objects.Length; i++)
                if (IsDynamic[i]) dyn[(int)objects[i].Category].Add(i);
            DynamicByCategory = new int[dyn.Length][];
            for (int c = 0; c < dyn.Length; c++) DynamicByCategory[c] = dyn[c].ToArray();

            var xt = new List<int>();
            var touch = new List<int>();
            var touchAct = new List<int>();
            var collision = new List<int>();
            var blocks = new List<int>();
            var coins = new List<int>();
            var items = new List<int>();
            var counts = new List<int>();
            var deaths = new List<int>();
            var timeEvents = new List<int>();
            for (int i = 0; i < objects.Length; i++)
            {
                switch (objects[i].Type)
                {
                    case ObjectType.TriggerTimeEvent: timeEvents.Add(i); AssignTimerSlot(ref objects[i]); continue;
                    case ObjectType.TriggerTime:
                    case ObjectType.TriggerTimeControl: AssignTimerSlot(ref objects[i]); break;
                    case ObjectType.ItemPickup: items.Add(i); continue;
                    case ObjectType.TriggerCount:
                        if (objects[i].Instant) break; // Instant Count chạy theo x như trigger vị trí
                        counts.Add(i); continue;
                    case ObjectType.TriggerOnDeath: deaths.Add(i); continue;
                    case ObjectType.TriggerTouch: touch.Add(i); continue;
                    case ObjectType.TriggerCollision:
                        if (objects[i].Instant) break; // Instant Collision chạy theo x
                        collision.Add(i); continue;
                    case ObjectType.CollisionBlock: blocks.Add(i); continue;
                    case ObjectType.Coin:
                    case ObjectType.CoinUser: coins.Add(i); continue;
                }
                if (objects[i].Category != ObjectCategory.Script) continue;
                if (objects[i].TouchOnly) touchAct.Add(i);
                else if (!objects[i].SpawnOnly) xt.Add(i);
            }
            XTriggers = xt.ToArray();
            TouchTriggers = touch.ToArray();
            TouchActivated = touchAct.ToArray();
            CollisionTriggers = collision.ToArray();
            CollisionBlocks = blocks.ToArray();
            Coins = coins.ToArray();
            Items = items.ToArray();
            CountTriggers = counts.ToArray();
            DeathTriggers = deaths.ToArray();
            TimeEvents = timeEvents.ToArray();
            TimerCount = _timerSlots.Count;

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

        void AssignTimerSlot(ref BakedObject o)
        {
            if (!_timerSlots.TryGetValue(o.TimerId, out int slot))
            {
                slot = _timerSlots.Count;
                _timerSlots.Add(o.TimerId, slot);
            }
            o.TimerSlot = slot;
        }

        /// <summary>Chỉ số dày đặc của bộ đếm giờ theo mã; -1 nếu level không có trigger nào dùng mã đó.</summary>
        public int TimerSlotOf(int timerId) => _timerSlots.TryGetValue(timerId, out int slot) ? slot : -1;

        /// <summary>Trigger làm object của group đích đổi vị trí, góc hay cỡ khi chạy.</summary>
        public static bool IsMotionTrigger(ObjectType t)
            => t == ObjectType.TriggerMove || t == ObjectType.TriggerRotate || t == ObjectType.TriggerScale || t == ObjectType.TriggerFollow
               || t == ObjectType.TriggerFollowPlayerY || t == ObjectType.TriggerAreaMove || t == ObjectType.TriggerAreaRotate
               || t == ObjectType.TriggerAdvancedFollow || t == ObjectType.TriggerKeyframe;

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
