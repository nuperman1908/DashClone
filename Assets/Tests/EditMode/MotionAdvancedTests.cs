using System;
using System.Collections.Generic;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>GĐ7 (linked-singing-quiche): chuyển động nâng cao — Area Move, Area Rotate, Advanced Follow, Keyframe.</summary>
    public class MotionAdvancedTests
    {
        static readonly ObjectType[] Types =
        {
            ObjectType.TriggerAreaMove, ObjectType.TriggerAreaRotate, ObjectType.TriggerAdvancedFollow, ObjectType.TriggerKeyframe,
        };

        static LevelObject Obj(ObjectType t, float x, float y, int[] groups = null, Dictionary<string, object> p = null)
            => new LevelObject(t, x, y) { GroupIds = groups ?? new int[0], Params = p };

        static Dictionary<string, object> P(params (string k, object v)[] kv)
        {
            var d = new Dictionary<string, object>();
            foreach (var (k, v) in kv) d[k] = v is int i ? (double)i : v is float f ? (double)f : v;
            return d;
        }

        static void Probe(LevelData level, int group, float x = 40.5f, float y = 6.5f)
            => level.Objects.Add(Obj(ObjectType.Block, x, y, new[] { group }));

        static void Trigger(LevelData level, ObjectType type, float x, params (string k, object v)[] kv)
            => level.Objects.Add(Obj(type, x, 0f, null, P(kv)));

        static int First(GameSimulation sim, int group) => sim.Level.GroupMembers(group)[0];

        static void ToX(GameSimulation sim, float x)
        {
            for (int i = 0; i < 4000 && sim.Status == SimStatus.Running && sim.Players[0].X < x; i++)
                sim.Step(TickInput.None);
        }

        // ---- Đăng ký, schema ----

        [Test]
        public void Ids_Registry_Category_And_Palette()
        {
            Assert.That((int)ObjectType.TriggerAreaMove, Is.EqualTo(231));
            Assert.That((int)ObjectType.TriggerAreaRotate, Is.EqualTo(232));
            Assert.That((int)ObjectType.TriggerAdvancedFollow, Is.EqualTo(233));
            Assert.That((int)ObjectType.TriggerKeyframe, Is.EqualTo(234));
            foreach (var t in Types)
            {
                Assert.That(ObjectRegistry.CategoryOf(t), Is.EqualTo(ObjectCategory.Script), t.ToString());
                CollectionAssert.Contains(EditorPalette.All, t, t.ToString());
                Assert.That(ParamSchema.Help(t), Is.Not.Empty, t.ToString());
                Assert.That(EditorPalette.GroupOf(t), Is.EqualTo(EditorPalette.GroupOf(ObjectType.TriggerMove)), $"{t} cùng tab Vận động với Move");
            }
        }

        [Test]
        public void Schema_Exposes_Params_And_Keyframe_Points_Are_Optional_Except_The_First()
        {
            CollectionAssert.IsSubsetOf(new[] { "target", "dx", "dy", "range", "duration" }, ParamSchema.For(ObjectType.TriggerAreaMove).Select(d => d.Key).ToArray());
            CollectionAssert.IsSubsetOf(new[] { "target", "speed", "range", "center", "lockRot" }, ParamSchema.For(ObjectType.TriggerAreaRotate).Select(d => d.Key).ToArray());
            CollectionAssert.IsSubsetOf(new[] { "target", "follow", "speed", "accel", "range" }, ParamSchema.For(ObjectType.TriggerAdvancedFollow).Select(d => d.Key).ToArray());
            var kf = ParamSchema.For(ObjectType.TriggerKeyframe);
            CollectionAssert.IsSubsetOf(new[] { "target", "duration", "easing", "loop", "x1", "y1", "x6", "y6" }, kf.Select(d => d.Key).ToArray());
            Assert.That(kf.First(d => d.Key == "x1").Required, Is.True);
            Assert.That(kf.First(d => d.Key == "x2").Required, Is.False);
        }

        [Test]
        public void Targets_Are_Reported_To_The_Editor()
        {
            var level = new LevelData();
            level.Objects.Add(Obj(ObjectType.TriggerAreaRotate, 5f, 0f, null, P(("target", 3), ("center", 4))));
            var used = EditorQueries.UsedGroups(level);
            Assert.That(used.Contains(3), Is.True);
            Assert.That(used.Contains(4), Is.True, "center cũng là tham chiếu group");
        }

        // ---- Area Move ----

        [Test]
        public void AreaMove_Drifts_Group_By_Velocity_And_Stops_After_Duration()
        {
            var level = TestUtil.Flat();
            Probe(level, 5);
            Trigger(level, ObjectType.TriggerAreaMove, 1f, ("target", 5), ("dx", 2), ("dy", -1), ("range", 0), ("duration", 0.5f));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1.5f), TickInput.None);
            int m = First(sim, 5);
            Assert.That(sim.OffsetX(m), Is.EqualTo(1f).Within(0.03f), "2 block/s × 0,5 s");
            Assert.That(sim.OffsetY(m), Is.EqualTo(-0.5f).Within(0.03f));
            float before = sim.OffsetX(m);
            TestUtil.Run(sim, TestUtil.Seconds(0.5f), TickInput.None);
            Assert.That(sim.OffsetX(m), Is.EqualTo(before), "hết thời lượng thì dừng");
        }

        [Test]
        public void AreaMove_Duration_Zero_Runs_Until_Stop()
        {
            var level = TestUtil.Flat();
            Probe(level, 5);
            Trigger(level, ObjectType.TriggerAreaMove, 1f, ("target", 5), ("dx", 1), ("range", 0), ("duration", 0));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            float a = sim.OffsetX(First(sim, 5));
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.OffsetX(First(sim, 5)), Is.GreaterThan(a + 0.5f));
        }

        [Test]
        public void AreaMove_Only_Affects_Objects_Inside_Range_Of_The_Icon()
        {
            var level = TestUtil.Flat();
            Probe(level, 5, 10f);
            Probe(level, 6, 300f);
            Trigger(level, ObjectType.TriggerAreaMove, 1f, ("target", 5), ("dx", 0), ("dy", 3), ("range", 20), ("duration", 0));
            Trigger(level, ObjectType.TriggerAreaMove, 1f, ("target", 6), ("dx", 0), ("dy", 3), ("range", 20), ("duration", 0));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.OffsetY(First(sim, 5)), Is.GreaterThan(0.1f), "gần icon thì trôi");
            Assert.That(sim.OffsetY(First(sim, 6)), Is.EqualTo(0f), "ngoài tầm thì đứng yên");
        }

        [Test]
        public void AreaMove_Is_Slower_Inside_Range_Than_Everywhere()
        {
            float Run(float range)
            {
                var level = TestUtil.Flat();
                Probe(level, 5, 10f);
                Trigger(level, ObjectType.TriggerAreaMove, 1f, ("target", 5), ("dx", 0), ("dy", 3), ("range", range), ("duration", 0));
                var sim = TestUtil.Sim(level);
                TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
                return sim.OffsetY(First(sim, 5));
            }
            Assert.That(Run(20f), Is.LessThan(Run(0f)));
        }

        // ---- Area Rotate ----

        [Test]
        public void AreaRotate_Spins_Group_Clockwise_At_Speed()
        {
            var level = TestUtil.Flat();
            Probe(level, 5);
            Trigger(level, ObjectType.TriggerAreaRotate, 1f, ("target", 5), ("speed", 90), ("range", 0), ("duration", 1));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(2f), TickInput.None);
            Assert.That(sim.RotationOf(First(sim, 5)), Is.EqualTo(-Math.PI / 2).Within(0.05), "90°/s × 1 s theo chiều kim đồng hồ");
        }

        [Test]
        public void AreaRotate_LockRot_Moves_Around_Center_Without_Spinning()
        {
            var level = TestUtil.Flat();
            Probe(level, 5, 43.5f);
            Probe(level, 6, 40.5f);
            Trigger(level, ObjectType.TriggerAreaRotate, 1f, ("target", 5), ("speed", 90), ("range", 0), ("duration", 1), ("center", 6), ("lockRot", true));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(2f), TickInput.None);
            int m = First(sim, 5);
            Assert.That(sim.RotationOf(m), Is.EqualTo(0f), "lockRot: không tự xoay");
            Assert.That(sim.OffsetX(m), Is.EqualTo(-3f).Within(0.1f), "(3, 0) quay 90° theo chiều kim đồng hồ quanh tâm tới (0, -3)");
            Assert.That(sim.OffsetY(m), Is.EqualTo(-3f).Within(0.1f));
        }

        [Test]
        public void AreaRotate_Does_Not_Move_Group_Without_Center()
        {
            var level = TestUtil.Flat();
            Probe(level, 5);
            Trigger(level, ObjectType.TriggerAreaRotate, 1f, ("target", 5), ("speed", 180), ("range", 0), ("duration", 1));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1.5f), TickInput.None);
            int m = First(sim, 5);
            Assert.That(sim.OffsetX(m), Is.EqualTo(0f));
            Assert.That(sim.OffsetY(m), Is.EqualTo(0f));
        }

        // ---- Advanced Follow ----

        static GameSimulation FollowSim(float speed, float accel, float range, float seconds, float duration = 0f)
        {
            var level = TestUtil.Flat();
            Probe(level, 5, 40.5f, 6.5f);
            Probe(level, 6, 40.5f, 12.5f);
            Trigger(level, ObjectType.TriggerAdvancedFollow, 1f, ("target", 5), ("follow", 6), ("speed", speed), ("accel", accel), ("range", range), ("duration", duration));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(seconds), TickInput.None);
            return sim;
        }

        [Test]
        public void AdvancedFollow_Reaches_The_Followed_Object_Without_Overshoot()
        {
            var sim = FollowSim(4f, 0f, 0f, 3.5f);
            int m = First(sim, 5);
            Assert.That(sim.OffsetY(m), Is.EqualTo(6f).Within(0.01f), "dừng đúng chỗ object được đuổi");
            Assert.That(sim.OffsetX(m), Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void AdvancedFollow_Range_Keeps_A_Distance()
        {
            var sim = FollowSim(4f, 0f, 2f, 3.5f);
            Assert.That(sim.OffsetY(First(sim, 5)), Is.EqualTo(4f).Within(0.01f), "cách object được đuổi 2 block thì dừng");
        }

        [Test]
        public void AdvancedFollow_Accel_Starts_Slower_Than_Instant_Speed()
        {
            float instant = FollowSim(8f, 0f, 0f, 0.6f).OffsetY(First(FollowSim(8f, 0f, 0f, 0.6f), 5));
            var slow = FollowSim(8f, 4f, 0f, 0.6f);
            Assert.That(slow.OffsetY(First(slow, 5)), Is.GreaterThan(0f));
            Assert.That(slow.OffsetY(First(slow, 5)), Is.LessThan(instant));
        }

        [Test]
        public void AdvancedFollow_Moves_The_Whole_Group_Together()
        {
            var level = TestUtil.Flat();
            Probe(level, 5, 40.5f, 6.5f);
            Probe(level, 5, 42.5f, 6.5f);
            Probe(level, 6, 40.5f, 10.5f);
            Trigger(level, ObjectType.TriggerAdvancedFollow, 1f, ("target", 5), ("follow", 6), ("speed", 4), ("duration", 0));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(3f), TickInput.None);
            var g = sim.Level.GroupMembers(5);
            Assert.That(g.Length, Is.EqualTo(2));
            Assert.That(sim.OffsetY(g[1]), Is.EqualTo(sim.OffsetY(g[0])).Within(1e-4), "cả group tịnh tiến như một");
            Assert.That(sim.OffsetY(g[0]), Is.EqualTo(4f).Within(0.01f));
        }

        [Test]
        public void AdvancedFollow_Without_Followed_Group_Does_Nothing()
        {
            var level = TestUtil.Flat();
            Probe(level, 5);
            Trigger(level, ObjectType.TriggerAdvancedFollow, 1f, ("target", 5), ("follow", 99), ("speed", 4));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.OffsetY(First(sim, 5)), Is.EqualTo(0f));
        }

        // ---- Keyframe ----

        [Test]
        public void Keyframe_Walks_The_Path_And_Ends_On_The_Last_Point()
        {
            var level = TestUtil.Flat();
            Probe(level, 5);
            Trigger(level, ObjectType.TriggerKeyframe, 1f, ("target", 5), ("duration", 1), ("easing", "linear"),
                ("x1", 2), ("y1", 0), ("x2", 2), ("y2", 3));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(2f), TickInput.None);
            int m = First(sim, 5);
            Assert.That(sim.OffsetX(m), Is.EqualTo(2f).Within(1e-3));
            Assert.That(sim.OffsetY(m), Is.EqualTo(3f).Within(1e-3));
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.OffsetY(m), Is.EqualTo(3f).Within(1e-3), "đi hết thì đứng ở điểm cuối");
        }

        [Test]
        public void Keyframe_Passes_Through_The_Middle_Point()
        {
            var level = TestUtil.Flat();
            Probe(level, 5);
            Trigger(level, ObjectType.TriggerKeyframe, 1f, ("target", 5), ("duration", 2), ("easing", "linear"),
                ("x1", 4), ("y1", 0), ("x2", 4), ("y2", 4));
            var sim = TestUtil.Sim(level);
            int m = First(sim, 5);
            float maxX = 0f;
            bool sawCorner = false;
            for (int i = 0; i < TestUtil.Seconds(3f); i++)
            {
                sim.Step(TickInput.None);
                maxX = Math.Max(maxX, sim.OffsetX(m));
                if (sim.OffsetX(m) > 3.99f && sim.OffsetY(m) < 0.05f) sawCorner = true;
            }
            Assert.That(maxX, Is.EqualTo(4f).Within(1e-3));
            Assert.That(sawCorner, Is.True, "ngang rồi mới lên: ghé qua điểm 1 (4, 0)");
        }

        [Test]
        public void Keyframe_Without_Points_Does_Not_Move()
        {
            var level = TestUtil.Flat();
            Probe(level, 5);
            Trigger(level, ObjectType.TriggerKeyframe, 1f, ("target", 5), ("duration", 1));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1.5f), TickInput.None);
            Assert.That(sim.OffsetX(First(sim, 5)), Is.EqualTo(0f));
            Assert.That(sim.OffsetY(First(sim, 5)), Is.EqualTo(0f));
        }

        [Test]
        public void Keyframe_Loop_Returns_To_Start_And_Repeats_Until_Stop()
        {
            var level = TestUtil.Flat();
            Probe(level, 5);
            Trigger(level, ObjectType.TriggerKeyframe, 1f, ("target", 5), ("duration", 1), ("easing", "linear"), ("loop", true),
                ("x1", 0), ("y1", 3));
            var sim = TestUtil.Sim(level);
            int m = First(sim, 5);
            float max = 0f, minAfterPeak = float.MaxValue;
            bool peaked = false;
            for (int i = 0; i < TestUtil.Seconds(3f); i++)
            {
                sim.Step(TickInput.None);
                float y = sim.OffsetY(m);
                max = Math.Max(max, y);
                if (y > 2.9f) peaked = true;
                if (peaked) minAfterPeak = Math.Min(minAfterPeak, y);
            }
            Assert.That(max, Is.LessThanOrEqualTo(3f + 1e-3));
            Assert.That(max, Is.GreaterThan(2.9f));
            Assert.That(minAfterPeak, Is.LessThan(0.5f), "quay về điểm xuất phát rồi đi lại dù đã quá thời lượng");
        }

        [Test]
        public void Stop_Trigger_Halts_Keyframe_Loop_And_Pause_Resume_Works()
        {
            var level = TestUtil.Flat();
            Probe(level, 5);
            Trigger(level, ObjectType.TriggerKeyframe, 1f, ("target", 5), ("duration", 1), ("loop", true), ("x1", 0), ("y1", 3));
            Trigger(level, ObjectType.TriggerStop, 20f, ("target", 5));
            var sim = TestUtil.Sim(level);
            ToX(sim, 25f);
            int m = First(sim, 5);
            float y = sim.OffsetY(m);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.OffsetY(m), Is.EqualTo(y), "Stop dừng hẳn vòng lặp");

            var level2 = TestUtil.Flat();
            Probe(level2, 5);
            Trigger(level2, ObjectType.TriggerKeyframe, 1f, ("target", 5), ("duration", 1), ("loop", true), ("x1", 0), ("y1", 3));
            Trigger(level2, ObjectType.TriggerStop, 20f, ("target", 5), ("mode", "pause"));
            Trigger(level2, ObjectType.TriggerStop, 40f, ("target", 5), ("mode", "resume"));
            var sim2 = TestUtil.Sim(level2);
            ToX(sim2, 25f);
            float p = sim2.OffsetY(First(sim2, 5));
            TestUtil.Run(sim2, TestUtil.Seconds(0.2f), TickInput.None);
            Assert.That(sim2.OffsetY(First(sim2, 5)), Is.EqualTo(p), "tạm dừng giữ nguyên chỗ");
            ToX(sim2, 45f);
            TestUtil.Run(sim2, TestUtil.Seconds(0.3f), TickInput.None);
            Assert.That(sim2.OffsetY(First(sim2, 5)), Is.Not.EqualTo(p), "tiếp tục thì đi tiếp");
        }

        // ---- Hệ thống ----

        [Test]
        public void Targets_Of_Motion_Triggers_Are_Dynamic()
        {
            var level = TestUtil.Flat();
            foreach (var t in Types)
            {
                int g = 10 + (int)t - 231;
                Probe(level, g);
                Trigger(level, t, 1f, ("target", g), ("follow", g), ("x1", 1), ("y1", 1));
            }
            var sim = TestUtil.Sim(level);
            for (int g = 10; g < 14; g++)
                Assert.That(sim.Level.IsDynamic[First(sim, g)], Is.True, $"group {g}");
        }

        [Test]
        public void Reset_Restarts_Motion_From_Scratch()
        {
            var level = TestUtil.Flat();
            Probe(level, 5);
            Trigger(level, ObjectType.TriggerKeyframe, 1f, ("target", 5), ("duration", 1), ("loop", true), ("x1", 0), ("y1", 3));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.6f), TickInput.None);
            Assert.That(sim.OffsetY(First(sim, 5)), Is.Not.EqualTo(0f));
            var snap = sim.Capture();
            TestUtil.Run(sim, TestUtil.Seconds(0.6f), TickInput.None);
            float later = sim.OffsetY(First(sim, 5));
            sim.Restore(snap);
            TestUtil.Run(sim, TestUtil.Seconds(0.6f), TickInput.None);
            Assert.That(sim.OffsetY(First(sim, 5)), Is.EqualTo(later), "Capture/Restore tiếp tục y hệt");
        }

        // ---- Kiểm tra level, lưu ----

        [Test]
        public void Validator_Warns_About_Keyframe_Without_Points()
        {
            var level = new LevelData();
            level.Objects.Add(Obj(ObjectType.TriggerKeyframe, 5f, 0f, null, P(("target", 3))));
            int bad = level.Objects.Count - 1;
            level.Objects.Add(Obj(ObjectType.TriggerKeyframe, 6f, 0f, null, P(("target", 3), ("x1", 1), ("y1", 0))));
            int ok = level.Objects.Count - 1;
            var issues = LevelValidator.Check(level);
            Assert.That(issues.Any(i => i.ObjectIndex == bad && i.Message.Contains("x1")), Is.True);
            Assert.That(issues.Any(i => i.ObjectIndex == ok && i.Message.Contains("x1")), Is.False);
        }

        [Test]
        public void Params_Are_Clamped_By_The_Baker()
        {
            var level = TestUtil.Flat();
            Probe(level, 5);
            Trigger(level, ObjectType.TriggerAreaMove, 1f, ("target", 5), ("range", 99999), ("dx", 1));
            Trigger(level, ObjectType.TriggerKeyframe, 2f, ("target", 5), ("x1", 99999), ("y1", -99999));
            var baked = LevelBaker.Bake(level, TestUtil.Config());
            var move = baked.Objects.First(o => o.Type == ObjectType.TriggerAreaMove);
            Assert.That(move.Range, Is.EqualTo(LevelBaker.MaxMotionRange));
            var kf = baked.Objects.First(o => o.Type == ObjectType.TriggerKeyframe);
            Assert.That(kf.Path, Is.EqualTo(new[] { LevelBaker.MaxKeyframeOffset, -LevelBaker.MaxKeyframeOffset }));
        }
    }
}
