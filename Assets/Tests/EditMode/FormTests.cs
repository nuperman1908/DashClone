using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Tốc độ ngang (GDD 3.2).</summary>
    public class FormTests
    {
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
    }
}
