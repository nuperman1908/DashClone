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
    }
}
