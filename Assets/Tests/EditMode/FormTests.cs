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

        [TestCase(false, 3.5111f)]
        [TestCase(true, 2.7666f)]
        public void Robot_Hold_Apex(bool mini, float expected)
        {
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Robot, mini));
            float apex = TestUtil.MaxBottom(sim, TestUtil.Seconds(0.45f), TestUtil.HoldFromStart);
            apex = Math.Max(apex, TestUtil.MaxBottom(sim, TestUtil.Seconds(0.3f), _ => TickInput.None));
            Assert.That(apex, Is.EqualTo(expected).Within(Tol));
        }

        [Test]
        public void Robot_Tap_Is_Lower_Than_Hold()
        {
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Robot));
            float tap = TestUtil.MaxBottom(sim, TestUtil.Seconds(0.8f), TestUtil.TapAt1);
            Assert.That(tap, Is.GreaterThan(0.2f).And.LessThan(3.0f));
        }

        [Test]
        public void Ship_Hold_Rises_Release_Falls()
        {
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Ship));
            TestUtil.Run(sim, TestUtil.Seconds(0.3f), TestUtil.HoldFromStart);
            float high = sim.Players[0].Y;
            Assert.That(high, Is.GreaterThan(1f));
            // Ship game gốc còn trôi lên một đoạn sau khi thả (giảm tốc 0.48 g) rồi mới rơi.
            TestUtil.Run(sim, TestUtil.Seconds(1.2f), TickInput.None);
            Assert.That(sim.Players[0].Y, Is.LessThan(high));
        }

        [Test]
        public void Ship_Speed_Limits_Match_Decompile()
        {
            // Giữ lâu: lên tối đa 16 block/s (8 unit/frame); thả lâu: rơi tối đa 12.8 block/s (6.4 unit/frame).
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Ship));
            TestUtil.Run(sim, TestUtil.Seconds(0.45f), TestUtil.HoldFromStart);
            Assert.That(sim.Players[0].VelY, Is.EqualTo(16f).Within(1e-3f));
            // Lên tới trần vùng chơi (10 block), rồi thả: 0.5 s đủ đạt tốc độ rơi tối đa trước khi chạm sàn.
            TestUtil.Run(sim, TestUtil.Seconds(0.5f), TickInput.Hold);
            TestUtil.Run(sim, TestUtil.Seconds(0.5f), TickInput.None);
            Assert.That(sim.Players[0].VelY, Is.EqualTo(-12.8f).Within(1e-3f));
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

        [Test]
        public void Swing_Press_Flips_Anywhere()
        {
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Swing));
            sim.Step(TickInput.Press);
            Assert.That(sim.Players[0].Gravity, Is.EqualTo(-1));
            TestUtil.Run(sim, 30, TickInput.None);
            sim.Step(TickInput.Press); // giữa không vẫn đảo
            Assert.That(sim.Players[0].Gravity, Is.EqualTo(1));
        }

        [Test]
        public void Spider_Teleports_To_Ceiling()
        {
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Spider));
            TestUtil.Run(sim, 2, TickInput.None);
            sim.Step(TickInput.Press);
            var p = sim.Players[0];
            Assert.That(p.Gravity, Is.EqualTo(-1));
            Assert.That(p.Y + 0.5f, Is.EqualTo(9f).Within(1e-3f), "Trần spider 9 block");
        }

        [Test]
        public void Spider_Teleports_To_Block_Underside()
        {
            var level = TestUtil.Flat(FormKind.Spider);
            for (int x = 0; x < 6; x++)
                level.Add(ObjectType.Block, x + 0.5f, 4.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, 2, TickInput.None);
            sim.Step(TickInput.Press);
            Assert.That(sim.Players[0].Y + 0.5f, Is.EqualTo(4f).Within(1e-3f));
            TestUtil.Run(sim, 10, TickInput.Hold);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
        }

        // Trần cao: GDD 4.3 — Ship 10, Ball 8, UFO 10, Spider 9, Swing 10, Wave 10.
        [TestCase(FormKind.Ship, 10f)]
        [TestCase(FormKind.Ufo, 10f)]
        [TestCase(FormKind.Wave, 10f)]
        [TestCase(FormKind.Swing, 10f)]
        [TestCase(FormKind.Ball, 8f)]
        [TestCase(FormKind.Spider, 9f)]
        public void Ceilings(FormKind form, float expected)
        {
            var sim = TestUtil.Sim(TestUtil.Flat(form));
            float maxTop = float.MinValue;
            for (int t = 1; t <= TestUtil.Seconds(4f) && sim.Status == SimStatus.Running; t++)
            {
                // UFO cần bấm lặp; các form khác giữ nút (ball/swing/spider đảo một lần).
                TickInput input = form == FormKind.Ufo
                    ? (t % 30 == 1 ? TickInput.Press : TickInput.None)
                    : (form == FormKind.Ball || form == FormKind.Swing || form == FormKind.Spider)
                        ? (t == 5 ? TickInput.Press : TickInput.None)
                        : TestUtil.HoldFromStart(t);
                sim.Step(input);
                maxTop = Math.Max(maxTop, sim.Players[0].Y + sim.HalfSize(sim.Players[0]));
            }
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
            Assert.That(maxTop, Is.EqualTo(expected).Within(1e-3f));
        }

        [TestCase(FormKind.Cube)]
        [TestCase(FormKind.Robot)]
        public void Cube_And_Robot_Have_No_Ceiling(FormKind form)
        {
            var sim = TestUtil.Sim(TestUtil.Flat(form));
            Assert.That(sim.Players[0].HasCorridor, Is.False);
        }
    }
}
