using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Tính xác định (GDD 12): cùng input theo tick cho cùng kết quả ở mọi tốc độ khung hình.</summary>
    public class DeterminismTests
    {
        [Test]
        public void Runner_Clamps_Long_Frames()
        {
            var r = new FixedStepRunner();
            int n = r.Advance(5.0);
            Assert.That(n, Is.EqualTo((int)(FixedStepRunner.MaxFrameDelta * PhysicsConfig.TickRate)).Within(1));
        }
    }
}
