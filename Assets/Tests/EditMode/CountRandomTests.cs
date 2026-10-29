using System.Collections.Generic;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>E18 (FDD_GDObjectEditor): Item, trigger Count, On Death và Random.</summary>
    public class CountRandomTests
    {
        static LevelObject Obj(ObjectType t, float x, float y, int[] groups = null, Dictionary<string, object> p = null)
            => new LevelObject(t, x, y) { GroupIds = groups ?? new int[0], Params = p };

        static Dictionary<string, object> P(params (string k, object v)[] kv)
        {
            var d = new Dictionary<string, object>();
            foreach (var (k, v) in kv) d[k] = v is int i ? (double)i : v is float f ? (double)f : v;
            return d;
        }

        static void ToX(GameSimulation sim, float x)
        {
            for (int i = 0; i < 4000 && sim.Status == SimStatus.Running && sim.Players[0].X < x; i++)
                sim.Step(TickInput.None);
        }

        static int CountEvents(GameSimulation sim, float x, SimEventType type)
        {
            int n = 0;
            for (int i = 0; i < 4000 && sim.Status == SimStatus.Running && sim.Players[0].X < x; i++)
            {
                sim.Step(TickInput.None);
                for (int e = 0; e < sim.Events.Count; e++) if (sim.Events[e].Type == type) n++;
                sim.Events.Clear();
            }
            return n;
        }

        /// <summary>Object baked đầu tiên của group.</summary>
        static int First(GameSimulation sim, int group) => sim.Level.GroupMembers(group)[0];

        /// <summary>Khối trên cao thuộc group, chỉ để đọc trạng thái ẩn/hiện.</summary>
        static void Probe(LevelData level, int group, float x = 40.5f, bool hidden = false)
            => level.Objects.Add(Obj(ObjectType.Block, x, 6.5f, new[] { group }, hidden ? P(("hidden", true)) : null));

        /// <summary>Trigger Toggle chỉ chạy khi được Spawn gọi: đặt group <paramref name="target"/> về <paramref name="on"/>.</summary>
        static void SpawnToggle(LevelData level, int ownGroup, int target, bool on)
            => level.Objects.Add(Obj(ObjectType.TriggerToggle, 1f, 0f, new[] { ownGroup }, P(("target", target), ("on", on), ("spawnOnly", true))));

        static void Pickup(LevelData level, float x, int item, int amount = 1)
            => level.Objects.Add(Obj(ObjectType.ItemPickup, x, 0.5f, null, amount == 1 ? P(("item", item)) : P(("item", item), ("amount", amount))));

        static void Count(LevelData level, int item, int count, int target, bool activate = true, bool spawn = false)
            => level.Objects.Add(Obj(ObjectType.TriggerCount, 1f, 0f, null,
                P(("item", item), ("count", count), ("target", target), ("activate", activate), ("spawn", spawn))));

        // ---- Đăng ký, schema ----

        [Test]
        public void Ids_Registry_Category_And_Palette()
        {
            Assert.That((int)ObjectType.ItemPickup, Is.EqualTo(103));
            Assert.That((int)ObjectType.TriggerCount, Is.EqualTo(205));
            Assert.That((int)ObjectType.TriggerOnDeath, Is.EqualTo(206));
            Assert.That((int)ObjectType.TriggerRandom, Is.EqualTo(207));
            Assert.That(ObjectRegistry.HandlerOf(ObjectType.ItemPickup), Is.Not.Null);
            foreach (var t in new[] { ObjectType.TriggerCount, ObjectType.TriggerOnDeath, ObjectType.TriggerRandom })
                Assert.That(ObjectRegistry.CategoryOf(t), Is.EqualTo(ObjectCategory.Script), t.ToString());
            foreach (var t in new[] { ObjectType.ItemPickup, ObjectType.TriggerCount, ObjectType.TriggerOnDeath, ObjectType.TriggerRandom })
            {
                Assert.That(EditorPalette.All, Does.Contain(t), t.ToString());
                Assert.That(ParamSchema.Help(t), Is.Not.Empty, t.ToString());
            }
        }

        [Test]
        public void ParamSchema_Keys_And_Defaults()
        {
            Assert.That(ParamSchema.For(ObjectType.TriggerCount).Select(d => d.Key), Is.SupersetOf(new[] { "item", "target", "count", "activate", "spawn" }));
            Assert.That(ParamSchema.For(ObjectType.TriggerOnDeath).Select(d => d.Key), Is.SupersetOf(new[] { "target", "on" }));
            Assert.That(ParamSchema.For(ObjectType.TriggerRandom).Select(d => d.Key), Is.SupersetOf(new[] { "chance", "target1", "target2" }));
            Assert.That(ParamSchema.For(ObjectType.ItemPickup).Select(d => d.Key), Does.Contain("item"));
            Assert.That(ParamSchema.Find(ObjectType.TriggerRandom, "chance").Default, Is.EqualTo(50.0));
            Assert.That(ParamSchema.Defaults(ObjectType.ItemPickup), Does.ContainKey("item"));
        }

        // ---- Item và Count ----

        [Test]
        public void Item_Counter_Sums_Amount_And_Ignores_Other_Items()
        {
            var level = TestUtil.Flat();
            Pickup(level, 6.5f, 1);
            Pickup(level, 12.5f, 1, 3);
            Pickup(level, 18.5f, 2);
            var sim = TestUtil.Sim(level);
            Assert.That(sim.Level.Items.Length, Is.EqualTo(3));
            Assert.That(sim.ItemCount(1), Is.EqualTo(0));
            int events = CountEvents(sim, 24f, SimEventType.Item);
            Assert.That(events, Is.EqualTo(3));
            Assert.That(sim.ItemCount(1), Is.EqualTo(4), "1 + amount 3");
            Assert.That(sim.ItemCount(2), Is.EqualTo(1));
            Assert.That(sim.CoinsCollected, Is.EqualTo(0), "item không tính là xu");
        }

        [Test]
        public void Count_Fires_Only_After_Enough_Items()
        {
            var level = TestUtil.Flat();
            Pickup(level, 6.5f, 1);
            Pickup(level, 12.5f, 1);
            Pickup(level, 18.5f, 2); // item khác không góp vào bộ đếm 1
            Probe(level, 1, hidden: true);
            Count(level, item: 1, count: 2, target: 1);
            var sim = TestUtil.Sim(level);
            int probe = First(sim, 1);
            Assert.That(sim.IsHidden(probe), Is.True);
            ToX(sim, 8.5f);
            Assert.That(sim.IsHidden(probe), Is.True, "mới 1/2");
            ToX(sim, 14f);
            Assert.That(sim.IsHidden(probe), Is.False, "đủ 2/2: hiện group");
        }

        [Test]
        public void Count_Not_Reached_Does_Nothing()
        {
            var level = TestUtil.Flat();
            Pickup(level, 6.5f, 1);
            Pickup(level, 12.5f, 2);
            Probe(level, 1, hidden: true);
            Count(level, item: 1, count: 2, target: 1);
            var sim = TestUtil.Sim(level);
            ToX(sim, 25f);
            Assert.That(sim.IsHidden(First(sim, 1)), Is.True);
        }

        [Test]
        public void Count_Activate_False_Hides_And_Fires_Once()
        {
            var level = TestUtil.Flat();
            Pickup(level, 6.5f, 1);
            Probe(level, 1);
            Count(level, item: 1, count: 1, target: 1, activate: false);
            var sim = TestUtil.Sim(level);
            int probe = First(sim, 1);
            Assert.That(sim.IsHidden(probe), Is.False);
            int events = CountEvents(sim, 20f, SimEventType.Script);
            Assert.That(sim.IsHidden(probe), Is.True);
            Assert.That(events, Is.EqualTo(1), "chỉ kích hoạt một lần");
        }

        [Test]
        public void Count_Spawn_Mode_Calls_Triggers_In_Group()
        {
            var level = TestUtil.Flat();
            Pickup(level, 6.5f, 1);
            Probe(level, 1);
            SpawnToggle(level, ownGroup: 5, target: 1, on: false);
            Count(level, item: 1, count: 1, target: 5, spawn: true);
            var sim = TestUtil.Sim(level);
            int probe = First(sim, 1);
            ToX(sim, 4f);
            Assert.That(sim.IsHidden(probe), Is.False);
            ToX(sim, 9f);
            Assert.That(sim.IsHidden(probe), Is.True, "Count spawn group 5, Toggle trong đó ẩn group 1");
        }

        [Test]
        public void Count_And_Item_Are_Restored_By_Checkpoint()
        {
            var level = TestUtil.Flat();
            Pickup(level, 6.5f, 1);
            Pickup(level, 12.5f, 1);
            Probe(level, 1, hidden: true);
            Count(level, item: 1, count: 2, target: 1);
            var sim = TestUtil.Sim(level);
            int probe = First(sim, 1);
            ToX(sim, 8.5f);
            var snap = sim.Capture();
            ToX(sim, 14f);
            Assert.That(sim.IsHidden(probe), Is.False);
            sim.Restore(snap);
            Assert.That(sim.ItemCount(1), Is.EqualTo(1), "item nhặt sau checkpoint bị trả lại");
            Assert.That(sim.IsHidden(probe), Is.True, "hiệu ứng Count bị hoàn tác");
            ToX(sim, 14f);
            Assert.That(sim.IsHidden(probe), Is.False, "nhặt lại thì Count chạy lại");
        }

        // ---- On Death ----

        static LevelData DeathLevel(bool spawn)
        {
            var level = TestUtil.Flat();
            for (int y = 0; y < 3; y++)
                level.Objects.Add(Obj(ObjectType.Block, 30.5f, y + 0.5f));
            Probe(level, 1);
            if (spawn)
            {
                SpawnToggle(level, ownGroup: 5, target: 1, on: false);
                level.Objects.Add(Obj(ObjectType.TriggerOnDeath, 1f, 0f, null, P(("target", 5), ("mode", "spawn"))));
            }
            else
                level.Objects.Add(Obj(ObjectType.TriggerOnDeath, 1f, 0f, null, P(("target", 1), ("on", false))));
            return level;
        }

        [Test]
        public void OnDeath_Hides_Group_Only_When_Player_Dies()
        {
            var sim = TestUtil.Sim(DeathLevel(false));
            int probe = First(sim, 1);
            ToX(sim, 20f);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
            Assert.That(sim.IsHidden(probe), Is.False, "chưa chết: chưa chạy");
            TestUtil.Run(sim, TestUtil.Seconds(10f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
            Assert.That(sim.IsHidden(probe), Is.True);
        }

        [Test]
        public void OnDeath_Spawn_Mode_Fires_Group_Triggers_Immediately()
        {
            var sim = TestUtil.Sim(DeathLevel(true));
            TestUtil.Run(sim, TestUtil.Seconds(10f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
            Assert.That(sim.IsHidden(First(sim, 1)), Is.True);
        }

        [Test]
        public void OnDeath_Effect_Is_Undone_By_Checkpoint()
        {
            var sim = TestUtil.Sim(DeathLevel(false));
            int probe = First(sim, 1);
            ToX(sim, 20f);
            var snap = sim.Capture();
            TestUtil.Run(sim, TestUtil.Seconds(10f), TickInput.None);
            Assert.That(sim.IsHidden(probe), Is.True);
            sim.Restore(snap);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
            Assert.That(sim.IsHidden(probe), Is.False);
        }

        // ---- Random ----

        /// <summary>
        /// <paramref name="n"/> trigger Random cách nhau 2 block; trigger i trúng thì spawn Toggle ẩn probe i (group 200 + i), trượt thì không làm gì.
        /// </summary>
        static LevelData RandomLevel(int n, float chance)
        {
            var level = TestUtil.Flat();
            for (int i = 0; i < n; i++)
            {
                Probe(level, 200 + i, 300f + i);
                SpawnToggle(level, ownGroup: 100 + i, target: 200 + i, on: false);
                level.Objects.Add(Obj(ObjectType.TriggerRandom, 2f + i * 2f, 0f, null,
                    P(("chance", chance), ("target1", 100 + i), ("target2", 0))));
            }
            return level;
        }

        static bool[] Hits(GameSimulation sim, int n)
        {
            var hits = new bool[n];
            for (int i = 0; i < n; i++) hits[i] = sim.IsHidden(First(sim, 200 + i));
            return hits;
        }

        const int Rolls = 40;
        const float RunTo = 2f + Rolls * 2f + 2f;

        [Test]
        public void Random_Chance_0_Never_And_100_Always_Hits()
        {
            var never = TestUtil.Sim(RandomLevel(Rolls, 0f));
            ToX(never, RunTo);
            Assert.That(Hits(never, Rolls).Count(h => h), Is.EqualTo(0));

            var always = TestUtil.Sim(RandomLevel(Rolls, 100f));
            ToX(always, RunTo);
            Assert.That(Hits(always, Rolls).Count(h => h), Is.EqualTo(Rolls));
        }

        [Test]
        public void Random_Chance_50_Is_Mixed_Not_Constant()
        {
            var sim = TestUtil.Sim(RandomLevel(Rolls, 50f));
            ToX(sim, RunTo);
            int hits = Hits(sim, Rolls).Count(h => h);
            Assert.That(hits, Is.InRange(8, Rolls - 8));
        }

        [Test]
        public void Random_Target2_Runs_On_Miss()
        {
            var level = TestUtil.Flat();
            Probe(level, 1);
            Probe(level, 2);
            SpawnToggle(level, ownGroup: 5, target: 1, on: false);
            SpawnToggle(level, ownGroup: 6, target: 2, on: false);
            level.Objects.Add(Obj(ObjectType.TriggerRandom, 2f, 0f, null, P(("chance", 0), ("target1", 5), ("target2", 6))));
            var sim = TestUtil.Sim(level);
            ToX(sim, 6f);
            Assert.That(sim.IsHidden(First(sim, 1)), Is.False, "trượt: không chạy target1");
            Assert.That(sim.IsHidden(First(sim, 2)), Is.True, "trượt: chạy target2");
        }

        [Test]
        public void Random_Is_Deterministic_Across_Runs_Per_Tick()
        {
            var a = TestUtil.Sim(RandomLevel(Rolls, 50f));
            var b = TestUtil.Sim(RandomLevel(Rolls, 50f));
            for (int t = 1; t <= 2200; t++)
            {
                var input = t % 97 == 0 ? TickInput.Press : (t % 97 < 20 ? TickInput.Hold : TickInput.None);
                a.Step(input);
                b.Step(input);
                Assert.That(b.Tick, Is.EqualTo(a.Tick));
                Assert.That(b.Status, Is.EqualTo(a.Status), $"tick {t}");
                Assert.That(b.Players[0], Is.EqualTo(a.Players[0]), $"tick {t}");
            }
            Assert.That(Hits(b, Rolls), Is.EqualTo(Hits(a, Rolls)));
            Assert.That(Hits(a, Rolls).Count(h => h), Is.GreaterThan(0));
        }

        [Test]
        public void Random_Seed_Changes_Outcome()
        {
            var a = TestUtil.Sim(RandomLevel(Rolls, 50f));
            var b = TestUtil.Sim(RandomLevel(Rolls, 50f));
            b.RandomSeed = 12345u;
            ToX(a, RunTo);
            ToX(b, RunTo);
            Assert.That(Hits(b, Rolls), Is.Not.EqualTo(Hits(a, Rolls)));
        }

        [Test]
        public void Random_Replay_After_Checkpoint_Gives_Same_Outcome()
        {
            var sim = TestUtil.Sim(RandomLevel(Rolls, 50f));
            ToX(sim, 30f);
            var snap = sim.Capture();
            ToX(sim, RunTo);
            var first = Hits(sim, Rolls);
            sim.Restore(snap);
            ToX(sim, RunTo);
            Assert.That(Hits(sim, Rolls), Is.EqualTo(first));
        }

        // ---- Validator ----

        [Test]
        public void Validator_Warns_Count_Without_Item_And_Random_Bad_Targets()
        {
            var level = TestUtil.Flat();
            Probe(level, 1);
            level.Objects.Add(Obj(ObjectType.TriggerCount, 1f, 0f, null, P(("target", 1), ("count", 1))));
            int noItem = level.Objects.Count - 1;
            Count(level, item: 1, count: 1, target: 1);
            int okCount = level.Objects.Count - 1;
            level.Objects.Add(Obj(ObjectType.TriggerRandom, 2f, 0f, null, P(("chance", 50), ("target1", 1), ("target2", 77))));
            int badRandom = level.Objects.Count - 1;
            level.Objects.Add(Obj(ObjectType.TriggerRandom, 3f, 0f, null, P(("chance", 50), ("target1", 1), ("target2", 1))));
            int okRandom = level.Objects.Count - 1;
            var issues = LevelValidator.Check(level);
            Assert.That(issues.Any(i => i.ObjectIndex == noItem && i.Message.Contains("item")), Is.True);
            Assert.That(issues.Any(i => i.ObjectIndex == okCount), Is.False);
            Assert.That(issues.Any(i => i.ObjectIndex == badRandom && i.Message.Contains("target2")), Is.True);
            Assert.That(issues.Any(i => i.ObjectIndex == okRandom), Is.False);
        }

        [Test]
        public void Serializer_Round_Trips_E18_Params()
        {
            var level = TestUtil.Flat();
            Count(level, item: 3, count: 5, target: 2, activate: false, spawn: true);
            level.Objects.Add(Obj(ObjectType.TriggerRandom, 2f, 0f, null, P(("chance", 25), ("target1", 4), ("target2", 8))));
            var back = LevelSerializer.FromJson(LevelSerializer.ToJson(level));
            var count = back.Objects.Single(o => o.Type == ObjectType.TriggerCount);
            Assert.That(count.GetFloat("item", 0f), Is.EqualTo(3f));
            Assert.That(count.GetFloat("count", 0f), Is.EqualTo(5f));
            Assert.That(count.GetBool("activate", true), Is.False);
            Assert.That(count.GetBool("spawn", false), Is.True);
            var rnd = back.Objects.Single(o => o.Type == ObjectType.TriggerRandom);
            Assert.That(rnd.GetFloat("chance", 0f), Is.EqualTo(25f));
            Assert.That(rnd.GetFloat("target2", 0f), Is.EqualTo(8f));
        }
    }
}
