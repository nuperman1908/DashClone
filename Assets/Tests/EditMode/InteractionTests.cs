using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Portal, pad, orb (GDD 5.2, 5.3).</summary>
    public class InteractionTests
    {
        static float Apex(GameSimulation sim, int ticks, System.Func<int, TickInput> input)
            => TestUtil.MaxBottom(sim, ticks, input);

        [Test]
        public void Speed_Portal_Changes_Speed()
        {
            var level = TestUtil.Flat().Add(ObjectType.Speed3x, 3f, 1.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.5f), TickInput.None);
            Assert.That(sim.SpeedIndex, Is.EqualTo(3));
            Assert.That(sim.HorizontalSpeed, Is.EqualTo(15.6f));
        }

        [Test]
        public void Mirror_Portal_Is_Visual_Only()
        {
            var a = TestUtil.Sim(TestUtil.Flat().Add(ObjectType.PortalMirrorOn, 2f, 1.5f));
            var b = TestUtil.Sim(TestUtil.Flat());
            TestUtil.Run(a, 200, TickInput.None);
            TestUtil.Run(b, 200, TickInput.None);
            Assert.That(a.Mirrored, Is.True);
            Assert.That(a.Players[0].X, Is.EqualTo(b.Players[0].X));
        }

        [Test]
        public void Pads_Strength_Order()
        {
            // pink < cube jump < yellow pad < red pad (GDD 5.3)
            float Run(ObjectType pad)
            {
                var sim = TestUtil.Sim(TestUtil.Flat().Add(pad, 2.5f, 0.5f));
                return Apex(sim, TestUtil.Seconds(1.5f), _ => TickInput.None);
            }
            float jump = Apex(TestUtil.Sim(TestUtil.Flat()), TestUtil.Seconds(1f), TestUtil.TapAt1);
            float pink = Run(ObjectType.PadPink);
            float yellow = Run(ObjectType.PadYellow);
            float red = Run(ObjectType.PadRed);
            Assert.That(pink, Is.LessThan(jump));
            Assert.That(yellow, Is.GreaterThan(jump));
            Assert.That(red, Is.GreaterThan(yellow));
        }

        [Test]
        public void Orb_Requires_Press()
        {
            var level = TestUtil.Flat().Add(ObjectType.OrbYellow, 3f, 1f);
            var noPress = TestUtil.Sim(level);
            float a = Apex(noPress, TestUtil.Seconds(1f), _ => TickInput.None);
            Assert.That(a, Is.EqualTo(0f).Within(1e-3f));

            var press = TestUtil.Sim(level);
            // Bấm khi đang ở trong orb (x ≈ 3).
            float b = Apex(press, TestUtil.Seconds(1f), t => t == TestUtil.Seconds(0.27f) ? TickInput.Press : TickInput.None);
            Assert.That(b, Is.GreaterThan(1.5f));
        }

        [Test]
        public void Yellow_Orb_Equals_Jump_And_Red_Is_Stronger()
        {
            float OrbApex(ObjectType t)
            {
                var sim = TestUtil.Sim(TestUtil.Flat().Add(t, 3f, 1f));
                return Apex(sim, TestUtil.Seconds(1.2f), k => k == TestUtil.Seconds(0.27f) ? TickInput.Press : TickInput.None);
            }
            float jump = Apex(TestUtil.Sim(TestUtil.Flat()), TestUtil.Seconds(1f), TestUtil.TapAt1);
            Assert.That(OrbApex(ObjectType.OrbYellow), Is.EqualTo(jump).Within(0.05f));
            Assert.That(OrbApex(ObjectType.OrbRed), Is.GreaterThan(jump + 1f));
            Assert.That(OrbApex(ObjectType.OrbPink), Is.LessThan(jump));
        }

        [Test]
        public void Holding_From_Ground_Jump_Does_Not_Trigger_Orb()
        {
            // Nhảy bằng cách giữ nút rồi bay vào orb: lần bấm đã dùng cho cú nhảy.
            var level = TestUtil.Flat().Add(ObjectType.OrbRed, 3f, 2.2f);
            var sim = TestUtil.Sim(level);
            bool orb = false;
            for (int t = 1; t <= TestUtil.Seconds(0.4f); t++)
            {
                sim.Step(TestUtil.HoldFromStart(t));
                for (int e = 0; e < sim.Events.Count; e++)
                    if (sim.Events[e].Type == SimEventType.Orb) orb = true;
                sim.Events.Clear();
            }
            Assert.That(orb, Is.False);
        }

        [Test]
        public void Finish_Line_Completes()
        {
            var level = new LevelData { Name = "short" }.Add(ObjectType.FinishLine, 10f, 0f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(2f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Completed));
            Assert.That(sim.Progress, Is.EqualTo(1f));
        }
    }
}
