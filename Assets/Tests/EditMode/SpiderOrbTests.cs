using System.Collections.Generic;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>E13 (FDD_GDObjectEditor): Spider pad/orb và Toggle orb.</summary>
    public class SpiderOrbTests
    {
        static LevelObject Obj(ObjectType t, float x, float y, int[] groups = null, Dictionary<string, object> p = null)
            => new LevelObject(t, x, y) { GroupIds = groups ?? new int[0], Params = p };

        static Dictionary<string, object> P(params (string k, object v)[] kv)
        {
            var d = new Dictionary<string, object>();
            foreach (var (k, v) in kv) d[k] = v is int i ? (double)i : v is float f ? (double)f : v;
            return d;
        }

        /// <summary>Dãy block dưới đáy ở y = 4 (tâm 4.5) từ x = 0 tới x = <paramref name="to"/>.</summary>
        static void Ceiling(LevelData level, float y = 4.5f, int to = 30)
        {
            for (int x = 0; x < to; x++) level.Add(ObjectType.Block, x + 0.5f, y);
        }

        /// <summary>Chạy không bấm tới khi player gần tới <paramref name="x"/>.</summary>
        static void ToX(GameSimulation sim, float x)
        {
            for (int i = 0; i < 2000 && sim.Status == SimStatus.Running && sim.Players[0].X < x; i++)
                sim.Step(TickInput.None);
        }

        static int Count(GameSimulation sim, SimEventType type)
        {
            int n = 0;
            for (int e = 0; e < sim.Events.Count; e++) if (sim.Events[e].Type == type) n++;
            return n;
        }

        /// <summary>Chạy <paramref name="ticks"/> tick, trả số sự kiện loại <paramref name="type"/> đã phát (xóa buffer mỗi tick).</summary>
        static int Drive(GameSimulation sim, int ticks, TickInput first, TickInput rest, SimEventType type)
        {
            int n = 0;
            for (int t = 1; t <= ticks && sim.Status == SimStatus.Running; t++)
            {
                sim.Step(t == 1 ? first : rest);
                n += Count(sim, type);
                sim.Events.Clear();
            }
            return n;
        }

        static GameSimulation SpiderSim(ObjectType type, float x = 6.5f, Dictionary<string, object> p = null, bool ceiling = true,
            FormKind form = FormKind.Cube, PhysicsConfig cfg = null)
        {
            var level = TestUtil.Flat(form);
            if (ceiling) Ceiling(level);
            level.Objects.Add(Obj(type, x, 0.5f, null, p));
            return TestUtil.Sim(level, cfg);
        }

        // ---- Đăng ký ----

        [Test]
        public void Ids_Registry_And_Category()
        {
            Assert.That((int)ObjectType.PadSpider, Is.EqualTo(44));
            Assert.That((int)ObjectType.OrbSpider, Is.EqualTo(58));
            Assert.That((int)ObjectType.OrbToggle, Is.EqualTo(59));
            Assert.That(ObjectRegistry.HandlerOf(ObjectType.PadSpider), Is.Not.Null);
            Assert.That(ObjectRegistry.HandlerOf(ObjectType.OrbSpider), Is.Not.Null);
            Assert.That(ObjectRegistry.HandlerOf(ObjectType.OrbToggle), Is.Not.Null);
            Assert.That(ObjectRegistry.HandlerOf(ObjectType.PadSpider).RequiresPress, Is.False);
            Assert.That(ObjectRegistry.HandlerOf(ObjectType.OrbSpider).RequiresPress, Is.True);
            Assert.That(ObjectRegistry.HandlerOf(ObjectType.OrbToggle).RequiresPress, Is.True);
            Assert.That(EditorPalette.All, Does.Contain(ObjectType.PadSpider));
            Assert.That(EditorPalette.All, Does.Contain(ObjectType.OrbSpider));
            Assert.That(EditorPalette.All, Does.Contain(ObjectType.OrbToggle));
        }

        // ---- Spider pad ----

        [Test]
        public void SpiderPad_Teleports_To_Underside_And_Flips_Gravity()
        {
            var sim = SpiderSim(ObjectType.PadSpider);
            int teleports = Drive(sim, TestUtil.Seconds(1f), TickInput.None, TickInput.None, SimEventType.Teleport);
            Assert.That(teleports, Is.EqualTo(1));
            var p = sim.Players[0];
            Assert.That(p.Gravity, Is.EqualTo(-1));
            Assert.That(p.Y + 0.5f, Is.EqualTo(4f).Within(0.05f), "đỉnh cube chạm đáy block");
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
        }

        [Test]
        public void SpiderPad_Without_Surface_Is_Not_Consumed()
        {
            var sim = SpiderSim(ObjectType.PadSpider, ceiling: false);
            int pads = 0, teleports = 0;
            for (int t = 0; t < TestUtil.Seconds(1f); t++)
            {
                sim.Step(TickInput.None);
                pads += Count(sim, SimEventType.Pad);
                teleports += Count(sim, SimEventType.Teleport);
                sim.Events.Clear();
            }
            Assert.That(teleports, Is.EqualTo(0));
            Assert.That(pads, Is.EqualTo(0), "không có mặt để bám: pad không bị tiêu thụ");
            Assert.That(sim.Players[0].Gravity, Is.EqualTo(1));
        }

        [Test]
        public void SpiderPad_Respects_Range_Cap()
        {
            // Đáy block ở y = 40: cách ~39.5 block, vượt 20 mặc định.
            var far = TestUtil.Flat();
            Ceiling(far, 40.5f);
            far.Objects.Add(Obj(ObjectType.PadSpider, 6.5f, 0.5f));
            var simDefault = TestUtil.Sim(far);
            Assert.That(Drive(simDefault, TestUtil.Seconds(1f), TickInput.None, TickInput.None, SimEventType.Teleport), Is.EqualTo(0));
            Assert.That(simDefault.Players[0].Gravity, Is.EqualTo(1));

            var cfg = TestUtil.Config();
            cfg.padOrb.spiderRange = 50f;
            var simWide = TestUtil.Sim(far, cfg);
            Assert.That(Drive(simWide, TestUtil.Seconds(1f), TickInput.None, TickInput.None, SimEventType.Teleport), Is.EqualTo(1));
            Assert.That(simWide.Players[0].Gravity, Is.EqualTo(-1));
        }

        [Test]
        public void SpiderPad_Ignored_By_Wave()
        {
            var sim = SpiderSim(ObjectType.PadSpider, form: FormKind.Wave);
            int teleports = Drive(sim, TestUtil.Seconds(0.8f), TickInput.None, TickInput.None, SimEventType.Teleport);
            Assert.That(teleports, Is.EqualTo(0));
            Assert.That(sim.Players[0].Gravity, Is.EqualTo(1));
        }

        [Test]
        public void SpiderPad_Reverse_Flips_Direction()
        {
            var sim = SpiderSim(ObjectType.PadSpider, p: P(("reverse", true)));
            ToX(sim, 6.4f);
            for (int i = 0; i < 12; i++) sim.Step(TickInput.None);
            Assert.That(sim.Players[0].Gravity, Is.EqualTo(-1));
            Assert.That(sim.Direction, Is.EqualTo(-1));
        }

        // ---- Spider orb ----

        [Test]
        public void SpiderOrb_Needs_A_Press()
        {
            var noPress = SpiderSim(ObjectType.OrbSpider);
            ToX(noPress, 6.5f);
            int t0 = Drive(noPress, 10, TickInput.None, TickInput.None, SimEventType.Teleport);
            Assert.That(t0, Is.EqualTo(0));
            Assert.That(noPress.Players[0].Gravity, Is.EqualTo(1));

            var press = SpiderSim(ObjectType.OrbSpider);
            ToX(press, 6.2f);
            int t1 = Drive(press, 6, TickInput.Press, TickInput.None, SimEventType.Teleport);
            Assert.That(t1, Is.EqualTo(1));
            Assert.That(press.Players[0].Gravity, Is.EqualTo(-1));
            Assert.That(press.Players[0].Y + 0.5f, Is.EqualTo(4f).Within(0.05f));
        }

        [Test]
        public void SpiderOrb_Without_Surface_Leaves_Press_To_The_Form()
        {
            // Không có mặt để bám: orb không nuốt cú bấm, cube vẫn nhảy bình thường.
            var sim = SpiderSim(ObjectType.OrbSpider, ceiling: false);
            ToX(sim, 6.2f);
            int orbs = Drive(sim, 1, TickInput.Press, TickInput.Hold, SimEventType.Orb);
            Assert.That(orbs, Is.EqualTo(0));
            Assert.That(sim.Players[0].Gravity, Is.EqualTo(1));
            TestUtil.Run(sim, 6, TickInput.Hold);
            Assert.That(sim.Players[0].Y, Is.GreaterThan(0.8f), "cube đã nhảy");
        }

        // ---- Toggle orb ----

        static LevelData Gate(Dictionary<string, object> orbParams, bool hiddenWall = false, float orbX = 6.5f)
        {
            // Tường cao 3 chặn ở x = 30; orb Toggle ở gần đầu đường.
            var level = TestUtil.Flat();
            for (int y = 0; y < 3; y++)
                level.Objects.Add(Obj(ObjectType.Block, 30.5f, y + 0.5f, new[] { 7 }, hiddenWall ? P(("hidden", true)) : null));
            level.Objects.Add(Obj(ObjectType.OrbToggle, orbX, 0.5f, null, orbParams));
            return level;
        }

        [Test]
        public void ToggleOrb_Hides_Group_Only_When_Pressed()
        {
            var level = Gate(P(("target", 7), ("on", false)));

            var idle = TestUtil.Sim(level);
            TestUtil.Run(idle, TestUtil.Seconds(3.5f), TickInput.None);
            Assert.That(idle.Status, Is.EqualTo(SimStatus.Dead), "không bấm: tường vẫn chặn");

            var sim = TestUtil.Sim(level);
            int wall = System.Array.FindIndex(sim.Level.Objects, o => o.Type == ObjectType.Block);
            ToX(sim, 6.2f);
            Drive(sim, 1, TickInput.Press, TickInput.None, SimEventType.Orb);
            Assert.That(sim.IsHidden(wall), Is.True);
            TestUtil.Run(sim, TestUtil.Seconds(3f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running), "tường đã tắt: chạy qua an toàn");
        }

        [Test]
        public void ToggleOrb_On_Reveals_Hidden_Group()
        {
            var level = Gate(P(("target", 7), ("on", true)), hiddenWall: true);
            var sim = TestUtil.Sim(level);
            int wall = System.Array.FindIndex(sim.Level.Objects, o => o.Type == ObjectType.Block);
            Assert.That(sim.IsHidden(wall), Is.True);
            ToX(sim, 6.2f);
            Drive(sim, 1, TickInput.Press, TickInput.None, SimEventType.Orb);
            Assert.That(sim.IsHidden(wall), Is.False);
        }

        [Test]
        public void ToggleOrb_Spawn_Mode_Fires_Spawn_Only_Group_After_Delay()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.Block, 40.5f, 3.5f, new[] { 1 }));
            level.Objects.Add(Obj(ObjectType.OrbToggle, 6.5f, 0.5f, null, P(("target", 5), ("mode", "spawn"), ("delay", 0.5))));
            level.Objects.Add(Obj(ObjectType.TriggerToggle, 4000f, 0f, new[] { 5 }, P(("target", 1), ("on", false), ("spawnOnly", true))));
            var sim = TestUtil.Sim(level);
            int block = System.Array.FindIndex(sim.Level.Objects, o => o.Type == ObjectType.Block);
            Assert.That(sim.Level.Objects.Any(o => o.Type == ObjectType.OrbToggle && o.SpawnMode), Is.True);

            ToX(sim, 6.2f);
            sim.Step(TickInput.Press);
            sim.Events.Clear();
            TestUtil.Run(sim, TestUtil.Seconds(0.4f), TickInput.None);
            Assert.That(sim.IsHidden(block), Is.False, "chưa hết trễ 0.5 s");
            TestUtil.Run(sim, TestUtil.Seconds(0.2f), TickInput.None);
            Assert.That(sim.IsHidden(block), Is.True, "Spawn → Toggle spawn-only tắt group 1");
        }

        [Test]
        public void ToggleOrb_Reverse_Flips_Direction()
        {
            var level = Gate(P(("target", 7), ("on", false), ("reverse", true)));
            var sim = TestUtil.Sim(level);
            ToX(sim, 6.2f);
            sim.Step(TickInput.Press);
            Assert.That(sim.Direction, Is.EqualTo(-1));
        }

        // ---- Schema, validator, lưu ----

        [Test]
        public void ToggleOrb_Schema_Has_Expected_Params()
        {
            var keys = ParamSchema.For(ObjectType.OrbToggle).Select(d => d.Key).ToList();
            Assert.That(keys, Does.Contain("target"));
            Assert.That(keys, Does.Contain("mode"));
            Assert.That(keys, Does.Contain("on"));
            Assert.That(keys, Does.Contain("delay"));
            Assert.That(keys, Does.Contain("multi"));
            Assert.That(keys, Does.Contain("reverse"));
            Assert.That(ParamSchema.Find(ObjectType.OrbToggle, "mode").Default, Is.EqualTo("toggle"));
            Assert.That(ParamSchema.Find(ObjectType.OrbToggle, "on").Default, Is.EqualTo(true));
            Assert.That(ParamSchema.For(ObjectType.OrbSpider).Select(d => d.Key), Does.Contain("reverse"));
            Assert.That(ParamSchema.For(ObjectType.PadSpider).Select(d => d.Key), Does.Contain("reverse"));
        }

        [Test]
        public void ToggleOrb_Without_Target_Warns_And_Counts_Group()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.OrbToggle, 6.5f, 0.5f));
            int idx = level.Objects.Count - 1;
            var issues = LevelValidator.Check(level);
            Assert.That(issues.Any(i => i.Severity == IssueSeverity.Warning && i.ObjectIndex == idx), Is.True);

            level.Objects[idx].Params = P(("target", 3));
            Assert.That(EditorQueries.TargetOf(level.Objects[idx]), Is.EqualTo(3));
            Assert.That(EditorQueries.UsedGroups(level), Does.Contain(3));
        }

        [Test]
        public void Serializer_RoundTrip_Keeps_ToggleOrb_Params()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.OrbToggle, 6.5f, 0.5f, null, P(("target", 4), ("mode", "spawn"), ("delay", 0.25))));
            level.Objects.Add(Obj(ObjectType.OrbSpider, 9.5f, 0.5f));
            level.Objects.Add(Obj(ObjectType.PadSpider, 12.5f, 0.5f));
            var back = LevelSerializer.FromJson(LevelSerializer.ToJson(level));
            var toggle = back.Objects.Single(o => o.Type == ObjectType.OrbToggle);
            Assert.That(toggle.GetString("mode", "toggle"), Is.EqualTo("spawn"));
            Assert.That(toggle.GetFloat("target", 0f), Is.EqualTo(4f));
            Assert.That(toggle.GetFloat("delay", 0f), Is.EqualTo(0.25f));
            Assert.That(back.Objects.Any(o => o.Type == ObjectType.OrbSpider), Is.True);
            Assert.That(back.Objects.Any(o => o.Type == ObjectType.PadSpider), Is.True);
        }

        [Test]
        public void Snapshot_Restore_After_Spider_Teleport_Is_Deterministic()
        {
            var sim = SpiderSim(ObjectType.PadSpider);
            TestUtil.Run(sim, TestUtil.Seconds(0.5f), TickInput.None);
            var snap = sim.Capture();
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            float y1 = sim.Players[0].Y, x1 = sim.Players[0].X;
            sim.Restore(snap);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.Players[0].Y, Is.EqualTo(y1));
            Assert.That(sim.Players[0].X, Is.EqualTo(x1));
        }
    }
}
