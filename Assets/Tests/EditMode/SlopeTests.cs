using System;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Dốc (GDD 5.1): trượt lên/xuống, bị bắn lên ở đỉnh, chết khi đâm cạnh đứng.</summary>
    public class SlopeTests
    {
        static LevelObject Slope(ObjectType t, float x, float y, bool flipX = false, bool flipY = false)
            => new LevelObject(t, x, y) { FlipX = flipX, FlipY = flipY };

        [Test]
        public void Slope_Triangle_Geometry()
        {
            var up = LevelBaker.SlopeOf(Slope(ObjectType.Slope, 5.5f, 0.5f));
            Assert.That(up.Rising && up.SolidBelow, Is.True);
            Assert.That(up.SurfaceY(5.25f), Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(up.Gradient, Is.EqualTo(1f));

            var wide = LevelBaker.SlopeOf(Slope(ObjectType.SlopeWide, 6f, 0.5f));
            Assert.That(wide.Gradient, Is.EqualTo(0.5f));
            Assert.That(wide.Width, Is.EqualTo(2f));

            var down = LevelBaker.SlopeOf(Slope(ObjectType.Slope, 5.5f, 0.5f, flipX: true));
            Assert.That(down.Rising, Is.False);
            Assert.That(down.SurfaceY(5f), Is.EqualTo(1f));

            var ceiling = LevelBaker.SlopeOf(Slope(ObjectType.Slope, 5.5f, 4.5f, flipY: true));
            Assert.That(ceiling.SolidBelow, Is.False);

            var rot = LevelBaker.SlopeOf(new LevelObject(ObjectType.Slope, 5.5f, 4.5f, 180f));
            Assert.That(rot.SolidBelow, Is.EqualTo(ceiling.SolidBelow));
            Assert.That(rot.Rising, Is.EqualTo(!ceiling.Rising), "xoay 180° = flipX + flipY");
        }

        [Test]
        public void Slope_Triangle_Overlap_Uses_Hypotenuse()
        {
            var up = LevelBaker.SlopeOf(Slope(ObjectType.Slope, 0.5f, 0.5f)); // (0,0)-(1,1), khối bên dưới
            Assert.That(up.Overlaps(Aabb.FromCenter(0.8f, 0.2f, 0.1f, 0.1f)), Is.True, "trong tam giác");
            Assert.That(up.Overlaps(Aabb.FromCenter(0.2f, 0.8f, 0.1f, 0.1f)), Is.False, "trên cạnh huyền");
        }

        [Test]
        public void Cube_Runs_Up_Slope_And_Is_Launched()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Slope(ObjectType.Slope, 5.5f, 0.5f));
            var sim = TestUtil.Sim(level);
            float maxBottom = 0f;
            bool wasOnSlope = false;
            for (int t = 1; t <= TestUtil.Seconds(1.2f) && sim.Status == SimStatus.Running; t++)
            {
                sim.Step(TickInput.None);
                var p = sim.Players[0];
                if (p.X > 5.2f && p.X < 5.8f && p.OnGround) wasOnSlope = true;
                maxBottom = Math.Max(maxBottom, p.Y - 0.5f);
            }
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running), "Chạy lên dốc không chết");
            Assert.That(wasOnSlope, Is.True);
            Assert.That(maxBottom, Is.GreaterThan(1.1f), "Rời đỉnh dốc thì bị bắn lên cao hơn dốc");
            Assert.That(sim.Players[0].OnGround, Is.True, "Đáp lại xuống sàn");
        }

        [Test]
        public void Cube_Slides_Down_Slope_From_Platform()
        {
            var level = TestUtil.Flat();
            for (int x = 0; x < 6; x++) level.Add(ObjectType.Block, x + 0.5f, 0.5f);
            level.Objects.Add(Slope(ObjectType.Slope, 6.5f, 0.5f, flipX: true));
            var sim = TestUtil.Sim(level);
            sim.Players[0].Y = 1.5f; // bắt đầu trên bục cao 1
            bool followed = false;
            for (int t = 1; t <= TestUtil.Seconds(1.2f) && sim.Status == SimStatus.Running; t++)
            {
                sim.Step(TickInput.None);
                var p = sim.Players[0];
                if (p.X > 6.2f && p.X < 6.8f && p.OnGround && p.VelY < 0f) followed = true;
            }
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
            Assert.That(followed, Is.True, "Bám mặt dốc khi đi xuống");
            Assert.That(sim.Players[0].Y, Is.EqualTo(0.5f).Within(1e-3f));
        }

        [Test]
        public void Wide_Slope_Is_Gentler()
        {
            float Peak(ObjectType t, float x)
            {
                var level = TestUtil.Flat();
                level.Objects.Add(Slope(t, x, 0.5f));
                var sim = TestUtil.Sim(level);
                return TestUtil.MaxBottom(sim, TestUtil.Seconds(1.2f), _ => TickInput.None);
            }
            float steep = Peak(ObjectType.Slope, 5.5f);
            float gentle = Peak(ObjectType.SlopeWide, 6f);
            Assert.That(gentle, Is.LessThan(steep));
            Assert.That(gentle, Is.GreaterThan(0.99f));
        }

        [Test]
        public void Running_Into_Tall_Side_Of_Slope_Kills()
        {
            // Dốc đi xuống đặt trên sàn: cạnh đứng cao 1 quay về phía người chơi.
            var level = TestUtil.Flat();
            level.Objects.Add(Slope(ObjectType.Slope, 5.5f, 0.5f, flipX: true));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
        }

        [Test]
        public void Jumping_From_Slope_Works()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Slope(ObjectType.SlopeWide, 6f, 0.5f));
            var sim = TestUtil.Sim(level);
            // Bấm khi đang ở giữa dốc.
            int pressTick = 0;
            for (int t = 1; t <= TestUtil.Seconds(1.2f) && sim.Status == SimStatus.Running; t++)
            {
                var p = sim.Players[0];
                bool onSlope = p.OnGround && p.X > 5.6f && p.X < 6.4f;
                var input = onSlope && pressTick == 0 ? TickInput.Press : TickInput.None;
                if (input.Pressed) pressTick = t;
                sim.Step(input);
            }
            Assert.That(pressTick, Is.GreaterThan(0));
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
        }

        [Test]
        public void Wave_Rides_Slopes()
        {
            var level = TestUtil.Flat(FormKind.Wave);
            level.Objects.Add(Slope(ObjectType.Slope, 5.5f, 0.5f));
            for (int x = 6; x < 9; x++) level.Add(ObjectType.Block, x + 0.5f, 0.5f);
            level.Objects.Add(Slope(ObjectType.Slope, 9.5f, 0.5f, flipX: true));
            level.Add(ObjectType.BlockD, 6.5f, 0.5f).Add(ObjectType.BlockD, 7.5f, 0.5f).Add(ObjectType.BlockD, 8.5f, 0.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1.5f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
        }

        [Test]
        public void Ship_Slides_Along_Ceiling_Slope()
        {
            var level = TestUtil.Flat(FormKind.Ship);
            for (int x = 0; x < 5; x++) level.Add(ObjectType.Block, x + 0.5f, 3.5f);
            level.Objects.Add(Slope(ObjectType.Slope, 5.5f, 3.5f, flipY: true)); // trần dốc lên từ y=3 tới 4
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.9f), TestUtil.HoldFromStart);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
        }

        [Test]
        public void Slope_Validator_Rejects_Odd_Rotation()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.Slope, 5.5f, 0.5f, 90f));
            Assert.That(LevelValidator.Validate(level), Has.Some.Contains("dốc chỉ hỗ trợ"));
        }
    }
}
