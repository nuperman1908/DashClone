using System;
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
