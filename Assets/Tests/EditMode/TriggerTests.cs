using System.Collections.Generic;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Trigger tập con (GDD 5.5): Move, Toggle, Spawn tác động va chạm; Color/Pulse/Camera phát sự kiện.</summary>
    public class TriggerTests
    {
        static LevelObject Obj(ObjectType t, float x, float y, int[] groups = null, Dictionary<string, object> p = null)
            => new LevelObject(t, x, y) { GroupIds = groups ?? new int[0], Params = p };

        static Dictionary<string, object> P(params (string k, object v)[] kv)
        {
            var d = new Dictionary<string, object>();
            foreach (var (k, v) in kv) d[k] = v is int i ? (double)i : v is float f ? (double)f : v;
            return d;
        }

        static int ScriptEvents(GameSimulation sim, List<int> into)
        {
            int n = 0;
            for (int e = 0; e < sim.Events.Count; e++)
                if (sim.Events[e].Type == SimEventType.Script) { n++; into?.Add(sim.Events[e].Object); }
            sim.Events.Clear();
            return n;
        }

        [Test]
        public void Move_Trigger_Moves_Group_Exactly()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.Block, 20.5f, 5.5f, new[] { 1 }));
            level.Objects.Add(Obj(ObjectType.TriggerMove, 2f, 0f, null, P(("target", 1), ("dx", 3), ("dy", -2), ("duration", 0.5))));
            var sim = TestUtil.Sim(level);
            int block = System.Array.FindIndex(sim.Level.Objects, o => o.Type == ObjectType.Block);
            Assert.That(sim.Level.IsDynamic[block], Is.True);

            TestUtil.Run(sim, TestUtil.Seconds(0.45f), TickInput.None); // trigger chạy ở x = 2 (≈0.19 s)
            Assert.That(sim.OffsetY(block), Is.LessThan(0f).And.GreaterThan(-2f), "đang di chuyển");
            TestUtil.Run(sim, TestUtil.Seconds(0.5f), TickInput.None);
            Assert.That(sim.OffsetX(block), Is.EqualTo(3f).Within(1e-4f));
            Assert.That(sim.OffsetY(block), Is.EqualTo(-2f).Within(1e-4f));
            Assert.That(sim.BoundsOf(block).MinY, Is.EqualTo(3f).Within(1e-4f));
        }

        [Test]
        public void Move_Trigger_Opens_Gate_Collision_Follows()
        {
            // Cổng cao 3 chặn đường ở x = 20; trigger ở x = 5 nâng cổng lên 4 block.
            LevelData Gate(bool withTrigger)
            {
                var level = TestUtil.Flat();
                for (int y = 0; y < 3; y++)
                    level.Objects.Add(Obj(ObjectType.Block, 20.5f, y + 0.5f, new[] { 7 }));
                if (withTrigger)
                    level.Objects.Add(Obj(ObjectType.TriggerMove, 5f, 0f, null, P(("target", 7), ("dy", 4), ("duration", 0.5), ("easing", "inOut"))));
                return level;
            }
            var closed = TestUtil.Sim(Gate(false));
            TestUtil.Run(closed, TestUtil.Seconds(2.5f), TickInput.None);
            Assert.That(closed.Status, Is.EqualTo(SimStatus.Dead));

            var open = TestUtil.Sim(Gate(true));
            TestUtil.Run(open, TestUtil.Seconds(2.5f), TickInput.None);
            Assert.That(open.Status, Is.EqualTo(SimStatus.Running), "Cổng đã mở: chạy qua an toàn");
        }

        [Test]
        public void Toggle_Off_Removes_Hazard()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.Spike, 15.5f, 0.5f, new[] { 2 }));
            level.Objects.Add(Obj(ObjectType.TriggerToggle, 4f, 0f, null, P(("target", 2), ("on", false))));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(2f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
        }

        [Test]
        public void Toggle_On_Reveals_Hidden_Block()
        {
            var level = TestUtil.Flat();
            var hidden = Obj(ObjectType.Block, 15.5f, 0.5f, new[] { 3 }, P(("hidden", true)));
            level.Objects.Add(hidden);
            var noTrigger = TestUtil.Sim(level);
            TestUtil.Run(noTrigger, TestUtil.Seconds(2f), TickInput.None);
            Assert.That(noTrigger.Status, Is.EqualTo(SimStatus.Running), "Block ẩn không chặn");

            level.Objects.Add(Obj(ObjectType.TriggerToggle, 4f, 0f, null, P(("target", 3), ("on", true))));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(2f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead), "Toggle bật làm block hiện ra và chặn");
        }

        [Test]
        public void Spawn_Fires_Spawn_Only_Triggers_After_Delay()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.TriggerSpawn, 2f, 0f, null, P(("target", 5), ("delay", 0.5))));
            // Trigger chỉ chạy khi được spawn, đặt rất xa để không kích hoạt theo x.
            level.Objects.Add(Obj(ObjectType.TriggerPulse, 4000f, 0f, new[] { 5 }, P(("spawnOnly", true))));
            var sim = TestUtil.Sim(level);
            var fired = new List<int>();
            int pulseTick = -1, spawnTick = -1;
            for (int t = 1; t <= TestUtil.Seconds(1.5f); t++)
            {
                sim.Step(TickInput.None);
                var before = fired.Count;
                ScriptEvents(sim, fired);
                for (int k = before; k < fired.Count; k++)
                {
                    var type = sim.Level.Objects[fired[k]].Type;
                    if (type == ObjectType.TriggerSpawn) spawnTick = t;
                    if (type == ObjectType.TriggerPulse) pulseTick = t;
                }
            }
            Assert.That(spawnTick, Is.GreaterThan(0));
            Assert.That(pulseTick - spawnTick, Is.EqualTo(TestUtil.Seconds(0.5f)));
        }

        [Test]
        public void XTriggers_Fire_Once_In_X_Order()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.TriggerColor, 6f, 0f, null, P(("channel", "bg"), ("color", "#FF0000"))));
            level.Objects.Add(Obj(ObjectType.TriggerCamera, 3f, 0f, null, P(("zoom", 1.2))));
            level.Objects.Add(Obj(ObjectType.TriggerPulse, 9f, 0f));
            var sim = TestUtil.Sim(level);
            var fired = new List<int>();
            for (int t = 1; t <= TestUtil.Seconds(1.5f); t++)
            {
                sim.Step(TickInput.None);
                ScriptEvents(sim, fired);
            }
            Assert.That(fired.Count, Is.EqualTo(3));
            Assert.That(sim.Level.Objects[fired[0]].Type, Is.EqualTo(ObjectType.TriggerCamera));
            Assert.That(sim.Level.Objects[fired[1]].Type, Is.EqualTo(ObjectType.TriggerColor));
            Assert.That(sim.Level.Objects[fired[2]].Type, Is.EqualTo(ObjectType.TriggerPulse));
        }

        [Test]
        public void Snapshot_Restore_Mid_Move_Is_Deterministic()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.Block, 30.5f, 3.5f, new[] { 1 }));
            level.Objects.Add(Obj(ObjectType.TriggerMove, 2f, 0f, null, P(("target", 1), ("dy", 3), ("duration", 1.0))));
            level.Objects.Add(Obj(ObjectType.TriggerSpawn, 3f, 0f, null, P(("target", 9), ("delay", 0.8))));
            level.Objects.Add(Obj(ObjectType.TriggerToggle, 5000f, 0f, new[] { 9 }, P(("target", 1), ("spawnOnly", true))));
            var sim = TestUtil.Sim(level);
            int block = System.Array.FindIndex(sim.Level.Objects, o => o.Type == ObjectType.Block);
            TestUtil.Run(sim, TestUtil.Seconds(0.5f), TickInput.None);
            var snap = sim.Capture();
            TestUtil.Run(sim, TestUtil.Seconds(1.5f), TickInput.None);
            float y1 = sim.OffsetY(block);
            bool h1 = sim.IsHidden(block);

            sim.Restore(snap);
            TestUtil.Run(sim, TestUtil.Seconds(1.5f), TickInput.None);
            Assert.That(sim.OffsetY(block), Is.EqualTo(y1));
            Assert.That(sim.IsHidden(block), Is.EqualTo(h1));
            Assert.That(h1, Is.True, "Spawn → Toggle tắt group 1 sau 0.8 s");
        }

        [Test]
        public void Hundreds_Of_Concurrent_Moves_And_Spawns_All_Run()
        {
            // Trước đây hàng đợi cố định 64: Move/Spawn thứ 65 trở đi bị bỏ im lặng.
            const int n = 200;
            var level = TestUtil.Flat();
            for (int i = 0; i < n; i++)
            {
                level.Objects.Add(Obj(ObjectType.Block, 40.5f + i, 8.5f, new[] { 100 + i }));
                level.Objects.Add(Obj(ObjectType.TriggerMove, 2f, 0f, null, P(("target", 100 + i), ("dy", 1), ("duration", 1.0))));
                // Spawn cùng chờ 0.5 s rồi gọi Move nhắm group 1000 + i.
                level.Objects.Add(Obj(ObjectType.Block, 40.5f + i, 12.5f, new[] { 1000 + i }));
                level.Objects.Add(Obj(ObjectType.TriggerSpawn, 2f, 0f, null, P(("target", 5000 + i), ("delay", 0.5))));
                level.Objects.Add(Obj(ObjectType.TriggerMove, 5000f, 0f, new[] { 5000 + i },
                    P(("target", 1000 + i), ("dy", 2), ("duration", 0.2), ("spawnOnly", true))));
            }
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.4f), TickInput.None);
            var snap = sim.Capture(); // giữa chừng: 200 Move đang chạy, 200 Spawn đang chờ
            TestUtil.Run(sim, TestUtil.Seconds(1.6f), TickInput.None);

            void Check()
            {
                for (int k = 0; k < sim.Level.Count; k++)
                {
                    var src = sim.Level.Source.Objects[sim.Level.Objects[k].SourceIndex];
                    if (src.Type != ObjectType.Block) continue;
                    float want = src.GroupIds[0] >= 1000 ? 2f : 1f;
                    Assert.That(sim.OffsetY(k), Is.EqualTo(want).Within(1e-4f), $"group {src.GroupIds[0]}");
                }
            }
            Check();
            sim.Restore(snap);
            TestUtil.Run(sim, TestUtil.Seconds(1.6f), TickInput.None);
            Check();
        }

        [Test]
        public void ResetAt_Skips_Triggers_Before_Start()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.TriggerPulse, 5f, 0f));
            level.Objects.Add(Obj(ObjectType.TriggerPulse, 50f, 0f));
            var sim = TestUtil.Sim(level);
            sim.ResetAt(20f);
            var fired = new List<int>();
            for (int t = 1; t <= TestUtil.Seconds(4f); t++) { sim.Step(TickInput.None); ScriptEvents(sim, fired); }
            Assert.That(fired.Count, Is.EqualTo(1));
        }

        [Test]
        public void Validator_Reports_Missing_Target_Group()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.TriggerMove, 2f, 0f, null, P(("target", 42), ("dy", 1))));
            level.Objects.Add(Obj(ObjectType.TriggerToggle, 3f, 0f));
            var issues = LevelValidator.Validate(level);
            Assert.That(issues, Has.Some.Contains("group 42"));
            Assert.That(issues, Has.Some.Contains("thiếu tham số target"));
        }

        [Test]
        public void Triggers_Do_Not_Allocate_In_Step()
        {
#if DASHCLONE_DOTNET
            var level = TestUtil.Flat();
            for (int i = 0; i < 20; i++)
            {
                level.Objects.Add(Obj(ObjectType.Block, 40.5f + i * 3, 4.5f, new[] { 1 }));
                level.Objects.Add(Obj(ObjectType.TriggerMove, 2f + i * 4, 0f, null, P(("target", 1), ("dy", i % 2 == 0 ? 0.5 : -0.5), ("duration", 0.3))));
                level.Objects.Add(Obj(ObjectType.TriggerSpawn, 3f + i * 4, 0f, null, P(("target", 2), ("delay", 0.1))));
            }
            level.Objects.Add(Obj(ObjectType.TriggerPulse, 9000f, 0f, new[] { 2 }, P(("spawnOnly", true))));
            var sim = TestUtil.Sim(level);
            for (int t = 1; t <= 20; t++) sim.Step(TickInput.None);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int t = 21; t <= 2000; t++) { sim.Step(TickInput.None); sim.Events.Clear(); }
            Assert.That(System.GC.GetAllocatedBytesForCurrentThread() - before, Is.EqualTo(0));
#else
            Assert.Pass("Đo ở harness dotnet");
#endif
        }
    }
}
