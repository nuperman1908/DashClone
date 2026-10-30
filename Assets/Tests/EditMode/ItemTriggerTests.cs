using System.Collections.Generic;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Hệ item mở rộng: Item Edit, Item Compare, Item Persistent, Reset Group.</summary>
    public class ItemTriggerTests
    {
        static LevelData AddWith(LevelData l, ObjectType t, float x, params (string, object)[] kv)
        {
            var d = new Dictionary<string, object>();
            foreach (var (k, v) in kv) d[k] = v;
            l.Objects.Add(new LevelObject(t, x, 0.5f) { Params = d });
            return l;
        }

        static LevelData Edit(LevelData l, float x, string op, double value, double item = 1)
            => AddWith(l, ObjectType.TriggerItemEdit, x, ("item", item), ("op", op), ("value", value));

        static int IndexOf(GameSimulation sim, ObjectType t)
        {
            for (int i = 0; i < sim.Level.Count; i++)
                if (sim.Level.Objects[i].Type == t) return i;
            Assert.Fail("Không có object " + t);
            return -1;
        }

        static GameSimulation RunSim(LevelData level, float seconds)
        {
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(seconds), TickInput.None);
            return sim;
        }

        [Test]
        public void Item_Edit_Applies_All_Operations_In_Order()
        {
            var level = TestUtil.Flat();
            Edit(level, 0.3f, "add", 5);   // 5
            Edit(level, 0.6f, "mul", 3);   // 15
            Edit(level, 0.9f, "sub", 4);   // 11
            Edit(level, 1.2f, "div", 2);   // 5
            Assert.That(RunSim(level, 1f).ItemCount(1), Is.EqualTo(5));

            Edit(level, 4f, "set", 100);
            Assert.That(RunSim(level, 1f).ItemCount(1), Is.EqualTo(100));

            var divZero = Edit(Edit(TestUtil.Flat(), 0.3f, "add", 7), 0.6f, "div", 0);
            Assert.That(RunSim(divZero, 0.5f).ItemCount(1), Is.EqualTo(7), "chia cho 0 giữ nguyên");
        }

        [Test]
        public void Item_Edit_Set_Overrides_Collected_Pickups()
        {
            var level = TestUtil.Flat();
            AddWith(level, ObjectType.ItemPickup, 1f, ("item", 1.0), ("amount", 2.0));
            Edit(level, 3f, "set", 10);
            var sim = RunSim(level, 1f);
            Assert.That(sim.ItemCount(1), Is.EqualTo(10));
            Assert.That(sim.ItemCount(2), Is.EqualTo(0), "item khác không bị ảnh hưởng");
        }

        [Test]
        public void Item_Edit_Feeds_Count_Trigger()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.Block, 30f, 8f) { GroupIds = new[] { 4 } });
            AddWith(level, ObjectType.TriggerCount, 0f, ("item", 1.0), ("target", 4.0), ("count", 5.0), ("activate", false));
            Edit(level, 1f, "add", 5);
            var sim = RunSim(level, 0.6f);
            Assert.That(sim.IsHidden(IndexOf(sim, ObjectType.Block)), Is.True);
        }

        static LevelData CompareLevel(string op, double value, double itemValue)
        {
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.Block, 30f, 8f) { GroupIds = new[] { 6 } });
            level.Objects.Add(new LevelObject(ObjectType.Block, 32f, 8f) { GroupIds = new[] { 8 } });
            // Hai nhánh: nhóm 5 (khi đúng) ẩn khối group 6, nhóm 7 (khi sai) ẩn khối group 8.
            level.Objects.Add(new LevelObject(ObjectType.TriggerToggle, 100f, 0.5f)
                { GroupIds = new[] { 5 }, Params = new Dictionary<string, object> { ["target"] = 6.0, ["on"] = false, ["spawnOnly"] = true } });
            level.Objects.Add(new LevelObject(ObjectType.TriggerToggle, 101f, 0.5f)
                { GroupIds = new[] { 7 }, Params = new Dictionary<string, object> { ["target"] = 8.0, ["on"] = false, ["spawnOnly"] = true } });
            Edit(level, 0.3f, "add", itemValue);
            AddWith(level, ObjectType.TriggerItemCompare, 1f, ("item", 1.0), ("op", op), ("value", value),
                ("target1", 5.0), ("target2", 7.0));
            return level;
        }

        [Test]
        public void Item_Compare_Spawns_True_Or_False_Branch()
        {
            var yes = RunSim(CompareLevel("ge", 3, 3), 1f);
            Assert.That(yes.IsHidden(IndexOfBlock(yes, 30f)), Is.True, "đúng: nhánh target1");
            Assert.That(yes.IsHidden(IndexOfBlock(yes, 32f)), Is.False);

            var no = RunSim(CompareLevel("gt", 3, 3), 1f);
            Assert.That(no.IsHidden(IndexOfBlock(no, 30f)), Is.False);
            Assert.That(no.IsHidden(IndexOfBlock(no, 32f)), Is.True, "sai: nhánh target2");
        }

        static int IndexOfBlock(GameSimulation sim, float x)
        {
            for (int i = 0; i < sim.Level.Count; i++)
                if (sim.Level.Objects[i].Type == ObjectType.Block && System.Math.Abs(sim.Level.Objects[i].X - x) < 0.01f) return i;
            Assert.Fail("Không có block tại x = " + x);
            return -1;
        }

        [Test]
        public void Item_Compare_Can_Compare_Two_Items()
        {
            var level = CompareLevel("eq", 0, 0);
            // Đặt itemB = 2 (đều 0): hai item cùng bằng 0 nên đúng.
            foreach (var o in level.Objects)
                if (o.Type == ObjectType.TriggerItemCompare) o.Params["itemB"] = 2.0;
            var sim = RunSim(level, 1f);
            Assert.That(sim.IsHidden(IndexOfBlock(sim, 30f)), Is.True);
        }

        [Test]
        public void Persistent_Item_Survives_Reset_Until_Cleared()
        {
            LevelData Build(bool persistent)
            {
                var level = TestUtil.Flat();
                if (persistent) AddWith(level, ObjectType.TriggerItemPersistent, 0.3f, ("item", 1.0), ("persistent", true));
                AddWith(level, ObjectType.ItemPickup, 1f, ("item", 1.0), ("amount", 1.0));
                Edit(level, 3f, "add", 7);
                return level;
            }

            var sim = RunSim(Build(true), 1f);
            Assert.That(sim.ItemCount(1), Is.EqualTo(8));
            sim.Reset();
            Assert.That(sim.ItemCount(1), Is.EqualTo(8), "giữ pickup đã nhặt và phần chỉnh tay");
            sim.ClearPersistentItems();
            sim.Reset();
            Assert.That(sim.ItemCount(1), Is.EqualTo(0));

            var plain = RunSim(Build(false), 1f);
            plain.Reset();
            Assert.That(plain.ItemCount(1), Is.EqualTo(0), "không persistent thì về 0");
        }

        [Test]
        public void Snapshot_Restores_Item_Adjustments()
        {
            var level = Edit(TestUtil.Flat(), 0.3f, "add", 5);
            var sim = RunSim(level, 0.5f);
            Assert.That(sim.ItemCount(1), Is.EqualTo(5));
            var snap = sim.Capture();
            sim.Reset();
            Assert.That(sim.ItemCount(1), Is.EqualTo(0));
            sim.Restore(snap);
            Assert.That(sim.ItemCount(1), Is.EqualTo(5));
        }

        [Test]
        public void Reset_Group_Restores_Visibility_And_Position()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.Block, 30f, 8f) { GroupIds = new[] { 3 } });
            AddWith(level, ObjectType.TriggerToggle, 1f, ("target", 3.0), ("on", false));
            AddWith(level, ObjectType.TriggerMove, 1.5f, ("target", 3.0), ("dx", 2.0), ("dy", 0.0), ("duration", 0.1), ("easing", "linear"));
            var hidden = RunSim(level, 0.6f);
            int block = IndexOf(hidden, ObjectType.Block);
            Assert.That(hidden.IsHidden(block), Is.True);
            Assert.That(hidden.OffsetX(block), Is.EqualTo(2f).Within(0.01f));

            AddWith(level, ObjectType.TriggerResetGroup, 6f, ("target", 3.0));
            var reset = RunSim(level, 1f);
            Assert.That(reset.IsHidden(IndexOf(reset, ObjectType.Block)), Is.False);
            Assert.That(reset.OffsetX(IndexOf(reset, ObjectType.Block)), Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void Reset_Group_Makes_Pickups_Collectable_Again()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.ItemPickup, 1f, 0.5f)
                { GroupIds = new[] { 9 }, Params = new Dictionary<string, object> { ["item"] = 1.0, ["amount"] = 1.0 } });
            AddWith(level, ObjectType.TriggerResetGroup, 3f, ("target", 9.0));
            var sim = RunSim(level, 0.6f);
            Assert.That(sim.ItemCount(1), Is.EqualTo(0), "đã nhặt rồi bị Reset Group trả lại");
        }

        [Test]
        public void New_Item_Triggers_Have_Params_And_Palette_Entries()
        {
            foreach (var t in new[] { ObjectType.TriggerItemEdit, ObjectType.TriggerItemCompare, ObjectType.TriggerItemPersistent, ObjectType.TriggerResetGroup })
            {
                Assert.That(EditorPalette.All, Does.Contain(t), t.ToString());
                Assert.That(ObjectRegistry.CategoryOf(t), Is.EqualTo(ObjectCategory.Script));
                Assert.That(ParamSchema.For(t).Count, Is.GreaterThan(0), t.ToString());
            }
            Assert.That(ParamSchema.Find(ObjectType.TriggerItemEdit, "op"), Is.Not.Null);
            Assert.That(EditorQueries.GroupKeys(ObjectType.TriggerItemCompare), Is.EqualTo(new[] { "target1", "target2" }));
        }
    }
}
