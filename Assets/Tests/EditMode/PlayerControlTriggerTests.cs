using System.Collections.Generic;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Trigger điều khiển player (Player Control, Gravity, Time Warp, Follow Player Y), Stop pause/resume, Instant Count/Collision.</summary>
    public class PlayerControlTriggerTests
    {
        static LevelData AddWith(LevelData l, ObjectType t, float x, float y, Dictionary<string, object> p)
        {
            l.Objects.Add(new LevelObject(t, x, y) { Params = p });
            return l;
        }

        static Dictionary<string, object> P(params (string, object)[] kv)
        {
            var d = new Dictionary<string, object>();
            foreach (var (k, v) in kv) d[k] = v;
            return d;
        }

        static int IndexOf(GameSimulation sim, ObjectType t)
        {
            for (int i = 0; i < sim.Level.Count; i++)
                if (sim.Level.Objects[i].Type == t) return i;
            Assert.Fail("Không có object " + t);
            return -1;
        }

        static float Apex(LevelData level, int ticks)
        {
            var sim = TestUtil.Sim(level);
            return TestUtil.MaxBottom(sim, ticks, TestUtil.TapAt1);
        }

        [Test]
        public void Gravity_Trigger_Scales_Jump_Height()
        {
            float baseline = Apex(TestUtil.Flat(), TestUtil.Seconds(1.2f));
            var low = AddWith(TestUtil.Flat(), ObjectType.TriggerGravity, 0.3f, 0.5f, P(("factor", 0.5)));
            float apexLow = Apex(low, TestUtil.Seconds(1.2f));
            Assert.That(apexLow, Is.GreaterThan(baseline * 1.6f), "nửa trọng lực thì nhảy gần gấp đôi độ cao");
        }

        [Test]
        public void Player_Control_Stops_Jump_And_Move()
        {
            var noJump = AddWith(TestUtil.Flat(), ObjectType.TriggerPlayerControl, 0.3f, 0.5f,
                P(("stopJump", true), ("stopMove", false)));
            var sim = TestUtil.Sim(noJump);
            // Mô phỏng chạy 240 tick/s: trigger ở x = 0.3 chạy khoảng tick 7; giữ nút từ tick 30 để chắc chắn sau trigger.
            float apex = TestUtil.MaxBottom(sim, TestUtil.Seconds(1f), t => t == 30 ? TickInput.Press : t > 30 ? TickInput.Hold : TickInput.None);
            Assert.That(apex, Is.LessThan(0.2f), "giữ nút nhưng bị dừng nhảy");

            var noMove = AddWith(TestUtil.Flat(), ObjectType.TriggerPlayerControl, 0.3f, 0.5f,
                P(("stopJump", false), ("stopMove", true)));
            var sim2 = TestUtil.Sim(noMove);
            TestUtil.Run(sim2, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim2.Players[0].X, Is.LessThan(1f), "dừng chạy ngang: icon đứng lại gần trigger");
        }

        [Test]
        public void Time_Warp_Sets_Time_Scale_And_Reset_Restores_It()
        {
            var level = AddWith(TestUtil.Flat(), ObjectType.TriggerTimeWarp, 0.3f, 0.5f, P(("factor", 2.0)));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.3f), TickInput.None);
            Assert.That(sim.TimeScale, Is.EqualTo(2f));
            sim.Reset();
            Assert.That(sim.TimeScale, Is.EqualTo(1f));
        }

        [Test]
        public void Snapshot_Restores_Player_Control_State()
        {
            var level = AddWith(TestUtil.Flat(), ObjectType.TriggerGravity, 0.3f, 0.5f, P(("factor", 0.5)));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.3f), TickInput.None);
            Assert.That(sim.GravityScale, Is.EqualTo(0.5f));
            var snap = sim.Capture();
            sim.GravityScale = 1f;
            sim.JumpDisabled = true;
            sim.Restore(snap);
            Assert.That(sim.GravityScale, Is.EqualTo(0.5f));
            Assert.That(sim.JumpDisabled, Is.False);
        }

        [Test]
        public void Follow_Player_Y_Moves_Group_With_Player()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.Block, 30f, 8f) { GroupIds = new[] { 3 } });
            AddWith(level, ObjectType.TriggerFollowPlayerY, 0.3f, 0.5f, P(("target", 3.0), ("yMod", 1.0), ("duration", 0.0)));
            var sim = TestUtil.Sim(level);
            int block = IndexOf(sim, ObjectType.Block);
            float maxOff = 0f;
            for (int t = 1; t <= TestUtil.Seconds(0.6f); t++)
            {
                sim.Step(TestUtil.TapAt1(t));
                if (sim.OffsetY(block) > maxOff) maxOff = sim.OffsetY(block);
            }
            Assert.That(maxOff, Is.GreaterThan(1f), "block đi lên cùng icon khi nhảy");
        }

        static float OffsetAfter(LevelData level, int ticks)
        {
            var sim = TestUtil.Sim(level);
            int block = IndexOf(sim, ObjectType.Block);
            TestUtil.Run(sim, ticks, TickInput.None);
            return sim.OffsetX(block);
        }

        static LevelData MoveLevel(params (ObjectType type, float x, string mode)[] stops)
        {
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.Block, 60f, 8f) { GroupIds = new[] { 3 } });
            AddWith(level, ObjectType.TriggerMove, 0.3f, 0.5f,
                P(("target", 3.0), ("dx", 10.0), ("dy", 0.0), ("duration", 1.0), ("easing", "linear")));
            foreach (var s in stops)
                AddWith(level, s.type, s.x, 0.5f, P(("target", 3.0), ("mode", s.mode)));
            return level;
        }

        [Test]
        public void Stop_Pause_Freezes_Move_And_Resume_Finishes_It()
        {
            // Move 1 s tới dx = 10; pause lúc x = 2 (≈ tick 12), resume lúc x = 6 (≈ tick 35).
            var paused = MoveLevel((ObjectType.TriggerStop, 2f, "pause"));
            float a = OffsetAfter(paused, TestUtil.Seconds(0.6f));
            float b = OffsetAfter(paused, TestUtil.Seconds(1.2f));
            Assert.That(a, Is.EqualTo(b).Within(1e-4f), "đang tạm dừng thì offset không đổi");
            Assert.That(b, Is.LessThan(5f));

            var resumed = MoveLevel((ObjectType.TriggerStop, 2f, "pause"), (ObjectType.TriggerStop, 6f, "resume"));
            Assert.That(OffsetAfter(resumed, TestUtil.Seconds(3f)), Is.EqualTo(10f).Within(0.05f), "resume rồi chạy nốt tới đích");

            var stopped = MoveLevel((ObjectType.TriggerStop, 2f, "stop"));
            Assert.That(OffsetAfter(stopped, TestUtil.Seconds(3f)), Is.LessThan(5f), "stop dừng hẳn, không chạy tiếp");
        }

        [Test]
        public void Instant_Count_Checks_Only_At_Its_Position()
        {
            LevelData Build(bool withItem)
            {
                var level = TestUtil.Flat();
                level.Objects.Add(new LevelObject(ObjectType.Block, 30f, 8f) { GroupIds = new[] { 4 } });
                if (withItem)
                    AddWith(level, ObjectType.ItemPickup, 1f, 0.5f, P(("item", 1.0), ("amount", 1.0)));
                AddWith(level, ObjectType.TriggerCount, 3f, 0.5f,
                    P(("item", 1.0), ("target", 4.0), ("count", 1.0), ("activate", false), ("instant", true)));
                return level;
            }

            var sim = TestUtil.Sim(Build(true));
            int block = IndexOf(sim, ObjectType.Block);
            TestUtil.Run(sim, TestUtil.Seconds(0.8f), TickInput.None);
            Assert.That(sim.IsHidden(block), Is.True, "đã nhặt đủ item khi đi qua x của trigger");

            var none = TestUtil.Sim(Build(false));
            TestUtil.Run(none, TestUtil.Seconds(0.8f), TickInput.None);
            Assert.That(none.IsHidden(IndexOf(none, ObjectType.Block)), Is.False, "chưa đủ item thì Instant Count không chạy");
        }

        [Test]
        public void Instant_Triggers_Are_Positional_In_Baked_Level()
        {
            var level = AddWith(TestUtil.Flat(), ObjectType.TriggerCount, 3f, 0.5f,
                P(("item", 1.0), ("target", 4.0), ("count", 1.0), ("instant", true)));
            AddWith(level, ObjectType.TriggerCollision, 4f, 0.5f, P(("blockA", 1.0), ("blockB", 0.0), ("target", 4.0), ("instant", true)));
            var baked = LevelBaker.Bake(level, TestUtil.Config());
            Assert.That(baked.CountTriggers.Length, Is.EqualTo(0));
            Assert.That(baked.CollisionTriggers.Length, Is.EqualTo(0));
            Assert.That(baked.XTriggers.Length, Is.EqualTo(2));
        }

        [Test]
        public void New_Trigger_Types_Have_Params_And_Palette_Entries()
        {
            foreach (var t in new[] { ObjectType.TriggerPlayerControl, ObjectType.TriggerGravity, ObjectType.TriggerTimeWarp, ObjectType.TriggerFollowPlayerY })
            {
                Assert.That(EditorPalette.All, Does.Contain(t), t.ToString());
                Assert.That(ObjectRegistry.CategoryOf(t), Is.EqualTo(ObjectCategory.Script));
                Assert.That(ParamSchema.For(t).Count, Is.GreaterThan(0), t.ToString());
            }
            Assert.That(ParamSchema.Find(ObjectType.TriggerStop, "mode"), Is.Not.Null);
            Assert.That(ParamSchema.Find(ObjectType.TriggerCount, "instant"), Is.Not.Null);
            Assert.That(ParamSchema.Find(ObjectType.TriggerCollision, "instant"), Is.Not.Null);
        }
    }
}
