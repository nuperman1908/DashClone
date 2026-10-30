using System.Collections.Generic;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Khối chức năng của GD 2.2: khối vỡ, sát thương, lực, Toggle khi chạm.</summary>
    public class FunctionalBlockTests
    {
        static int IndexOf(GameSimulation sim, ObjectType t)
        {
            for (int i = 0; i < sim.Level.Count; i++)
                if (sim.Level.Objects[i].Type == t) return i;
            Assert.Fail("Không có object " + t);
            return -1;
        }

        static LevelData AddWith(LevelData l, ObjectType t, float x, float y, float rot, Dictionary<string, object> p)
        {
            l.Objects.Add(new LevelObject(t, x, y, rot) { Params = p });
            return l;
        }

        [TestCase(ObjectType.DamageBlock)]
        [TestCase(ObjectType.DamageCircle)]
        public void Damage_Block_Kills_On_Touch(ObjectType type)
        {
            var sim = TestUtil.Sim(TestUtil.Flat().Add(type, 4f, 0.5f));
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
        }

        [Test]
        public void Breakable_Block_Breaks_On_Side_Hit_Instead_Of_Killing()
        {
            // Cùng chỗ: khối thường chặn chết, khối vỡ thì vỡ và người chơi đi tiếp.
            var solid = TestUtil.Sim(TestUtil.Flat().Add(ObjectType.Block, 4f, 0.5f));
            TestUtil.Run(solid, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(solid.Status, Is.EqualTo(SimStatus.Dead));

            var sim = TestUtil.Sim(TestUtil.Flat().Add(ObjectType.BreakableBlock, 4f, 0.5f));
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
            Assert.That(sim.Players[0].X, Is.GreaterThan(6f));
            Assert.That(sim.IsHidden(IndexOf(sim, ObjectType.BreakableBlock)), Is.True);
        }

        [Test]
        public void Breakable_Block_Is_Solid_Ground_Until_Broken()
        {
            // Đáp lên mặt trên thì đứng được, không vỡ.
            var level = TestUtil.Flat().Add(ObjectType.BreakableBlock, 4f, 0.5f).Add(ObjectType.PadYellow, 1.5f, 0.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.8f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
        }

        [Test]
        public void Force_Block_Pushes_Player_Up_And_Is_Always_Multi()
        {
            var level = AddWith(TestUtil.Flat(), ObjectType.ForceBlock, 3f, 1f, 0f,
                new Dictionary<string, object> { ["strength"] = 3d });
            var sim = TestUtil.Sim(level);
            Assert.That(sim.Level.Objects[IndexOf(sim, ObjectType.ForceBlock)].Multi, Is.True);

            float maxY = 0f;
            for (int t = 1; t <= TestUtil.Seconds(1f) && sim.Status == SimStatus.Running; t++)
            {
                sim.Step(TickInput.None);
                if (sim.Players[0].Y > maxY) maxY = sim.Players[0].Y;
            }
            Assert.That(maxY, Is.GreaterThan(1.5f), "lực hướng lên phải nhấc cube khỏi sàn");

            var none = TestUtil.Sim(TestUtil.Flat());
            TestUtil.Run(none, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(none.Players[0].Y, Is.EqualTo(0.5f).Within(0.01f));
        }

        [Test]
        public void Force_Circle_Rotated_Pushes_Down()
        {
            // Quay 180°: hướng "lên" của object thành hướng xuống, ép cube xuống sàn.
            var level = AddWith(TestUtil.Flat(FormKind.Ship), ObjectType.ForceCircle, 3f, 3f, 180f,
                new Dictionary<string, object> { ["strength"] = 4d });
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1.5f), TickInput.Hold);
            Assert.That(sim.Players[0].Alive, Is.True);
        }

        [Test]
        public void Toggle_Block_Hides_Group_On_Touch()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.Block, 30f, 8f) { GroupIds = new[] { 5 } });
            AddWith(level, ObjectType.ToggleBlock, 3f, 0.5f, 0f,
                new Dictionary<string, object> { ["target"] = 5d, ["mode"] = "toggle", ["on"] = false });
            var sim = TestUtil.Sim(level);
            int block = IndexOf(sim, ObjectType.Block);
            Assert.That(sim.IsHidden(block), Is.False);
            TestUtil.Run(sim, TestUtil.Seconds(0.8f), TickInput.None);
            Assert.That(sim.IsHidden(block), Is.True);
        }

        static LevelData TeleportLevel(params float[] targetYs)
        {
            var level = TestUtil.Flat();
            foreach (float y in targetYs)
                level.Objects.Add(new LevelObject(ObjectType.Block, 30f, y) { GroupIds = new[] { 7 } });
            return AddWith(level, ObjectType.OrbTeleport, 3f, 1f, 0f, new Dictionary<string, object> { ["target"] = 7d });
        }

        static float YAfterPress(LevelData level)
        {
            var sim = TestUtil.Sim(level);
            int press = TestUtil.Seconds(0.27f);
            TestUtil.Run(sim, press, t => t == press ? TickInput.Press : TickInput.None);
            return sim.Players[0].Y;
        }

        [Test]
        public void Teleport_Orb_Moves_Player_To_Group_Object_Y()
        {
            Assert.That(YAfterPress(TeleportLevel(8f)), Is.EqualTo(8f).Within(1e-4f));
        }

        [Test]
        public void Teleport_Orb_Random_Pick_Is_Deterministic()
        {
            float a = YAfterPress(TeleportLevel(6f, 10f));
            float b = YAfterPress(TeleportLevel(6f, 10f));
            Assert.That(a == 6f || a == 10f, Is.True, "y = " + a);
            Assert.That(b, Is.EqualTo(a));
        }

        [Test]
        public void Teleport_Orb_Needs_Live_Group_Member()
        {
            var sim = TestUtil.Sim(TeleportLevel(8f));
            Assert.That(sim.HasLiveGroupMember(7), Is.True);
            Assert.That(sim.HasLiveGroupMember(9), Is.False, "group không có object thì orb không bị tiêu thụ");
            Assert.That(ObjectRegistry.IsOrb(ObjectType.OrbTeleport), Is.True);
        }

        [Test]
        public void New_Types_Are_In_Palette_With_Params()
        {
            var types = new[] { ObjectType.BreakableBlock, ObjectType.DamageBlock, ObjectType.DamageCircle,
                ObjectType.ForceBlock, ObjectType.ForceCircle, ObjectType.ToggleBlock };
            foreach (var t in types)
            {
                Assert.That(EditorPalette.All, Does.Contain(t), t.ToString());
                Assert.That(EditorPalette.DisplayName(t), Is.Not.EqualTo(t.ToString()));
            }
            Assert.That(ParamSchema.Find(ObjectType.ForceBlock, "strength"), Is.Not.Null);
            Assert.That(ParamSchema.Find(ObjectType.ToggleBlock, "target"), Is.Not.Null);
            Assert.That(ObjectRegistry.CategoryOf(ObjectType.BreakableBlock), Is.EqualTo(ObjectCategory.Solid));
            Assert.That(ObjectRegistry.CategoryOf(ObjectType.DamageCircle), Is.EqualTo(ObjectCategory.Hazard));
        }
    }
}
