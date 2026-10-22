using System;
using System.Diagnostics;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>
    /// Mốc 20.000 object (FDD 8, IMPLEMENTATION 8.5): đo thời gian bake và mô phỏng. Ngưỡng rộng để không chập chờn
    /// trên máy chậm; con số thật được in ra để so với ngân sách frame (60 FPS = 16,6 ms).
    /// </summary>
    public class ScaleTests
    {
        const int Count = 20000;

        static LevelData Spread()
        {
            // Rải đều 20.000 object trên 5.000 block: sàn, khối bậc thang, gai, cưa, pad, trigger.
            var l = new LevelData { Name = "scale-spread" };
            var rnd = new Random(1234);
            for (int i = 0; i < Count - 1; i++)
            {
                float x = (float)(rnd.NextDouble() * 4990.0) + 5f;
                int k = i % 8;
                ObjectType t = k == 0 ? ObjectType.Spike
                    : k == 1 ? ObjectType.Saw
                    : k == 2 ? ObjectType.Slope
                    : k == 3 ? ObjectType.PadYellow
                    : k == 4 ? ObjectType.TriggerMove
                    : k == 5 ? ObjectType.Slab
                    : ObjectType.Block;
                float y = 1f + rnd.Next(0, 6);
                l.Objects.Add(new LevelObject(t, x, y));
            }
            l.Objects.Add(new LevelObject(ObjectType.FinishLine, 5000f, 0f));
            return l;
        }

        static LevelData Dense()
        {
            // Mọi object dồn vào 200 block đầu: ô lưới đầy nhất mà người dùng có thể vẽ.
            var l = new LevelData { Name = "scale-dense" };
            for (int i = 0; i < Count - 1; i++)
                l.Objects.Add(new LevelObject(i % 2 == 0 ? ObjectType.Block : ObjectType.Spike, 5f + (i % 200), 1f + (i / 200) % 100));
            l.Objects.Add(new LevelObject(ObjectType.FinishLine, 5000f, 0f));
            return l;
        }

        static LevelData TeleportsWithoutExit()
        {
            // Trường hợp xấu nhất của PairTeleports: nhiều portal vào, không có portal ra.
            var l = new LevelData { Name = "scale-teleport" };
            for (int i = 0; i < Count - 1; i++)
                l.Objects.Add(new LevelObject(ObjectType.PortalTeleportIn, 5f + i * 0.2f, 3f));
            l.Objects.Add(new LevelObject(ObjectType.FinishLine, 5000f, 0f));
            return l;
        }

        static double TimeMs(Action a)
        {
            var sw = Stopwatch.StartNew();
            a();
            return sw.Elapsed.TotalMilliseconds;
        }

        static void Report(string what, double ms) => Console.WriteLine($"[Scale] {what}: {ms:F1} ms");

        [TestCase("spread")]
        [TestCase("dense")]
        [TestCase("teleport")]
        public void Bake_20000_Objects_Is_Fast_Enough(string kind)
        {
            var level = kind == "spread" ? Spread() : kind == "dense" ? Dense() : TeleportsWithoutExit();
            Assert.That(level.Objects.Count, Is.EqualTo(Count));
            var cfg = TestUtil.Config();
            LevelBaker.Bake(level, cfg); // làm nóng JIT
            double best = double.MaxValue;
            for (int i = 0; i < 3; i++) best = Math.Min(best, TimeMs(() => LevelBaker.Bake(level, cfg)));
            Report("bake " + kind, best);
            // Editor bake lại mỗi lần Revision đổi, nên cần dưới vài frame.
            Assert.That(best, Is.LessThan(250), "Bake 20.000 object quá chậm cho việc bake mỗi lần sửa");
        }

        [TestCase("spread")]
        [TestCase("dense")]
        public void Simulation_Step_At_20000_Objects_Fits_Frame_Budget(string kind)
        {
            var level = kind == "spread" ? Spread() : Dense();
            var cfg = TestUtil.Config();
            level.StartSpeed = 4;
            var sim = new GameSimulation(LevelBaker.Bake(level, cfg), cfg) { IgnoreDamage = true };
            int ticks = 240 * 60;

            // Bất tử để cube đi hết đoạn đo: ta đo chi phí Step, không đo khả năng thắng.
            double worstFrameMs = 0, total = 0;
            int steps = 0;
            while (steps < ticks && sim.Status == SimStatus.Running)
            {
                // Một frame 60 Hz = 4 tick.
                var sw = Stopwatch.StartNew();
                for (int k = 0; k < 4 && sim.Status == SimStatus.Running; k++) { sim.Step(TestUtil.HoldFromStart(steps + k + 1)); }
                double ms = sw.Elapsed.TotalMilliseconds;
                total += ms;
                if (ms > worstFrameMs) worstFrameMs = ms;
                steps += 4;
            }
            Report($"sim {kind}: mean/frame {total / (ticks / 4):F3} ms, worst frame", worstFrameMs);
            Assert.That(worstFrameMs, Is.LessThan(8), "Mô phỏng một frame (4 tick) vượt nửa ngân sách 16,6 ms");
        }

#if DASHCLONE_DOTNET
        [Test]
        public void Simulation_Step_Does_Not_Allocate_At_20000_Objects()
        {
            var cfg = TestUtil.Config();
            var level = Spread();
            level.StartSpeed = 4;
            var sim = new GameSimulation(LevelBaker.Bake(level, cfg), cfg) { IgnoreDamage = true };
            for (int t = 1; t <= 480 && sim.Status == SimStatus.Running; t++) sim.Step(TestUtil.HoldFromStart(t));
            Assume.That(sim.Status, Is.EqualTo(SimStatus.Running), "Mô phỏng kết thúc trước khi đo cấp phát");
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int t = 0; t < 1200 && sim.Status == SimStatus.Running; t++) sim.Step(TickInput.Hold);
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Console.WriteLine($"[Scale] alloc in 1200 ticks: {bytes} B");
            Assert.That(bytes, Is.EqualTo(0));
        }
#endif
    }
}
