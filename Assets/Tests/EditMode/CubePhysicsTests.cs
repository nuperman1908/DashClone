using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Khóa số liệu cube ở GDD 4.2 và 12.</summary>
    public class CubePhysicsTests
    {
        const float Tol = 0.05f;

        [Test]
        public void Cube_Jump_Apex()
        {
            var sim = TestUtil.Sim(TestUtil.Flat());
            float apex = TestUtil.MaxBottom(sim, TestUtil.Seconds(0.6f), TestUtil.TapAt1);
            Assert.That(apex, Is.EqualTo(2.1333f).Within(Tol));
        }

        [Test]
        public void Cube_Hold_Jump_Apex()
        {
            var sim = TestUtil.Sim(TestUtil.Flat());
            // Giữ tới khi rơi rồi thả trước khi chạm đất để không auto-jump.
            float apex = TestUtil.MaxBottom(sim, TestUtil.Seconds(0.3f), TestUtil.HoldFromStart);
            apex = System.Math.Max(apex, TestUtil.MaxBottom(sim, TestUtil.Seconds(0.3f), _ => TickInput.None));
            Assert.That(apex, Is.EqualTo(2.233f).Within(Tol));
        }

        [Test]
        public void Cube_Mini_Jump_Apex()
        {
            var sim = TestUtil.Sim(TestUtil.Flat(mini: true));
            float apex = TestUtil.MaxBottom(sim, TestUtil.Seconds(0.6f), TestUtil.TapAt1);
            Assert.That(apex, Is.EqualTo(1.3583f).Within(Tol));
        }

        [Test]
        public void Cube_Mini_Hold_Jump_Apex()
        {
            var sim = TestUtil.Sim(TestUtil.Flat(mini: true));
            float apex = TestUtil.MaxBottom(sim, TestUtil.Seconds(0.25f), TestUtil.HoldFromStart);
            apex = System.Math.Max(apex, TestUtil.MaxBottom(sim, TestUtil.Seconds(0.3f), _ => TickInput.None));
            Assert.That(apex, Is.EqualTo(1.435f).Within(Tol));
        }

        [Test]
        public void Cube_AirTime_About_039s()
        {
            var sim = TestUtil.Sim(TestUtil.Flat());
            sim.Step(TickInput.Press);
            int ticks = 1;
            while (!sim.Players[0].OnGround && ticks < 1000)
            {
                sim.Step(TickInput.None);
                ticks++;
            }
            Assert.That(ticks * PhysicsConfig.TickDt, Is.EqualTo(0.39f).Within(0.02f));
        }

        [Test]
        public void Cube_Holding_AutoJumps_On_Landing()
        {
            var sim = TestUtil.Sim(TestUtil.Flat());
            int jumps = 0;
            for (int t = 1; t <= TestUtil.Seconds(2f); t++)
            {
                sim.Step(TestUtil.HoldFromStart(t));
                for (int e = 0; e < sim.Events.Count; e++)
                    if (sim.Events[e].Type == SimEventType.Jump) jumps++;
                sim.Events.Clear();
            }
            // Mỗi lần nhảy giữ nút ≈0.4 s → khoảng 5 lần trong 2 s.
            Assert.That(jumps, Is.InRange(4, 6));
        }

        [Test]
        public void Cube_Only_Jumps_When_On_Ground()
        {
            var sim = TestUtil.Sim(TestUtil.Flat());
            sim.Step(TickInput.Press);
            TestUtil.Run(sim, 20, TickInput.None);
            float vBefore = sim.Players[0].VelY;
            sim.Step(TickInput.Press); // bấm giữa không: không nhảy thêm
            Assert.That(sim.Players[0].VelY, Is.LessThan(vBefore + 0.01f));
        }

        [Test]
        public void Cube_No_Ceiling()
        {
            var sim = TestUtil.Sim(TestUtil.Flat());
            Assert.That(sim.Players[0].HasCorridor, Is.False);
        }

        [Test]
        public void JBlock_Disables_AutoJump()
        {
            var level = TestUtil.Flat();
            for (int x = 0; x < 60; x++)
                level.Add(ObjectType.BlockJ, x + 0.5f, 0.5f);
            var sim = TestUtil.Sim(level);
            int jumps = 0;
            for (int t = 1; t <= TestUtil.Seconds(2f); t++)
            {
                sim.Step(TestUtil.HoldFromStart(t));
                for (int e = 0; e < sim.Events.Count; e++)
                    if (sim.Events[e].Type == SimEventType.Jump) jumps++;
                sim.Events.Clear();
            }
            Assert.That(jumps, Is.EqualTo(1), "Chỉ lần bấm đầu được nhảy, giữ nút không auto-jump");
        }

        [Test]
        public void Cube_Falls_At_Most_MaxFallSpeed()
        {
            var cfg = TestUtil.Config();
            var level = TestUtil.Flat();
            level.StartGravityFlipped = true; // rơi lên trời, không có gì chặn
            var sim = TestUtil.Sim(level, cfg);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(System.Math.Abs(sim.Players[0].VelY), Is.LessThanOrEqualTo(cfg.cube.maxFallSpeed + 1e-3f));
        }
    }
}
