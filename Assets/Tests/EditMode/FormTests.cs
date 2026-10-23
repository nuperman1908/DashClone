using System;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Tốc độ ngang (GDD 3.2) và các form (GDD 4.3).</summary>
    public class FormTests
    {
        const float Tol = 0.05f;

        [TestCase(0, 8.372f)]
        [TestCase(1, 10.386f)]
        [TestCase(2, 12.914f)]
        [TestCase(3, 15.6f)]
        [TestCase(4, 19.2f)]
        public void Speed_Distance_In_One_Second(int speedIndex, float expected)
        {
            var sim = TestUtil.Sim(TestUtil.Flat(speed: speedIndex));
            float x0 = sim.Players[0].X;
            TestUtil.Run(sim, PhysicsConfig.TickRate, TickInput.None);
            Assert.That(sim.Players[0].X - x0, Is.EqualTo(expected).Within(0.01f));
        }

        [TestCase(false, 45f)]
        [TestCase(true, 63.435f)]
        public void Wave_Slope(bool mini, float expectedDeg)
        {
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Wave, mini));
            TestUtil.Run(sim, 10, TestUtil.HoldFromStart);
            var a = sim.Players[0];
            TestUtil.Run(sim, 30, TickInput.Hold);
            var b = sim.Players[0];
            double up = Math.Atan2(b.Y - a.Y, b.X - a.X) * 180.0 / Math.PI;
            Assert.That(up, Is.EqualTo(expectedDeg).Within(0.01));

            TestUtil.Run(sim, 5, TickInput.None);
            a = sim.Players[0];
            TestUtil.Run(sim, 20, TickInput.None);
            b = sim.Players[0];
            double down = Math.Atan2(b.Y - a.Y, b.X - a.X) * 180.0 / Math.PI;
            Assert.That(down, Is.EqualTo(-expectedDeg).Within(0.01));
        }

        [TestCase(false, 1.5666f)]
        [TestCase(true, 1.2f)]
        public void UFO_Hop_Apex(bool mini, float expected)
        {
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Ufo, mini));
            float apex = TestUtil.MaxBottom(sim, TestUtil.Seconds(1f), TestUtil.TapAt1);
            Assert.That(apex, Is.EqualTo(expected).Within(Tol));
        }

        [Test]
        public void UFO_Can_Hop_Midair()
        {
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Ufo));
            sim.Step(TickInput.Press);
            TestUtil.Run(sim, 30, TickInput.None);
            float y = sim.Players[0].Y;
            sim.Step(TickInput.Press);
            TestUtil.Run(sim, 20, TickInput.None);
            Assert.That(sim.Players[0].Y, Is.GreaterThan(y));
        }

        [Test]
        public void Ship_Hold_Rises_Release_Falls()
        {
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Ship));
            TestUtil.Run(sim, TestUtil.Seconds(0.3f), TestUtil.HoldFromStart);
            float high = sim.Players[0].Y;
            Assert.That(high, Is.GreaterThan(1f));
            TestUtil.Run(sim, TestUtil.Seconds(0.5f), TickInput.None);
            Assert.That(sim.Players[0].Y, Is.LessThan(high));
        }

        [Test]
        public void Ball_Press_Flips_Gravity()
        {
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Ball));
            TestUtil.Run(sim, 2, TickInput.None);
            sim.Step(TickInput.Press);
            Assert.That(sim.Players[0].Gravity, Is.EqualTo(-1));
            TestUtil.Run(sim, TestUtil.Seconds(1.5f), TickInput.None);
            // Lăn trên trần vùng chơi 8 block.
            Assert.That(sim.Players[0].OnGround, Is.True);
            Assert.That(sim.Players[0].Y + 0.5f, Is.EqualTo(8f).Within(1e-3f));
        }

        // Trần cao: GDD 4.3 — Ship 10, Ball 8, UFO 10, Wave 10.
        [TestCase(FormKind.Ship, 10f)]
        [TestCase(FormKind.Ufo, 10f)]
        [TestCase(FormKind.Wave, 10f)]
        [TestCase(FormKind.Ball, 8f)]
        public void Ceilings(FormKind form, float expected)
        {
            var sim = TestUtil.Sim(TestUtil.Flat(form));
            float maxTop = float.MinValue;
            for (int t = 1; t <= TestUtil.Seconds(4f) && sim.Status == SimStatus.Running; t++)
            {
                // UFO cần bấm lặp; các form khác giữ nút (ball đảo một lần).
                TickInput input = form == FormKind.Ufo
                    ? (t % 30 == 1 ? TickInput.Press : TickInput.None)
                    : form == FormKind.Ball
                        ? (t == 5 ? TickInput.Press : TickInput.None)
                        : TestUtil.HoldFromStart(t);
                sim.Step(input);
                maxTop = Math.Max(maxTop, sim.Players[0].Y + sim.HalfSize(sim.Players[0]));
            }
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
            Assert.That(maxTop, Is.EqualTo(expected).Within(1e-3f));
        }
    }
}
