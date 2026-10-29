using System;
using System.Collections.Generic;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>E16 (FDD_GDObjectEditor): trigger Rotate, Scale, Follow, Shake và Stop trên chúng.</summary>
    public class MotionTriggerTests
    {
        const float Eps = 1e-4f;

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

        static int Index(GameSimulation sim, ObjectType type) => Array.FindIndex(sim.Level.Objects, o => o.Type == type);

        /// <summary>Block trên cao ở (x, 6.5) thuộc group <paramref name="group"/>, ngoài tầm người chơi.</summary>
        static void Block(LevelData level, float x, int group, float y = 6.5f)
            => level.Objects.Add(Obj(ObjectType.Block, x, y, new[] { group }));

        static void Trigger(LevelData level, ObjectType type, float x, params (string k, object v)[] p)
            => level.Objects.Add(Obj(type, x, 0f, null, P(p)));

        /// <summary>Block group 3 ở (40.5, 6.5) và một trigger Rotate lúc x = 1.</summary>
        static GameSimulation RotateSim(float degrees, float duration, float centerGroup = 0, bool lockRot = false)
        {
            var level = TestUtil.Flat();
            Block(level, 40.5f, 3);
            Trigger(level, ObjectType.TriggerRotate, 1f, ("target", 3), ("degrees", degrees), ("duration", duration), ("easing", "linear"),
                ("center", (int)centerGroup), ("lockRot", lockRot));
            return TestUtil.Sim(level);
        }

        // ---- Đăng ký ----

        [Test]
        public void Ids_Registry_And_Category()
        {
            Assert.That((int)ObjectType.TriggerRotate, Is.EqualTo(201));
            Assert.That((int)ObjectType.TriggerScale, Is.EqualTo(202));
            Assert.That((int)ObjectType.TriggerFollow, Is.EqualTo(203));
            Assert.That((int)ObjectType.TriggerShake, Is.EqualTo(209));
            foreach (var t in new[] { ObjectType.TriggerRotate, ObjectType.TriggerScale, ObjectType.TriggerFollow, ObjectType.TriggerShake })
            {
                Assert.That(ObjectRegistry.CategoryOf(t), Is.EqualTo(ObjectCategory.Script), t.ToString());
                Assert.That(EditorPalette.All, Does.Contain(t), t.ToString());
            }
        }

        // ---- Rotate ----

        [Test]
        public void Rotate_Turns_Hitbox_Into_Oriented_Box()
        {
            var sim = RotateSim(45f, 0.5f);
            int b = Index(sim, ObjectType.Block);
            Assert.That(sim.RotationOf(b), Is.EqualTo(0f));
            Assert.That(sim.ShapeOf(b).Kind, Is.EqualTo(ShapeKind.Box));
            ToX(sim, 15f);
            Assert.That(sim.RotationOf(b), Is.EqualTo(-Math.PI / 4).Within(Eps), "Rot theo chiều kim đồng hồ = âm trong sim");
            var shape = sim.ShapeOf(b);
            Assert.That(shape.Kind, Is.EqualTo(ShapeKind.Oriented));
            Assert.That(shape.Bounds.Width, Is.EqualTo(Math.Sqrt(2)).Within(0.01), "hộp 1x1 xoay 45° có AABB rộng √2");
            Assert.That(shape.CenterX, Is.EqualTo(40.5f).Within(Eps));
            Assert.That(shape.CenterY, Is.EqualTo(6.5f).Within(Eps));
            Assert.That(sim.BoundsOf(b).Width, Is.EqualTo(shape.Bounds.Width).Within(Eps));
        }

        [Test]
        public void Rotate_Marks_Target_Dynamic()
        {
            var sim = RotateSim(90f, 1f);
            Assert.That(sim.Level.IsDynamic[Index(sim, ObjectType.Block)], Is.True);
        }

        [Test]
        public void Rotate_Progresses_Linearly_Over_Duration()
        {
            var sim = RotateSim(180f, 2f);
            int b = Index(sim, ObjectType.Block);
            ToX(sim, 6f);
            float mid = sim.RotationOf(b);
            Assert.That(mid, Is.LessThan(-0.2f).And.GreaterThan(-(float)Math.PI + 0.2f), "đang quay dở");
            ToX(sim, 40f);
            Assert.That(sim.RotationOf(b), Is.EqualTo(-Math.PI).Within(Eps));
        }

        [Test]
        public void Rotate_About_Center_Group_Orbits_And_Spins()
        {
            var level = TestUtil.Flat();
            Block(level, 12.5f, 3);
            Block(level, 10.5f, 5); // tâm quay, không bị trigger tác động
            Trigger(level, ObjectType.TriggerRotate, 1f, ("target", 3), ("degrees", 90), ("duration", 1f), ("easing", "linear"), ("center", 5));
            var sim = TestUtil.Sim(level);
            int b = Array.FindIndex(sim.Level.Objects, o => o.Type == ObjectType.Block && o.X == 12.5f);
            int c = Array.FindIndex(sim.Level.Objects, o => o.Type == ObjectType.Block && o.X == 10.5f);
            ToX(sim, 25f);
            // (2, 0) quay 90° theo chiều kim đồng hồ quanh tâm thành (0, -2): độ dời (-2, -2).
            Assert.That(sim.OffsetX(b), Is.EqualTo(-2f).Within(0.001f));
            Assert.That(sim.OffsetY(b), Is.EqualTo(-2f).Within(0.001f));
            Assert.That(sim.RotationOf(b), Is.EqualTo(-Math.PI / 2).Within(Eps));
            Assert.That(sim.OffsetX(c), Is.EqualTo(0f));
            Assert.That(sim.RotationOf(c), Is.EqualTo(0f));
        }

        [Test]
        public void Rotate_LockRot_Orbits_Without_Self_Rotation()
        {
            var level = TestUtil.Flat();
            Block(level, 12.5f, 3);
            Block(level, 10.5f, 5);
            Trigger(level, ObjectType.TriggerRotate, 1f, ("target", 3), ("degrees", 90), ("duration", 1f), ("easing", "linear"), ("center", 5), ("lockRot", true));
            var sim = TestUtil.Sim(level);
            int b = Array.FindIndex(sim.Level.Objects, o => o.Type == ObjectType.Block && o.X == 12.5f);
            ToX(sim, 25f);
            Assert.That(sim.OffsetY(b), Is.EqualTo(-2f).Within(0.001f), "vẫn quay quanh tâm");
            Assert.That(sim.RotationOf(b), Is.EqualTo(0f), "nhưng không tự xoay");
            Assert.That(sim.ShapeOf(b).Kind, Is.EqualTo(ShapeKind.Box));
        }

        [Test]
        public void Rotate_Own_Center_Keeps_Position()
        {
            var sim = RotateSim(90f, 0.5f);
            int b = Index(sim, ObjectType.Block);
            ToX(sim, 20f);
            Assert.That(sim.OffsetX(b), Is.EqualTo(0f));
            Assert.That(sim.OffsetY(b), Is.EqualTo(0f));
        }

        [Test]
        public void Rotate_Slope_Does_Not_Self_Rotate()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.Slope, 40.5f, 6.5f, new[] { 3 }));
            Trigger(level, ObjectType.TriggerRotate, 1f, ("target", 3), ("degrees", 90), ("duration", 0.5f), ("easing", "linear"));
            var sim = TestUtil.Sim(level);
            int s = Index(sim, ObjectType.Slope);
            ToX(sim, 20f);
            Assert.That(sim.RotationOf(s), Is.EqualTo(0f));
        }

        [Test]
        public void Rotate_Accepts_More_Than_Initial_Task_Capacity()
        {
            var level = TestUtil.Flat();
            Block(level, 100.5f, 3);
            int n = GameSimulation.InitialTaskCapacity + 6;
            for (int k = 0; k < n; k++)
                Trigger(level, ObjectType.TriggerRotate, 1f + k * 0.05f, ("target", 3), ("degrees", 1), ("duration", 5f), ("easing", "linear"));
            var sim = TestUtil.Sim(level);
            int b = Index(sim, ObjectType.Block);
            ToX(sim, 90f);
            Assert.That(sim.RotationOf(b), Is.EqualTo(-n * Math.PI / 180.0).Within(0.001), "không trigger nào bị bỏ");
        }

        // ---- Scale ----

        static GameSimulation ScaleSim(params float[] factors)
        {
            var level = TestUtil.Flat();
            Block(level, 40.5f, 3);
            for (int k = 0; k < factors.Length; k++)
                Trigger(level, ObjectType.TriggerScale, 1f + k, ("target", 3), ("factor", factors[k]), ("duration", 0.1f), ("easing", "linear"));
            return TestUtil.Sim(level);
        }

        [Test]
        public void Scale_Changes_Visual_Only_Not_Hitbox()
        {
            var sim = ScaleSim(2f);
            int b = Index(sim, ObjectType.Block);
            var before = sim.ShapeOf(b);
            Assert.That(sim.ScaleOf(b), Is.EqualTo(1f));
            ToX(sim, 15f);
            Assert.That(sim.ScaleOf(b), Is.EqualTo(2f).Within(Eps));
            var after = sim.ShapeOf(b);
            Assert.That(after.Bounds.Width, Is.EqualTo(before.Bounds.Width).Within(Eps));
            Assert.That(after.CenterX, Is.EqualTo(before.CenterX));
        }

        [Test]
        public void Scale_Stacks_And_Clamps_To_Max()
        {
            var sim = ScaleSim(10f, 10f);
            int b = Index(sim, ObjectType.Block);
            ToX(sim, 25f);
            Assert.That(sim.ScaleOf(b), Is.EqualTo(LevelSerializer.MaxScale).Within(Eps), "10 × 10 bị chặn ở 16");
        }

        [Test]
        public void Scale_Clamps_To_Min()
        {
            var sim = ScaleSim(0.1f, 0.1f);
            int b = Index(sim, ObjectType.Block);
            ToX(sim, 25f);
            Assert.That(sim.ScaleOf(b), Is.EqualTo(1f / LevelSerializer.MaxScale).Within(Eps));
        }

        [Test]
        public void Scale_About_Center_Group_Pushes_Away()
        {
            var level = TestUtil.Flat();
            Block(level, 12.5f, 3);
            Block(level, 10.5f, 5);
            Trigger(level, ObjectType.TriggerScale, 1f, ("target", 3), ("factor", 2f), ("duration", 1f), ("easing", "linear"), ("center", 5));
            var sim = TestUtil.Sim(level);
            int b = Array.FindIndex(sim.Level.Objects, o => o.Type == ObjectType.Block && o.X == 12.5f);
            ToX(sim, 25f);
            Assert.That(sim.ScaleOf(b), Is.EqualTo(2f).Within(Eps));
            Assert.That(sim.OffsetX(b), Is.EqualTo(2f).Within(0.001f), "cách tâm 2 → cách tâm 4");
            Assert.That(sim.OffsetY(b), Is.EqualTo(0f).Within(Eps));
        }

        // ---- Follow ----

        /// <summary>Block group 2 chạy bởi Move (10, 4) trong 2 giây; block group 3 theo nó.</summary>
        static LevelData FollowLevel(float xMod, float yMod, float duration, float stopAtX = -1f)
        {
            var level = TestUtil.Flat();
            Block(level, 40.5f, 2, 8.5f);
            Block(level, 40.5f, 3, 6.5f);
            Trigger(level, ObjectType.TriggerFollow, 1f, ("target", 3), ("follow", 2), ("xMod", xMod), ("yMod", yMod), ("duration", duration));
            Trigger(level, ObjectType.TriggerMove, 1.5f, ("target", 2), ("dx", 10), ("dy", 4), ("duration", 2f), ("easing", "linear"));
            if (stopAtX >= 0f) Trigger(level, ObjectType.TriggerStop, stopAtX, ("target", 3));
            return level;
        }

        static (int leader, int follower) FollowIds(GameSimulation sim)
        {
            int lead = Array.FindIndex(sim.Level.Objects, o => o.Type == ObjectType.Block && o.Y == 8.5f);
            int follow = Array.FindIndex(sim.Level.Objects, o => o.Type == ObjectType.Block && o.Y == 6.5f);
            return (lead, follow);
        }

        [Test]
        public void Follow_Applies_Scaled_Displacement_Of_Referenced_Group()
        {
            var sim = TestUtil.Sim(FollowLevel(0.5f, -1f, 0f));
            var (lead, follow) = FollowIds(sim);
            ToX(sim, 40f);
            Assert.That(sim.OffsetX(lead), Is.EqualTo(10f).Within(0.001f));
            Assert.That(sim.OffsetX(follow), Is.EqualTo(5f).Within(0.001f), "xMod 0.5");
            Assert.That(sim.OffsetY(follow), Is.EqualTo(-4f).Within(0.001f), "yMod -1 đảo chiều");
        }

        [Test]
        public void Follow_With_Duration_Ends_And_Stops_Tracking()
        {
            // Theo 0.5 giây rồi thôi: block group 3 chỉ nhận phần đầu của 10 đơn vị.
            var sim = TestUtil.Sim(FollowLevel(1f, 1f, 0.5f));
            var (lead, follow) = FollowIds(sim);
            ToX(sim, 40f);
            Assert.That(sim.OffsetX(lead), Is.EqualTo(10f).Within(0.001f));
            Assert.That(sim.OffsetX(follow), Is.GreaterThan(1f).And.LessThan(4f));
        }

        [Test]
        public void Stop_Ends_Follow()
        {
            var sim = TestUtil.Sim(FollowLevel(1f, 1f, 0f, stopAtX: 8f));
            var (lead, follow) = FollowIds(sim);
            ToX(sim, 12f);
            float frozen = sim.OffsetX(follow);
            Assert.That(frozen, Is.GreaterThan(0.5f).And.LessThan(6f), "đã theo một phần");
            ToX(sim, 40f);
            Assert.That(sim.OffsetX(lead), Is.EqualTo(10f).Within(0.001f));
            Assert.That(sim.OffsetX(follow), Is.EqualTo(frozen), "Stop dừng Follow");
        }

        [Test]
        public void Follow_Empty_Reference_Group_Is_Harmless()
        {
            var level = TestUtil.Flat();
            Block(level, 40.5f, 3);
            Trigger(level, ObjectType.TriggerFollow, 1f, ("target", 3), ("follow", 9));
            var sim = TestUtil.Sim(level);
            ToX(sim, 20f);
            Assert.That(sim.OffsetX(Index(sim, ObjectType.Block)), Is.EqualTo(0f));
        }

        // ---- Stop ----

        [Test]
        public void Stop_Freezes_Rotate_At_Current_Angle()
        {
            var level = TestUtil.Flat();
            Block(level, 40.5f, 3);
            Trigger(level, ObjectType.TriggerRotate, 1f, ("target", 3), ("degrees", 360), ("duration", 2f), ("easing", "linear"));
            Trigger(level, ObjectType.TriggerStop, 8f, ("target", 3));
            var sim = TestUtil.Sim(level);
            int b = Index(sim, ObjectType.Block);
            ToX(sim, 12f);
            float frozen = sim.RotationOf(b);
            Assert.That(frozen, Is.LessThan(-0.5f).And.GreaterThan(-(float)(2 * Math.PI) + 0.5f));
            TestUtil.Run(sim, TestUtil.Seconds(3f), TickInput.None);
            Assert.That(sim.RotationOf(b), Is.EqualTo(frozen));
        }

        // ---- Shake ----

        static GameSimulation ShakeSim(float strength, float duration, float interval = 0f)
        {
            var level = TestUtil.Flat();
            Trigger(level, ObjectType.TriggerShake, 1f, ("strength", strength), ("duration", duration), ("interval", interval));
            return TestUtil.Sim(level);
        }

        /// <summary>Chạy tới hết rung, ghi (tick, dx, dy) mỗi tick đang rung.</summary>
        static List<(int tick, float dx, float dy)> Record(GameSimulation sim, int ticks)
        {
            var list = new List<(int, float, float)>();
            for (int i = 0; i < ticks && sim.Status == SimStatus.Running; i++)
            {
                sim.Step(TickInput.None);
                if (sim.ShakeOffset(out float dx, out float dy)) list.Add((sim.Tick, dx, dy));
            }
            return list;
        }

        [Test]
        public void Shake_Is_Idle_Before_Trigger_And_After_Duration()
        {
            var sim = ShakeSim(10f, 1f);
            Assert.That(sim.ShakeOffset(out _, out _), Is.False);
            var samples = Record(sim, TestUtil.Seconds(3f));
            Assert.That(samples.Count, Is.InRange(TestUtil.Seconds(1f) - 2, TestUtil.Seconds(1f) + 2), "rung đúng một giây");
            Assert.That(sim.ShakeOffset(out float dx, out float dy), Is.False);
            Assert.That(dx, Is.EqualTo(0f));
            Assert.That(dy, Is.EqualTo(0f));
        }

        [Test]
        public void Shake_Amplitude_Is_Bounded_And_Fades_Out()
        {
            var sim = ShakeSim(10f, 1f);
            var samples = Record(sim, TestUtil.Seconds(3f));
            int t0 = samples[0].tick, total = TestUtil.Seconds(1f);
            float max = 10f * GameSimulation.ShakeAmplitude;
            bool moved = false;
            foreach (var (tick, dx, dy) in samples)
            {
                float bound = max * (1f - (tick - t0) / (float)total) + Eps;
                Assert.That(Math.Abs(dx), Is.LessThanOrEqualTo(bound), $"dx tick {tick}");
                Assert.That(Math.Abs(dy), Is.LessThanOrEqualTo(bound), $"dy tick {tick}");
                if (dx != 0f || dy != 0f) moved = true;
            }
            Assert.That(moved, Is.True);
        }

        [Test]
        public void Shake_Holds_Value_For_Interval_And_Is_Deterministic()
        {
            var a = Record(ShakeSim(10f, 1f, 0.1f), TestUtil.Seconds(2f));
            var b = Record(ShakeSim(10f, 1f, 0.1f), TestUtil.Seconds(2f));
            Assert.That(b, Is.EqualTo(a), "cùng level, cùng tick → cùng độ lệch");
            int step = TestUtil.Seconds(0.1f);
            // Hai tick liền trong cùng một chu kỳ lấy mẫu cho cùng hướng (chỉ biên độ giảm dần).
            for (int i = 1; i < a.Count; i++)
            {
                if ((a[i].tick - a[0].tick) % step == 0) continue;
                Assert.That(Math.Sign(a[i].dx), Is.EqualTo(Math.Sign(a[i - 1].dx)), $"tick {a[i].tick}");
            }
        }

        [Test]
        public void Shake_Strength_Zero_Does_Nothing()
        {
            var sim = ShakeSim(0f, 1f);
            Assert.That(Record(sim, TestUtil.Seconds(2f)), Is.Empty);
        }

        [Test]
        public void Shake_Does_Not_Affect_Physics()
        {
            var plain = TestUtil.Sim(TestUtil.Flat());
            var shaky = ShakeSim(50f, 2f);
            TestUtil.Run(plain, 600, TestUtil.HoldFromStart);
            TestUtil.Run(shaky, 600, TestUtil.HoldFromStart);
            Assert.That(shaky.Players[0].X, Is.EqualTo(plain.Players[0].X));
            Assert.That(shaky.Players[0].Y, Is.EqualTo(plain.Players[0].Y));
        }

        // ---- Snapshot ----

        [Test]
        public void Restore_Brings_Back_Running_Rotate()
        {
            var sim = RotateSim(180f, 2f);
            int b = Index(sim, ObjectType.Block);
            ToX(sim, 5f);
            float captured = sim.RotationOf(b);
            var snap = sim.Capture();
            ToX(sim, 40f);
            Assert.That(sim.RotationOf(b), Is.EqualTo(-Math.PI).Within(Eps));
            sim.Restore(snap);
            Assert.That(sim.RotationOf(b), Is.EqualTo(captured));
            ToX(sim, 40f);
            Assert.That(sim.RotationOf(b), Is.EqualTo(-Math.PI).Within(Eps), "tác vụ đang chạy được khôi phục và chạy tiếp");
        }

        [Test]
        public void Restore_Brings_Back_Scale_And_Follow()
        {
            var level = FollowLevel(1f, 1f, 0f);
            Trigger(level, ObjectType.TriggerScale, 2f, ("target", 3), ("factor", 4f), ("duration", 3f), ("easing", "linear"));
            var sim = TestUtil.Sim(level);
            var (lead, follow) = FollowIds(sim);
            ToX(sim, 8f);
            float offX = sim.OffsetX(follow), scale = sim.ScaleOf(follow);
            var snap = sim.Capture();
            ToX(sim, 40f);
            float endX = sim.OffsetX(follow), endScale = sim.ScaleOf(follow);
            sim.Restore(snap);
            Assert.That(sim.OffsetX(follow), Is.EqualTo(offX));
            Assert.That(sim.ScaleOf(follow), Is.EqualTo(scale));
            ToX(sim, 40f);
            Assert.That(sim.OffsetX(follow), Is.EqualTo(endX).Within(Eps));
            Assert.That(sim.ScaleOf(follow), Is.EqualTo(endScale).Within(Eps));
            Assert.That(sim.OffsetX(lead), Is.EqualTo(10f).Within(0.001f));
        }

        [Test]
        public void Restore_Brings_Back_Shake()
        {
            var sim = ShakeSim(10f, 2f);
            ToX(sim, 3f);
            Assert.That(sim.ShakeOffset(out _, out _), Is.True);
            var snap = sim.Capture();
            TestUtil.Run(sim, TestUtil.Seconds(3f), TickInput.None);
            Assert.That(sim.ShakeOffset(out _, out _), Is.False);
            sim.Restore(snap);
            Assert.That(sim.ShakeOffset(out _, out _), Is.True);
        }

        // ---- Bake, schema, validator, lưu ----

        [Test]
        public void Baker_Clamps_Out_Of_Range_Params()
        {
            var level = TestUtil.Flat();
            Block(level, 40.5f, 3);
            Trigger(level, ObjectType.TriggerRotate, 1f, ("target", 3), ("degrees", 99999f));
            Trigger(level, ObjectType.TriggerScale, 2f, ("target", 3), ("factor", 100f));
            Trigger(level, ObjectType.TriggerShake, 3f, ("strength", 999f), ("duration", 1f));
            var sim = TestUtil.Sim(level);
            Assert.That(sim.Level.Objects[Index(sim, ObjectType.TriggerRotate)].Degrees, Is.EqualTo(LevelBaker.MaxRotateDegrees));
            Assert.That(sim.Level.Objects[Index(sim, ObjectType.TriggerScale)].Factor, Is.EqualTo(LevelBaker.MaxScaleFactor));
            Assert.That(sim.Level.Objects[Index(sim, ObjectType.TriggerShake)].Strength, Is.EqualTo(LevelBaker.MaxShakeStrength));
        }

        [Test]
        public void Schema_Has_Expected_Params()
        {
            Assert.That(ParamSchema.For(ObjectType.TriggerRotate).Select(d => d.Key), Is.SupersetOf(new[] { "target", "degrees", "duration", "easing", "center", "lockRot" }));
            Assert.That(ParamSchema.For(ObjectType.TriggerScale).Select(d => d.Key), Is.SupersetOf(new[] { "target", "factor", "duration", "easing", "center" }));
            Assert.That(ParamSchema.For(ObjectType.TriggerFollow).Select(d => d.Key), Is.SupersetOf(new[] { "target", "follow", "xMod", "yMod", "duration" }));
            Assert.That(ParamSchema.For(ObjectType.TriggerShake).Select(d => d.Key), Is.SupersetOf(new[] { "strength", "interval", "duration" }));
            Assert.That(ParamSchema.Find(ObjectType.TriggerScale, "factor").Default, Is.EqualTo(2.0));
            Assert.That(ParamSchema.Find(ObjectType.TriggerRotate, "degrees").Default, Is.EqualTo(90.0));
            foreach (var t in new[] { ObjectType.TriggerRotate, ObjectType.TriggerScale, ObjectType.TriggerFollow, ObjectType.TriggerShake })
                Assert.That(ParamSchema.Help(t), Is.Not.Empty, t.ToString());
        }

        [Test]
        public void GroupKeys_Include_Center_And_Follow()
        {
            Assert.That(EditorQueries.GroupKeys(ObjectType.TriggerRotate), Is.EquivalentTo(new[] { "target", "center" }));
            Assert.That(EditorQueries.GroupKeys(ObjectType.TriggerScale), Is.EquivalentTo(new[] { "target", "center" }));
            Assert.That(EditorQueries.GroupKeys(ObjectType.TriggerFollow), Is.EquivalentTo(new[] { "target", "follow" }));
            Assert.That(EditorQueries.GroupKeys(ObjectType.TriggerShake), Is.Empty);
            Assert.That(EditorQueries.TargetsGroup(ObjectType.TriggerShake), Is.False);
        }

        [Test]
        public void UsedGroups_And_Remap_Cover_Center_And_Follow()
        {
            var level = TestUtil.Flat();
            Trigger(level, ObjectType.TriggerRotate, 1f, ("target", 4), ("center", 6));
            Trigger(level, ObjectType.TriggerFollow, 2f, ("target", 4), ("follow", 8));
            Assert.That(EditorQueries.UsedGroups(level), Is.SupersetOf(new[] { 4, 6, 8 }));

            var pasted = new List<LevelObject>
            {
                Obj(ObjectType.Block, 5.5f, 0.5f, new[] { 4 }),
                Obj(ObjectType.Block, 6.5f, 0.5f, new[] { 6 }),
                Obj(ObjectType.TriggerRotate, 3f, 0f, null, P(("target", 4), ("center", 6))),
                Obj(ObjectType.TriggerFollow, 4f, 0f, null, P(("target", 4), ("follow", 6))),
            };
            var map = EditorQueries.RemapGroups(pasted, new HashSet<int> { 1 });
            Assert.That(map[4], Is.EqualTo(2));
            Assert.That(map[6], Is.EqualTo(3));
            Assert.That(pasted[2].GetFloat("target", 0f), Is.EqualTo(2f));
            Assert.That(pasted[2].GetFloat("center", 0f), Is.EqualTo(3f), "center được trỏ sang group mới");
            Assert.That(pasted[3].GetFloat("follow", 0f), Is.EqualTo(3f), "follow được trỏ sang group mới");
        }

        [Test]
        public void Validator_Warns_On_Bad_Center_And_Follow()
        {
            var level = TestUtil.Flat();
            Block(level, 5.5f, 1);
            Trigger(level, ObjectType.TriggerRotate, 1f, ("target", 1), ("center", 9));
            int rot = level.Objects.Count - 1;
            Trigger(level, ObjectType.TriggerFollow, 2f, ("target", 1));
            int noFollow = level.Objects.Count - 1;
            Trigger(level, ObjectType.TriggerFollow, 3f, ("target", 1), ("follow", 1));
            int self = level.Objects.Count - 1;
            Trigger(level, ObjectType.TriggerRotate, 4f, ("target", 1));
            int ok = level.Objects.Count - 1;
            var issues = LevelValidator.Check(level);
            Assert.That(issues.Any(i => i.ObjectIndex == rot && i.Message.Contains("center")), Is.True);
            Assert.That(issues.Any(i => i.ObjectIndex == noFollow && i.Message.Contains("follow")), Is.True);
            Assert.That(issues.Any(i => i.ObjectIndex == self && i.Message.Contains("follow")), Is.True);
            Assert.That(issues.Any(i => i.ObjectIndex == ok), Is.False, "center = 0 hợp lệ");
        }

        [Test]
        public void Serializer_Round_Trips_Params()
        {
            var level = TestUtil.Flat();
            Block(level, 5.5f, 1);
            Trigger(level, ObjectType.TriggerRotate, 1f, ("target", 1), ("degrees", -450f), ("center", 2), ("lockRot", true));
            Trigger(level, ObjectType.TriggerShake, 2f, ("strength", 7.5f), ("interval", 0.2f), ("duration", 3f));
            var back = LevelSerializer.FromJson(LevelSerializer.ToJson(level));
            var rot = back.Objects.Single(o => o.Type == ObjectType.TriggerRotate);
            Assert.That(rot.GetFloat("degrees", 0f), Is.EqualTo(-450f));
            Assert.That(rot.GetFloat("center", 0f), Is.EqualTo(2f));
            Assert.That(rot.GetBool("lockRot", false), Is.True);
            var shake = back.Objects.Single(o => o.Type == ObjectType.TriggerShake);
            Assert.That(shake.GetFloat("strength", 0f), Is.EqualTo(7.5f));
            Assert.That(shake.GetFloat("interval", 0f), Is.EqualTo(0.2f).Within(Eps));
        }
    }
}
