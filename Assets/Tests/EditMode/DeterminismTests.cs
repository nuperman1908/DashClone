using System;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Tính xác định (GDD 12): cùng input theo tick cho cùng kết quả ở mọi tốc độ khung hình.</summary>
    public class DeterminismTests
    {
        static LevelData Course()
        {
            var l = TestUtil.Flat();
            for (int i = 0; i < 20; i++)
            {
                float x = 8 + i * 9;
                l.Add(ObjectType.Spike, x + 0.5f, 0.5f);
                l.Add(ObjectType.Block, x + 4.5f, 0.5f);
                l.Add(ObjectType.Block, x + 5.5f, 0.5f);
            }
            l.Add(ObjectType.PortalShip, 200f, 3f).Add(ObjectType.OrbYellow, 120f, 2f);
            return l;
        }

        /// <summary>Input giả: bấm/thả theo mẫu cố định của số tick.</summary>
        static TickInput Pattern(int tick) => new TickInput
        {
            Held = (tick / 37) % 3 == 0,
            Pressed = tick % 37 == 0 && (tick / 37) % 3 == 0,
        };

        static PlayerState RunWithFrames(Func<int, double> frameDt, int totalTicks)
        {
            var sim = TestUtil.Sim(Course());
            var runner = new FixedStepRunner();
            int frame = 0;
            while (sim.Tick < totalTicks && sim.Status == SimStatus.Running)
            {
                int n = runner.Advance(frameDt(frame++));
                for (int i = 0; i < n && sim.Tick < totalTicks && sim.Status == SimStatus.Running; i++)
                    sim.Step(Pattern(sim.Tick + 1));
            }
            var p = sim.Players[0];
            p.X += sim.Tick * 1000f; // gộp số tick vào để so sánh một lần
            return p;
        }

        [Test]
        public void Determinism_Same_Result_At_30_60_144_Fps_And_Jitter()
        {
            int total = TestUtil.Seconds(12f);
            var at30 = RunWithFrames(_ => 1.0 / 30, total);
            var at60 = RunWithFrames(_ => 1.0 / 60, total);
            var at144 = RunWithFrames(_ => 1.0 / 144, total);
            var rng = new Random(1234);
            var jitter = RunWithFrames(_ => 0.002 + rng.NextDouble() * 0.05, total);

            Assert.That(at60, Is.EqualTo(at30));
            Assert.That(at144, Is.EqualTo(at30));
            Assert.That(jitter, Is.EqualTo(at30));
        }

        [Test]
        public void Runner_Clamps_Long_Frames()
        {
            var r = new FixedStepRunner();
            int n = r.Advance(5.0);
            Assert.That(n, Is.EqualTo((int)(FixedStepRunner.MaxFrameDelta * PhysicsConfig.TickRate)).Within(1));
        }

        [Test]
        public void Snapshot_Restore_Continues_Identically()
        {
            var sim = TestUtil.Sim(Course());
            for (int t = 1; t <= 600; t++) sim.Step(Pattern(t));
            var snap = sim.Capture();
            for (int t = 601; t <= 1500; t++) sim.Step(Pattern(t));
            var first = sim.Players[0];
            var firstStatus = sim.Status;

            sim.Restore(snap);
            for (int t = 601; t <= 1500; t++) sim.Step(Pattern(t));
            Assert.That(sim.Players[0], Is.EqualTo(first));
            Assert.That(sim.Status, Is.EqualTo(firstStatus));
        }

        /// <summary>Course thêm bộ đếm giờ, Time Event và Advanced Random để kiểm tra trạng thái giờ/ngẫu nhiên cũng tất định.</summary>
        static LevelData LogicCourse()
        {
            var l = TestUtil.Flat(); // không có chướng ngại: icon sống đủ lâu để các Time Event chạy hết
            void Add(ObjectType t, float x, float y, int group, params (string, object)[] kv)
            {
                var o = new LevelObject(t, x, y) { GroupIds = group == 0 ? new int[0] : new[] { group } };
                o.Params = new System.Collections.Generic.Dictionary<string, object>();
                foreach (var (k, v) in kv) o.Params[k] = v;
                l.Objects.Add(o);
            }
            Add(ObjectType.Block, 300f, 6.5f, 1);
            Add(ObjectType.Block, 301f, 6.5f, 2);
            Add(ObjectType.TriggerToggle, 1f, 0f, 11, ("target", 1.0), ("on", false), ("spawnOnly", true));
            Add(ObjectType.TriggerToggle, 1f, 0f, 12, ("target", 2.0), ("on", false), ("spawnOnly", true));
            Add(ObjectType.TriggerTime, 2f, 0f, 0, ("timer", 1.0));
            for (int i = 0; i < 6; i++)
                Add(ObjectType.TriggerTimeEvent, 0f, 0f, 0, ("timer", 1.0), ("time", 1.0 + i * 2.0), ("target", 50.0), ("spawn", true));
            Add(ObjectType.TriggerAdvancedRandom, 1f, 0f, 50, ("g1", 11.0), ("w1", 1.0), ("g2", 12.0), ("w2", 1.0), ("spawnOnly", true));
            return l;
        }

        [Test]
        public void Timers_And_Advanced_Random_Snapshot_Restore_Continues_Identically()
        {
            var sim = TestUtil.Sim(LogicCourse());
            for (int t = 1; t <= 100; t++) sim.Step(Pattern(t));
            var snap = sim.Capture();
            for (int t = 101; t <= 1200; t++) sim.Step(Pattern(t));
            var first = sim.Players[0];
            float timer = sim.TimerValue(1);
            bool hid1 = sim.IsHidden(sim.Level.GroupMembers(1)[0]);
            bool hid2 = sim.IsHidden(sim.Level.GroupMembers(2)[0]);
            Assert.That(timer, Is.GreaterThan(0f));

            sim.Restore(snap);
            for (int t = 101; t <= 1200; t++) sim.Step(Pattern(t));
            Assert.That(sim.Players[0], Is.EqualTo(first));
            Assert.That(sim.TimerValue(1), Is.EqualTo(timer));
            Assert.That(sim.IsHidden(sim.Level.GroupMembers(1)[0]), Is.EqualTo(hid1));
            Assert.That(sim.IsHidden(sim.Level.GroupMembers(2)[0]), Is.EqualTo(hid2));
        }

        /// <summary>Course có đủ 4 loại chuyển động nâng cao chạy cùng lúc, để kiểm tra Capture/Restore giữ nguyên Vel, Path, vòng lặp.</summary>
        static LevelData MotionCourse()
        {
            var l = TestUtil.Flat();
            void Add(ObjectType t, float x, float y, int group, params (string, object)[] kv)
            {
                var o = new LevelObject(t, x, y) { GroupIds = group == 0 ? new int[0] : new[] { group } };
                o.Params = new System.Collections.Generic.Dictionary<string, object>();
                foreach (var (k, v) in kv) o.Params[k] = v;
                l.Objects.Add(o);
            }
            Add(ObjectType.Block, 40.5f, 6.5f, 1);
            Add(ObjectType.Block, 40.5f, 6.5f, 2);
            Add(ObjectType.Block, 40.5f, 6.5f, 3);
            Add(ObjectType.Block, 40.5f, 12.5f, 4);
            Add(ObjectType.Block, 43.5f, 6.5f, 5);
            Add(ObjectType.TriggerAreaMove, 1f, 0f, 0, ("target", 1.0), ("dx", 1.5), ("dy", 0.5), ("range", 60.0), ("duration", 0.0));
            Add(ObjectType.TriggerAreaRotate, 1f, 0f, 0, ("target", 5.0), ("speed", 120.0), ("range", 0.0), ("duration", 0.0), ("center", 3.0));
            Add(ObjectType.TriggerAdvancedFollow, 1f, 0f, 0, ("target", 3.0), ("follow", 4.0), ("speed", 3.0), ("accel", 2.0), ("duration", 0.0));
            Add(ObjectType.TriggerKeyframe, 1f, 0f, 0, ("target", 2.0), ("duration", 1.5), ("easing", "ease in out"), ("loop", true),
                ("x1", 2.0), ("y1", 1.0), ("x2", 2.0), ("y2", 4.0), ("x3", -1.0), ("y3", 3.0));
            return l;
        }

        [Test]
        public void Advanced_Motions_Snapshot_Restore_Continues_Identically()
        {
            var sim = TestUtil.Sim(MotionCourse());
            for (int t = 1; t <= 300; t++) sim.Step(Pattern(t));
            var snap = sim.Capture();
            for (int t = 301; t <= 1200; t++) sim.Step(Pattern(t));
            int[] ms = new[] { 1, 2, 3, 5 }.Select(g => sim.Level.GroupMembers(g)[0]).ToArray();
            var offX = ms.Select(m => sim.OffsetX(m)).ToArray();
            var offY = ms.Select(m => sim.OffsetY(m)).ToArray();
            var rot = ms.Select(m => sim.RotationOf(m)).ToArray();
            Assert.That(offY[1], Is.Not.EqualTo(0f), "Keyframe đã chạy");
            Assert.That(offY[2], Is.Not.EqualTo(0f), "Advanced Follow đã chạy");

            sim.Restore(snap);
            for (int t = 301; t <= 1200; t++) sim.Step(Pattern(t));
            for (int i = 0; i < ms.Length; i++)
            {
                Assert.That(sim.OffsetX(ms[i]), Is.EqualTo(offX[i]), $"offX {i}");
                Assert.That(sim.OffsetY(ms[i]), Is.EqualTo(offY[i]), $"offY {i}");
                Assert.That(sim.RotationOf(ms[i]), Is.EqualTo(rot[i]), $"rot {i}");
            }
        }

        [Test]
        public void Replay_Record_And_Playback_Match()
        {
            var sim = TestUtil.Sim(Course());
            var rec = new Replay();
            for (int t = 1; t <= 2000 && sim.Status == SimStatus.Running; t++)
            {
                var input = Pattern(t);
                rec.Record(t, input);
                sim.Step(input);
            }
            var expected = sim.Players[0];
            var json = rec.ToJson();

            var sim2 = TestUtil.Sim(Course());
            Replay.Run(sim2, Replay.FromJson(json));
            Assert.That(sim2.Players[0], Is.EqualTo(expected));
        }

        [Test]
        public void Step_Does_Not_Allocate()
        {
#if DASHCLONE_DOTNET
            var sim = TestUtil.Sim(Course());
            for (int t = 1; t <= 50; t++) sim.Step(Pattern(t)); // làm nóng JIT
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int t = 51; t <= 2000 && sim.Status == SimStatus.Running; t++)
            {
                sim.Step(Pattern(t));
                sim.Events.Clear();
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0), "GameSimulation.Step không được cấp phát (TECH_PLAN 1 #7)");
#else
            Assert.Pass("Đo cấp phát bằng Profiler trong Unity; kiểm chặt ở harness dotnet.");
#endif
        }
    }
}
