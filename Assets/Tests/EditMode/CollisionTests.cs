using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Quy tắc va chạm GDD 4.4 và khối đặc biệt GDD 5.4.</summary>
    public class CollisionTests
    {
        [Test]
        public void Collision_Lands_On_Block_Top()
        {
            // Bậc thang thấp: nhảy lên block cao 1 rồi chạy trên đó.
            var level = TestUtil.Flat();
            for (int x = 3; x < 12; x++)
                level.Add(ObjectType.Block, x + 0.5f, 0.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1.1f), t => t == 1 ? TickInput.Press : TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
            Assert.That(sim.Players[0].OnGround, Is.True);
            Assert.That(sim.Players[0].Y, Is.EqualTo(1.5f).Within(1e-4f));
        }

        [Test]
        public void Collision_Dies_On_Block_Side()
        {
            var level = TestUtil.Flat().Add(ObjectType.Block, 4.5f, 0.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
            Assert.That(sim.Players[0].X, Is.LessThan(4.5f));
        }

        [Test]
        public void Collision_YSnap_Steps_Onto_Low_Slab()
        {
            // Slab cao 0.5 ≤ 0.8: người chơi được đặt lên mặt slab.
            var level = TestUtil.Flat();
            for (int x = 4; x < 8; x++)
                level.Add(ObjectType.Slab, x + 0.5f, 0.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.6f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
            Assert.That(sim.Players[0].Y, Is.EqualTo(1.0f).Within(1e-4f));
        }

        [Test]
        public void Collision_YSnap_Not_Applied_Beyond_08()
        {
            var cfg = TestUtil.Config();
            Assert.That(cfg.ySnap, Is.EqualTo(0.8f), "24 GD unit");
            var level = TestUtil.Flat().Add(ObjectType.Block, 4.5f, 0.5f); // cao 1 > 0.8
            var sim = TestUtil.Sim(level, cfg);
            TestUtil.Run(sim, TestUtil.Seconds(0.6f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
        }

        [Test]
        public void Collision_YSnap_Requires_Velocity_Toward_Block()
        {
            // Đang bay lên ngang mép block: không được snap lên mặt.
            var level = TestUtil.Flat();
            level.Add(ObjectType.Block, 2.5f, 0.5f);
            var sim = TestUtil.Sim(level);
            sim.Step(TickInput.Press);
            // Lúc bay lên, chạm cạnh block thấp thì chưa snap; đáp xuống sau đó an toàn hoặc vượt qua.
            int ticks = 0;
            while (sim.Status == SimStatus.Running && ticks++ < 200)
            {
                var p = sim.Players[0];
                if (p.VelY > 0f && p.OnGround)
                    Assert.Fail("Không được đứng trên block khi đang đi lên");
                sim.Step(TickInput.None);
            }
        }

        [Test]
        public void Collision_No_Ground_On_Seam_Between_Stacked_Blocks()
        {
            // Hai block chồng nhau, khe ở y = 0.2 (trong tầm ySnap). Chạm cạnh chồng block
            // không được snap lên khe như thể đó là sàn.
            var level = TestUtil.Flat();
            level.Add(ObjectType.Block, 5.5f, -0.3f);
            level.Add(ObjectType.Block, 5.5f, 0.7f);
            var sim = TestUtil.Sim(level);
            for (int t = 0; t < TestUtil.Seconds(1f) && sim.Status == SimStatus.Running; t++)
            {
                sim.Step(TickInput.None);
                var p = sim.Players[0];
                if (p.OnGround)
                    Assert.That(p.Y - sim.HalfSize(p), Is.EqualTo(0f).Within(1e-4f), "Đứng trên khe giữa hai block");
            }
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
        }

        [Test]
        public void Collision_Stacked_Blocks_Top_Is_Still_Ground()
        {
            // Mặt trên cùng của chồng block vẫn là sàn.
            var level = TestUtil.Flat();
            for (int x = 4; x < 10; x++)
            {
                level.Add(ObjectType.Block, x + 0.5f, -0.3f);
                level.Add(ObjectType.Block, x + 0.5f, 0.2f);
            }
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.6f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
            Assert.That(sim.Players[0].Y, Is.EqualTo(1.2f).Within(1e-4f));
        }

        [Test]
        public void Collision_Dies_On_Spike()
        {
            var level = TestUtil.Flat().Add(ObjectType.Spike, 5.5f, 0.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
        }

        [Test]
        public void Collision_Spike_Hitbox_Is_Smaller_Than_Sprite()
        {
            // Hitbox spike rộng 0.2, cao 0.4, nằm giữa đáy ô (GDD 5.1).
            var level = TestUtil.Flat().Add(ObjectType.Spike, 5.5f, 0.5f);
            var baked = LevelBaker.Bake(level, TestUtil.Config());
            var spike = System.Array.Find(baked.Objects, o => o.Type == ObjectType.Spike).Shape.Bounds;
            Assert.That(spike.Width, Is.EqualTo(0.2f).Within(1e-5f));
            Assert.That(spike.Height, Is.EqualTo(0.4f).Within(1e-5f));
            Assert.That(spike.MinY, Is.EqualTo(0f).Within(1e-5f));

            // Người chơi lướt qua trên spike ở độ cao 0.45 (trong sprite, ngoài hitbox) vẫn sống.
            var safe = new Aabb(5f, 0.45f, 6f, 1.45f);
            Assert.That(System.Array.Find(baked.Objects, o => o.Type == ObjectType.Spike).Shape.Intersects(safe), Is.False);
        }

        [Test]
        public void Collision_Dies_On_Saw()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.Saw, 5f, 0.8f) { Scale = 2f });
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
        }

        [Test]
        public void Collision_Rotated_Spike_Uses_Oriented_Box()
        {
            var level = TestUtil.Flat();
            level.Add(ObjectType.Spike, 5.5f, 0.5f, 45f);
            var baked = LevelBaker.Bake(level, TestUtil.Config());
            int idx = System.Array.FindIndex(baked.Objects, o => o.Type == ObjectType.Spike);
            Assert.That(baked.Objects[idx].Shape.Kind, Is.EqualTo(ShapeKind.Oriented));
        }

        [Test]
        public void Collision_Cube_Dies_On_Block_Underside()
        {
            var level = TestUtil.Flat();
            for (int x = 0; x < 6; x++)
                level.Add(ObjectType.Block, x + 0.5f, 2.5f); // mặt dưới ở y = 2
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, 60, TestUtil.TapAt1);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
        }

        [Test]
        public void HBlock_Saves_Cube_On_Underside()
        {
            var level = TestUtil.Flat();
            for (int x = 0; x < 6; x++)
            {
                level.Add(ObjectType.Block, x + 0.5f, 2.5f);
                level.Add(ObjectType.BlockH, x + 0.5f, 2.5f);
            }
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, 60, TestUtil.TapAt1);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
        }

        [Test]
        public void Ship_Slides_Under_Block_Safely()
        {
            var level = TestUtil.Flat(FormKind.Ship);
            for (int x = 0; x < 10; x++)
                level.Add(ObjectType.Block, x + 0.5f, 2.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.8f), TestUtil.HoldFromStart);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
            Assert.That(sim.Players[0].OnCeiling, Is.True);
        }

        [Test]
        public void Wave_Dies_On_Block()
        {
            var level = TestUtil.Flat(FormKind.Wave).Add(ObjectType.Block, 4.5f, 0.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
        }

        [Test]
        public void DBlock_Makes_Wave_Safe()
        {
            var level = TestUtil.Flat(FormKind.Wave)
                .Add(ObjectType.Block, 4.5f, 0.5f)
                .Add(ObjectType.BlockD, 4.5f, 0.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
        }

        [Test]
        public void Wave_Slides_On_Floor_And_Ceiling()
        {
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Wave));
            TestUtil.Run(sim, TestUtil.Seconds(2f), TestUtil.HoldFromStart);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
            TestUtil.Run(sim, TestUtil.Seconds(2f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
        }

        [Test]
        public void Squished_Between_Floor_And_Ceiling_Dies()
        {
            // Ship bay vào khe cao 0.6 block (thấp hơn hitbox 1 block).
            var level = TestUtil.Flat(FormKind.Ship);
            for (int x = 3; x < 8; x++)
                level.Add(ObjectType.Slab, x + 0.5f, 0.6f, 180f); // slab lật: chiếm y 0.6..1.1
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
        }

        [Test]
        public void SBlock_Stops_Dash()
        {
            var level = TestUtil.Flat();
            level.Add(ObjectType.OrbDashGreen, 2f, 1f, -30f);
            level.Add(ObjectType.BlockS, 4.5f, 2.5f);
            level.Add(ObjectType.BlockS, 4.5f, 1.5f);
            level.Add(ObjectType.BlockS, 4.5f, 3.5f);
            var sim = TestUtil.Sim(level);
            bool dashed = false;
            for (int t = 1; t <= TestUtil.Seconds(0.6f); t++)
            {
                sim.Step(t == 30 ? TickInput.Press : t > 30 ? TickInput.Hold : TickInput.None);
                if (sim.Players[0].Dashing) dashed = true;
            }
            Assert.That(dashed, Is.True);
            Assert.That(sim.Players[0].Dashing, Is.False);
        }

        [Test]
        public void Spatial_Grid_Returns_Sorted_Unique()
        {
            var bounds = new[]
            {
                Aabb.FromCenter(1, 1, 0.5f, 0.5f),
                Aabb.FromCenter(3.9f, 1, 0.5f, 0.5f), // nằm ở 2 ô
                Aabb.FromCenter(20, 1, 0.5f, 0.5f),
            };
            var grid = new SpatialGrid(bounds, _ => true);
            var buf = new int[8];
            int n = grid.Query(new Aabb(0, 0, 6, 2), buf);
            Assert.That(n, Is.EqualTo(2));
            Assert.That(buf[0], Is.EqualTo(0));
            Assert.That(buf[1], Is.EqualTo(1));
        }
    }
}
