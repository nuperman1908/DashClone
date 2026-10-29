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
        public void Gravity_Portals()
        {
            var level = TestUtil.Flat(FormKind.Ship)
                .Add(ObjectType.PortalGravityFlip, 2f, 1.5f)
                .Add(ObjectType.PortalGravityToggle, 30f, 1.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.3f), TickInput.None);
            Assert.That(sim.Players[0].Gravity, Is.EqualTo(-1));
        }

        [Test]
        public void Size_Portal_Makes_Mini()
        {
            var level = TestUtil.Flat().Add(ObjectType.PortalSizeMini, 2f, 1.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.3f), TickInput.None);
            Assert.That(sim.Players[0].Mini, Is.True);
            Assert.That(sim.HalfSize(sim.Players[0]), Is.EqualTo(0.25f));
        }

        [Test]
        public void Form_Portal_Sets_Corridor_Around_Portal()
        {
            // Pad đỏ đưa cube lên cao rồi đi qua portal ship đặt ở y = 7: vùng 10 block quanh portal → đáy 2.
            var level = TestUtil.Flat()
                .Add(ObjectType.PadRed, 1.5f, 0.5f)
                .Add(ObjectType.PortalShip, 4f, 7f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.45f), TickInput.None);
            var p = sim.Players[0];
            Assert.That(p.Form, Is.EqualTo(FormKind.Ship));
            Assert.That(p.HasCorridor, Is.True);
            Assert.That(p.CorridorTop - p.CorridorBottom, Is.EqualTo(10f));
            Assert.That(p.CorridorBottom, Is.EqualTo(2f));

            // Portal gần sàn: đáy không thấp hơn sàn.
            var low = TestUtil.Sim(TestUtil.Flat().Add(ObjectType.PortalShip, 2f, 1.5f));
            TestUtil.Run(low, TestUtil.Seconds(0.3f), TickInput.None);
            Assert.That(low.Players[0].CorridorBottom, Is.EqualTo(0f));
        }

        static LevelData AddFree(LevelData l, ObjectType t, float x, float y)
        {
            l.Objects.Add(new LevelObject(t, x, y)
            {
                Params = new System.Collections.Generic.Dictionary<string, object> { ["freeMode"] = true },
            });
            return l;
        }

        [Test]
        public void Form_Portal_FreeMode_Removes_Corridor()
        {
            // Ship Free Mode: không đáy/trần; portal ship thường phía sau dựng lại vùng 10 block.
            var level = AddFree(TestUtil.Flat(), ObjectType.PortalShip, 2f, 1.5f)
                .Add(ObjectType.PortalShip, 20f, 1.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.3f), TickInput.None);
            Assert.That(sim.Players[0].Form, Is.EqualTo(FormKind.Ship));
            Assert.That(sim.Players[0].HasCorridor, Is.False);

            TestUtil.Run(sim, TestUtil.Seconds(2f), TickInput.None);
            Assert.That(sim.Players[0].HasCorridor, Is.True);
            Assert.That(sim.Players[0].CorridorTop - sim.Players[0].CorridorBottom, Is.EqualTo(10f));
        }

        [Test]
        public void Ship_FreeMode_Flies_Above_Usual_Ceiling()
        {
            var free = TestUtil.Sim(AddFree(TestUtil.Flat(), ObjectType.PortalShip, 2f, 1.5f));
            var boxed = TestUtil.Sim(TestUtil.Flat().Add(ObjectType.PortalShip, 2f, 1.5f));
            TestUtil.Run(free, TestUtil.Seconds(2.5f), TickInput.Hold);
            TestUtil.Run(boxed, TestUtil.Seconds(2.5f), TickInput.Hold);
            Assert.That(boxed.Players[0].Y, Is.LessThanOrEqualTo(9.5f + 1e-3f));
            Assert.That(free.Players[0].Y, Is.GreaterThan(10f));
            Assert.That(free.Status, Is.EqualTo(SimStatus.Running));
        }

        [Test]
        public void Dual_Portal_FreeMode_Has_No_Corridor()
        {
            var sim = TestUtil.Sim(AddFree(TestUtil.Flat(), ObjectType.PortalDualOn, 2f, 1.5f));
            TestUtil.Run(sim, TestUtil.Seconds(0.3f), TickInput.None);
            Assert.That(sim.Dual, Is.True);
            Assert.That(sim.PlayerCount, Is.EqualTo(2));
            Assert.That(sim.Players[0].HasCorridor, Is.False);
            Assert.That(sim.Players[1].HasCorridor, Is.False);
            Assert.That(sim.Players[1].Gravity, Is.EqualTo(-sim.Players[0].Gravity));
        }

        [Test]
        public void Start_After_FreeMode_Portal_Has_No_Corridor()
        {
            var level = AddFree(TestUtil.Flat(), ObjectType.PortalShip, 2f, 1.5f);
            var start = StartState.At(level, 10f);
            Assert.That(start.Form, Is.EqualTo(FormKind.Ship));
            Assert.That(start.FreeMode, Is.True);
            var sim = TestUtil.Sim(level);
            sim.ResetAt(10f, start, 6f);
            Assert.That(sim.Players[0].HasCorridor, Is.False);
            Assert.That(sim.Players[0].Y, Is.EqualTo(6f));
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

        /// <summary>
        /// Vận tốc ngay sau lần kích hoạt pad/orb đầu tiên. Nhấn (rồi giữ) khi người chơi tới <paramref name="pressX"/>;
        /// vô cực = không bấm (pad).
        /// </summary>
        static float LaunchVelocity(LevelData level, float pressX = float.PositiveInfinity)
        {
            var sim = TestUtil.Sim(level);
            bool held = false;
            for (int t = 1; t < TestUtil.Seconds(3f); t++)
            {
                bool press = !held && sim.Players[0].X >= pressX;
                if (press) held = true;
                sim.Events.Clear();
                sim.Step(press ? TickInput.Press : held ? TickInput.Hold : TickInput.None);
                for (int e = 0; e < sim.Events.Count; e++)
                    if (sim.Events[e].Type == SimEventType.Orb || sim.Events[e].Type == SimEventType.Pad)
                        return sim.Players[0].VelY;
            }
            Assert.Fail("Không chạm pad/orb");
            return 0f;
        }

        [Test]
        public void Orb_Uses_Speed_Dependent_Jump_Velocity()
        {
            // ringJump dùng m_yStart, đổi theo portal tốc độ (updateTimeMod): 1x 11.180032, 2x 11.420032 unit/frame.
            float v1 = LaunchVelocity(TestUtil.Flat(speed: 1).Add(ObjectType.OrbYellow, 0.5f, 1.2f), 0f);
            float v2 = LaunchVelocity(TestUtil.Flat(speed: 2).Add(ObjectType.OrbYellow, 0.5f, 1.2f), 0f);
            Assert.That(v1, Is.EqualTo(11.180032f * 2f).Within(1e-3f));
            Assert.That(v2, Is.EqualTo(11.420032f * 2f).Within(1e-3f));
        }

        [Test]
        public void Swing_Gets_Reduced_Pad_And_Orb()
        {
            // propellPlayer: swing × 0.6 (16 × 0.6 unit/frame); ringJump: swing × 0.6.
            float pad = LaunchVelocity(TestUtil.Flat(FormKind.Swing).Add(ObjectType.PadYellow, 20.5f, 0.5f));
            Assert.That(pad, Is.EqualTo(32f * 0.6f).Within(1e-3f));
            // Swing lúc đầu chưa chạm sàn: đặt orb xa, chỉ nhấn khi đã chạm orb (nhấn sớm là swing tự đảo).
            float orb = LaunchVelocity(TestUtil.Flat(FormKind.Swing).Add(ObjectType.OrbYellow, 20.5f, 1.2f), 20f);
            Assert.That(System.Math.Abs(orb), Is.EqualTo(11.180032f * 2f * 0.6f).Within(1e-3f));
        }

        [Test]
        public void Pad_Velocities_Match_Gd()
        {
            // OpenGD propellPlayer: 16 unit/frame × (hồng 0.65, vàng 1, đỏ 1.25) = 20.8 / 32 / 40 block/s.
            var cases = new[] { (ObjectType.PadPink, 20.8f), (ObjectType.PadYellow, 32f), (ObjectType.PadRed, 40f) };
            foreach (var (pad, v) in cases)
            {
                var sim = TestUtil.Sim(TestUtil.Flat().Add(pad, 2.5f, 0.5f));
                float max = 0f;
                for (int t = 0; t < TestUtil.Seconds(0.5f); t++)
                {
                    sim.Step(TickInput.None);
                    max = System.Math.Max(max, sim.Players[0].VelY);
                }
                Assert.That(max, Is.EqualTo(v).Within(0.01f), pad.ToString());
            }
        }

        [Test]
        public void Blue_Pad_Flips_Gravity()
        {
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Ball).Add(ObjectType.PadBlue, 2.5f, 0.5f));
            TestUtil.Run(sim, TestUtil.Seconds(0.3f), TickInput.None);
            Assert.That(sim.Players[0].Gravity, Is.EqualTo(-1));
        }

        [Test]
        public void Overlapping_Blue_Pads_Flip_Gravity_Once()
        {
            var level = TestUtil.Flat(FormKind.Ball)
                .Add(ObjectType.PadBlue, 2.5f, 0.5f)
                .Add(ObjectType.PadBlue, 2.5f, 0.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.3f), TickInput.None);
            Assert.That(sim.Players[0].Gravity, Is.EqualTo(-1));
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
        public void Orb_Single_Use_Unless_Multi()
        {
            int CountOrbs(bool multi)
            {
                var level = TestUtil.Flat(FormKind.Ship);
                var o = new LevelObject(ObjectType.OrbBlack, 3f, 0.5f);
                if (multi) o.Params = new System.Collections.Generic.Dictionary<string, object> { ["multi"] = true };
                level.Objects.Add(o);
                var sim = TestUtil.Sim(level);
                int count = 0;
                for (int t = 1; t <= TestUtil.Seconds(0.4f); t++)
                {
                    sim.Step(t % 6 == 0 ? TickInput.Press : TickInput.None);
                    for (int e = 0; e < sim.Events.Count; e++)
                        if (sim.Events[e].Type == SimEventType.Orb) count++;
                    sim.Events.Clear();
                }
                return count;
            }
            Assert.That(CountOrbs(false), Is.EqualTo(1));
            Assert.That(CountOrbs(true), Is.GreaterThan(1));
        }

        [Test]
        public void Blue_Orb_Flips_Gravity()
        {
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Ship).Add(ObjectType.OrbBlue, 3f, 0.5f));
            TestUtil.Run(sim, TestUtil.Seconds(0.4f), t => t == TestUtil.Seconds(0.27f) ? TickInput.Press : TickInput.None);
            Assert.That(sim.Players[0].Gravity, Is.EqualTo(-1));
        }

        [Test]
        public void Dual_Portal_Spawns_Mirrored_Second_Icon()
        {
            var level = TestUtil.Flat()
                .Add(ObjectType.PortalDualOn, 2f, 1.5f)
                .Add(ObjectType.PortalDualOff, 40f, 1.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.5f), TickInput.None);
            Assert.That(sim.Dual, Is.True);
            Assert.That(sim.PlayerCount, Is.EqualTo(2));
            var a = sim.Players[0];
            var b = sim.Players[1];
            Assert.That(b.Gravity, Is.EqualTo(-a.Gravity));
            Assert.That(a.CorridorTop - a.CorridorBottom, Is.EqualTo(9f), "Dual cube khóa lưới 9 block");
            Assert.That(b.Y, Is.EqualTo(a.CorridorTop - 0.5f).Within(1e-3f));

            TestUtil.Run(sim, TestUtil.Seconds(4f), TickInput.None);
            Assert.That(sim.Dual, Is.False);
            Assert.That(sim.PlayerCount, Is.EqualTo(1));
        }

        [Test]
        public void Dual_One_Dies_Both_Die()
        {
            var level = TestUtil.Flat().Add(ObjectType.PortalDualOn, 2f, 1.5f);
            level.Add(ObjectType.Spike, 8.5f, 8.5f, 180f); // trên trần, chỉ icon thứ hai chạm
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(1.5f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
            Assert.That(sim.DeadPlayer, Is.EqualTo(1));
        }

        /// <summary>X của người chơi ở tick đầu tiên mà điều kiện đúng (NaN nếu không xảy ra).</summary>
        static float XWhen(GameSimulation sim, int ticks, System.Func<GameSimulation, bool> cond)
        {
            for (int t = 0; t < ticks; t++)
            {
                sim.Step(TickInput.None);
                if (cond(sim)) return sim.Players[0].X;
            }
            return float.NaN;
        }

        [TestCase(ObjectType.Speed3x, 65f, 3)]
        [TestCase(ObjectType.SpeedHalf, 35f, 0)]
        public void Speed_Portal_Hitbox_Width_Matches_GD(ObjectType type, float gdWidth, int speed)
        {
            // GD: portal kích hoạt khi hộp 30 px của người chơi chạm hitbox portal (3x rộng 65 px, 0.5x rộng 35 px).
            var sim = TestUtil.Sim(TestUtil.Flat().Add(type, 10f, 0.5f));
            float x = XWhen(sim, TestUtil.Seconds(3f), s => s.SpeedIndex == speed);
            float expected = 10f - gdWidth / 60f - 0.5f;
            Assert.That(x, Is.InRange(expected, expected + 0.1f));
        }

        [Test]
        public void Gravity_Portal_Is_Narrower_Than_Form_Portal()
        {
            var g = TestUtil.Sim(TestUtil.Flat(FormKind.Ship).Add(ObjectType.PortalGravityFlip, 10f, 1.5f));
            var f = TestUtil.Sim(TestUtil.Flat().Add(ObjectType.PortalBall, 10f, 1.5f));
            float xg = XWhen(g, TestUtil.Seconds(3f), s => s.Players[0].Gravity < 0);
            float xf = XWhen(f, TestUtil.Seconds(3f), s => s.Players[0].Form == FormKind.Ball);
            Assert.That(xg, Is.InRange(10f - 25f / 60f - 0.5f, 10f - 25f / 60f - 0.4f));
            Assert.That(xf, Is.InRange(10f - 34f / 60f - 0.5f, 10f - 34f / 60f - 0.4f));
        }

        [Test]
        public void Wave_Touches_Portals_With_Small_Box()
        {
            // Hộp ngoài của wave chỉ 10 px nên chạm portal muộn hơn cube (hộp 30 px).
            var sim = TestUtil.Sim(TestUtil.Flat(FormKind.Wave).Add(ObjectType.PortalSizeMini, 10f, 1.5f));
            float x = XWhen(sim, TestUtil.Seconds(3f), s => s.Players[0].Mini);
            float expected = 10f - 31f / 60f - 10f / 60f;
            Assert.That(x, Is.InRange(expected, expected + 0.1f));
        }

        static float VelAfterPortal(FormKind from, ObjectType portal)
        {
            var sim = TestUtil.Sim(TestUtil.Flat(from).Add(portal, 30f, 1.5f));
            int k = 0;
            while (sim.Level.Objects[k].Type != portal) k++;
            var p = sim.Players[0];
            p.VelY = 8f;
            ObjectRegistry.HandlerOf(portal).Activate(sim, 0, ref p, in sim.Level.Objects[k]);
            return p.VelY;
        }

        [Test]
        public void Form_Change_Halves_Velocity_Only_For_Flying_Forms()
        {
            // GD 2.2: toggleFlyMode/BirdMode/DartMode/SwingMode giảm nửa vận tốc mỗi lần bật hoặc tắt;
            // ball, robot, spider giữ nguyên đà.
            Assert.That(VelAfterPortal(FormKind.Cube, ObjectType.PortalBall), Is.EqualTo(8f));
            Assert.That(VelAfterPortal(FormKind.Cube, ObjectType.PortalRobot), Is.EqualTo(8f));
            Assert.That(VelAfterPortal(FormKind.Ball, ObjectType.PortalSpider), Is.EqualTo(8f));
            Assert.That(VelAfterPortal(FormKind.Cube, ObjectType.PortalShip), Is.EqualTo(4f));
            Assert.That(VelAfterPortal(FormKind.Ship, ObjectType.PortalCube), Is.EqualTo(4f));
            Assert.That(VelAfterPortal(FormKind.Ship, ObjectType.PortalUfo), Is.EqualTo(2f));
            Assert.That(VelAfterPortal(FormKind.Ship, ObjectType.PortalShip), Is.EqualTo(8f));
        }

        [Test]
        public void Teleport_Moves_To_Exit_Height()
        {
            var level = TestUtil.Flat(FormKind.Ship)
                .Add(ObjectType.PortalTeleportIn, 2f, 1.5f)
                .Add(ObjectType.PortalTeleportOut, 6f, 5.5f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, 40, TickInput.None);
            Assert.That(sim.Players[0].Y, Is.GreaterThan(4f));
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
