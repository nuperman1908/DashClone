using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>GDD 12: lần bấm được xử lý trong tick kế tiếp theo timestamp, không bị gom theo frame.</summary>
    public class InputTimelineTests
    {
        const double T = 1.0 / 240.0;

        [Test]
        public void Press_Lands_In_Tick_That_Ends_After_It()
        {
            // Frame tại t = 1.0 chạy 4 tick, không dư: các tick kết thúc ở 1.0-3T, 1.0-2T, 1.0-T, 1.0.
            var tl = new InputTimeline();
            tl.Push(1.0 - 1.5 * T, true); // giữa lúc kết thúc tick index 1 và index 2 → thuộc tick index 2
            tl.BeginFrame(1.0, 4, T, 0.0);
            Assert.That(tl.NextTick().Pressed, Is.False);
            Assert.That(tl.NextTick().Pressed, Is.False);
            var third = tl.NextTick();
            Assert.That(third.Pressed && third.Held, Is.True);
            var fourth = tl.NextTick();
            Assert.That(fourth.Pressed, Is.False);
            Assert.That(fourth.Held, Is.True);
        }

        [Test]
        public void Edge_In_Leftover_Waits_For_Next_Frame()
        {
            var tl = new InputTimeline();
            // Tick cuối của frame kết thúc ở 1.0 - 0.5T (dư 0.5T); bấm ở 1.0 - 0.2T rơi vào phần dư.
            tl.Push(1.0 - 0.2 * T, true);
            tl.BeginFrame(1.0, 2, T, 0.5 * T);
            Assert.That(tl.NextTick().Pressed, Is.False);
            Assert.That(tl.NextTick().Pressed, Is.False);
            Assert.That(tl.Pending, Is.EqualTo(1));

            tl.BeginFrame(1.0 + 4 * T, 4, T, 0.5 * T);
            Assert.That(tl.NextTick().Pressed, Is.True, "Giao ở tick đầu của frame sau");
        }

        [Test]
        public void Tap_Within_One_Tick_Is_Held_For_That_Tick_Only()
        {
            var tl = new InputTimeline();
            tl.Push(1.0 - 1.9 * T, true);
            tl.Push(1.0 - 1.6 * T, false);
            tl.BeginFrame(1.0, 3, T, 0.0);
            Assert.That(tl.NextTick().Pressed, Is.False);
            var t2 = tl.NextTick();
            Assert.That(t2.Pressed && t2.Held, Is.True);
            Assert.That(tl.NextTick().Held, Is.False);
        }

        [Test]
        public void Zero_Tick_Frame_Keeps_Edges()
        {
            var tl = new InputTimeline();
            tl.Push(0.5, true);
            tl.BeginFrame(0.5005, 0, T, 0.0005);
            Assert.That(tl.Pending, Is.EqualTo(1));
            tl.BeginFrame(0.5 + 2 * T, 2, T, 0.0);
            Assert.That(tl.NextTick().Pressed, Is.True);
        }

        [Test]
        public void Two_Presses_In_One_Frame_Are_Two_Presses()
        {
            // Đúng điều mà cách đọc theo frame bỏ mất: bấm hai lần trong một frame 60 FPS.
            var tl = new InputTimeline();
            tl.Push(1.0 - 3.5 * T, true);
            tl.Push(1.0 - 3.2 * T, false);
            tl.Push(1.0 - 1.5 * T, true);
            tl.BeginFrame(1.0, 4, T, 0.0);
            int presses = 0;
            for (int i = 0; i < 4; i++) if (tl.NextTick().Pressed) presses++;
            Assert.That(presses, Is.EqualTo(2));
        }

        [Test]
        public void Overflow_Drops_Oldest()
        {
            var tl = new InputTimeline();
            for (int i = 0; i < InputTimeline.Capacity + 10; i++) tl.Push(i * 0.001, i % 2 == 0);
            Assert.That(tl.Pending, Is.EqualTo(InputTimeline.Capacity));
        }
    }
}
