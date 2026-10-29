using System.Collections.Generic;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>E12 (FDD_GDObjectEditor): nới registry, ParamKind.Int, noTouch, skin, easing mở rộng, tương thích ngược.</summary>
    public class FoundationTests
    {
        static LevelObject Obj(ObjectType t, float x, float y, int[] groups = null, Dictionary<string, object> p = null)
            => new LevelObject(t, x, y) { GroupIds = groups ?? new int[0], Params = p };

        static Dictionary<string, object> P(params (string k, object v)[] kv)
        {
            var d = new Dictionary<string, object>();
            foreach (var (k, v) in kv) d[k] = v is int i ? (double)i : v is float f ? (double)f : v;
            return d;
        }

        // ---- Registry ----

        [Test]
        public void Registry_Ranges_Cover_New_Ids()
        {
            Assert.That(ObjectRegistry.IsPad((ObjectType)44), Is.True);
            Assert.That(ObjectRegistry.IsPad((ObjectType)50), Is.False);
            Assert.That(ObjectRegistry.IsOrb((ObjectType)58), Is.True);
            Assert.That(ObjectRegistry.IsOrb((ObjectType)59), Is.True);
            Assert.That(ObjectRegistry.IsOrb((ObjectType)60), Is.False);
            Assert.That(ObjectRegistry.IsScriptTrigger(ObjectType.TriggerMove), Is.True);
            Assert.That(ObjectRegistry.IsScriptTrigger(ObjectType.TriggerCamera), Is.True);
            Assert.That(ObjectRegistry.IsScriptTrigger((ObjectType)200), Is.True);
            Assert.That(ObjectRegistry.IsScriptTrigger((ObjectType)249), Is.True);
            Assert.That(ObjectRegistry.IsScriptTrigger((ObjectType)250), Is.False);
            Assert.That(ObjectRegistry.IsScriptTrigger(ObjectType.Block), Is.False);
        }

        [Test]
        public void Registry_HandlerOf_Is_Safe_For_Large_And_Negative_Ids()
        {
            Assert.That(ObjectRegistry.HandlerOf((ObjectType)200), Is.Null);
            Assert.That(ObjectRegistry.HandlerOf((ObjectType)255), Is.Null);
            Assert.That(ObjectRegistry.HandlerOf((ObjectType)256), Is.Null);
            Assert.That(ObjectRegistry.HandlerOf((ObjectType)(-1)), Is.Null);
            Assert.That(ObjectRegistry.HandlerOf(ObjectType.OrbYellow), Is.Not.Null);
            Assert.That(ObjectRegistry.HandlerOf(ObjectType.PortalReverse), Is.Not.Null);
        }

        [Test]
        public void Enum_Ids_Are_Unchanged()
        {
            // ID đã lưu trong file level không được đổi (chỉ được thêm).
            Assert.That((int)ObjectType.Block, Is.EqualTo(1));
            Assert.That((int)ObjectType.PortalReverse, Is.EqualTo(36));
            Assert.That((int)ObjectType.PadBlue, Is.EqualTo(43));
            Assert.That((int)ObjectType.OrbDashPink, Is.EqualTo(57));
            Assert.That((int)ObjectType.BlockF, Is.EqualTo(64));
            Assert.That((int)ObjectType.TriggerCamera, Is.EqualTo(76));
            Assert.That((int)ObjectType.DecoLine, Is.EqualTo(99));
        }

        // ---- ParamSchema ----

        [Test]
        public void Int_Param_Validates_Integer_In_Range()
        {
            var def = new ParamDef { Key = "count", Kind = ParamKind.Int, Default = 1d, Min = 1, Max = 100000 };
            Assert.That(ParamSchema.Validate(def, 5d), Is.Null);
            Assert.That(ParamSchema.Validate(def, 100000d), Is.Null);
            Assert.That(ParamSchema.Validate(def, 2.5d), Is.Not.Null, "không nguyên");
            Assert.That(ParamSchema.Validate(def, 0d), Is.Not.Null, "dưới min");
            Assert.That(ParamSchema.Validate(def, 100001d), Is.Not.Null, "trên max");
            Assert.That(ParamSchema.Validate(def, double.NaN), Is.Not.Null);
            Assert.That(ParamSchema.Validate(def, double.PositiveInfinity), Is.Not.Null);
            Assert.That(ParamSchema.Validate(def, "5"), Is.Not.Null, "không phải số");
        }

        [Test]
        public void Group_Param_Still_Validates_As_Before()
        {
            var def = ParamSchema.Find(ObjectType.TriggerMove, "target");
            Assert.That(def.Kind, Is.EqualTo(ParamKind.Group));
            Assert.That(ParamSchema.Validate(def, 1d), Is.Null);
            Assert.That(ParamSchema.Validate(def, 0d), Is.Not.Null);
            Assert.That(ParamSchema.Validate(def, 1.5d), Is.Not.Null);
            Assert.That(ParamSchema.Validate(def, (double)(ParamSchema.MaxGroupId + 1)), Is.Not.Null);
        }

        [Test]
        public void Move_Easing_Keeps_Old_Names_First_And_Adds_New()
        {
            var easing = ParamSchema.Find(ObjectType.TriggerMove, "easing");
            Assert.That(easing.Options.Take(2), Is.EqualTo(new[] { "linear", "inOut" }));
            Assert.That(easing.Options, Does.Contain("easeIn").And.Contain("easeOut"));
            Assert.That(easing.Default, Is.EqualTo("inOut"));
            foreach (var name in easing.Options) Assert.That(ParamSchema.Validate(easing, name), Is.Null);

            var rate = ParamSchema.Find(ObjectType.TriggerMove, "rate");
            Assert.That(rate, Is.Not.Null);
            Assert.That(rate.Required, Is.False, "tùy chọn: không điền sẵn để level cũ không đổi");
            Assert.That(ParamSchema.Validate(rate, 2d), Is.Null);
            Assert.That(ParamSchema.Validate(rate, 0d), Is.Not.Null);
            Assert.That(ParamSchema.Validate(rate, 21d), Is.Not.Null);
        }

        [Test]
        public void NoTouch_And_Skin_Are_Optional_And_Only_Where_Meaningful()
        {
            foreach (var t in new[] { ObjectType.Block, ObjectType.Spike, ObjectType.Slope, ObjectType.OrbYellow, ObjectType.PadPink, ObjectType.PortalShip, ObjectType.BlockD })
            {
                var nt = ParamSchema.Find(t, "noTouch");
                Assert.That(nt, Is.Not.Null, t.ToString());
                Assert.That(nt.Required, Is.False, t.ToString());
            }
            foreach (var t in new[] { ObjectType.TriggerMove, ObjectType.FinishLine, ObjectType.DecoSquare })
                Assert.That(ParamSchema.Find(t, "noTouch"), Is.Null, t.ToString());

            foreach (var t in new[] { ObjectType.Block, ObjectType.Slab, ObjectType.Slope, ObjectType.SlopeWide, ObjectType.Spike, ObjectType.SpikeSmall })
            {
                var skin = ParamSchema.Find(t, "skin");
                Assert.That(skin, Is.Not.Null, t.ToString());
                Assert.That(skin.Required, Is.False, t.ToString());
                Assert.That(skin.Default, Is.EqualTo("solid"));
            }
            Assert.That(ParamSchema.Find(ObjectType.Saw, "skin"), Is.Null);
            Assert.That(ParamSchema.Find(ObjectType.OrbYellow, "skin"), Is.Null);
        }

        [Test]
        public void Defaults_Of_Existing_Types_Are_Unchanged()
        {
            // Tham số mới đều tùy chọn nên đặt object mới không sinh thêm param nào.
            Assert.That(ParamSchema.Defaults(ObjectType.Block), Is.Null);
            Assert.That(ParamSchema.Defaults(ObjectType.Spike), Is.Null);
            var move = ParamSchema.Defaults(ObjectType.TriggerMove);
            Assert.That(move.Keys.OrderBy(k => k), Is.EqualTo(new[] { "duration", "dx", "dy", "easing", "target" }));
            Assert.That(move.ContainsKey("rate"), Is.False);
        }

        // ---- Ease ----

        [Test]
        public void Ease_Linear_And_InOut_Match_Legacy_Formulas()
        {
            for (int i = 0; i <= 20; i++)
            {
                float k = i / 20f;
                Assert.That(Ease.Apply(Ease.Linear, k, 2f), Is.EqualTo(k));
                Assert.That(Ease.Apply(Ease.InOut, k, 2f), Is.EqualTo(k * k * (3f - 2f * k)));
                Assert.That(Ease.Apply(Ease.InOut, k, 7f), Is.EqualTo(k * k * (3f - 2f * k)), "rate không ảnh hưởng inOut");
            }
        }

        [Test]
        public void Ease_In_And_Out_Use_Rate_As_Exponent()
        {
            Assert.That(Ease.Apply(Ease.EaseIn, 0.5f, 2f), Is.EqualTo(0.25f).Within(1e-6f));
            Assert.That(Ease.Apply(Ease.EaseOut, 0.5f, 2f), Is.EqualTo(0.75f).Within(1e-6f));
            Assert.That(Ease.Apply(Ease.EaseIn, 0.5f, 3f), Is.EqualTo(0.125f).Within(1e-6f));
            foreach (byte m in new[] { Ease.EaseIn, Ease.EaseOut })
            {
                Assert.That(Ease.Apply(m, 0f, 2.5f), Is.EqualTo(0f).Within(1e-6f));
                Assert.That(Ease.Apply(m, 1f, 2.5f), Is.EqualTo(1f).Within(1e-6f));
            }
        }

        [Test]
        public void Ease_Mode_Maps_Names_And_Unknown_Is_Linear()
        {
            Assert.That(Ease.Mode("linear"), Is.EqualTo(Ease.Linear));
            Assert.That(Ease.Mode("inOut"), Is.EqualTo(Ease.InOut));
            Assert.That(Ease.Mode("easeIn"), Is.EqualTo(Ease.EaseIn));
            Assert.That(Ease.Mode("easeOut"), Is.EqualTo(Ease.EaseOut));
            Assert.That(Ease.Mode("bogus"), Is.EqualTo(Ease.Linear));
        }

        [Test]
        public void Move_EaseIn_Lags_Linear_And_Both_Reach_Target()
        {
            GameSimulation Run(string easing, float seconds)
            {
                var level = TestUtil.Flat();
                level.Objects.Add(Obj(ObjectType.Block, 20.5f, 5.5f, new[] { 1 }));
                level.Objects.Add(Obj(ObjectType.TriggerMove, 2f, 0f, null,
                    P(("target", 1), ("dy", -2), ("duration", 1.0), ("easing", easing), ("rate", 3))));
                var sim = TestUtil.Sim(level);
                TestUtil.Run(sim, TestUtil.Seconds(seconds), TickInput.None);
                return sim;
            }
            int Block(GameSimulation s) => System.Array.FindIndex(s.Level.Objects, o => o.Type == ObjectType.Block);

            var lin = Run("linear", 0.7f);
            var easeIn = Run("easeIn", 0.7f);
            var easeOut = Run("easeOut", 0.7f);
            float l = -lin.OffsetY(Block(lin)), i = -easeIn.OffsetY(Block(easeIn)), o = -easeOut.OffsetY(Block(easeOut));
            Assert.That(l, Is.GreaterThan(0f).And.LessThan(2f));
            Assert.That(i, Is.LessThan(l), "easeIn chậm lúc đầu");
            Assert.That(o, Is.GreaterThan(l), "easeOut nhanh lúc đầu");

            foreach (var e in new[] { "linear", "inOut", "easeIn", "easeOut" })
            {
                var done = Run(e, 1.6f);
                Assert.That(done.OffsetY(Block(done)), Is.EqualTo(-2f).Within(1e-4f), e);
            }
        }

        // ---- noTouch ----

        [Test]
        public void NoTouch_Block_Does_Not_Collide_But_Normal_Block_Does()
        {
            LevelData Wall(bool noTouch)
            {
                var level = TestUtil.Flat();
                for (int y = 0; y < 3; y++)
                    level.Objects.Add(Obj(ObjectType.Block, 20.5f, y + 0.5f, null, noTouch ? P(("noTouch", true)) : null));
                return level;
            }
            var solid = TestUtil.Sim(Wall(false));
            TestUtil.Run(solid, TestUtil.Seconds(2.5f), TickInput.None);
            Assert.That(solid.Status, Is.EqualTo(SimStatus.Dead));

            var ghost = TestUtil.Sim(Wall(true));
            TestUtil.Run(ghost, TestUtil.Seconds(2.5f), TickInput.None);
            Assert.That(ghost.Status, Is.EqualTo(SimStatus.Running), "đi xuyên qua khối noTouch");
        }

        [Test]
        public void NoTouch_Spike_Is_Harmless()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.Spike, 15.5f, 0.5f, null, P(("noTouch", true))));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(2f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
        }

        [Test]
        public void NoTouch_Bake_Drops_Collision_Role_But_Keeps_Object_And_Flag()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.Block, 20.5f, 0.5f, null, P(("noTouch", true))));
            level.Objects.Add(Obj(ObjectType.Block, 22.5f, 0.5f));
            var baked = LevelBaker.Bake(level, TestUtil.Config());
            var objs = baked.Objects.Where(o => o.Type == ObjectType.Block).OrderBy(o => o.X).ToArray();
            Assert.That(objs.Length, Is.EqualTo(2), "vẫn còn trong level để vẽ");
            Assert.That(objs[0].NoTouch, Is.True);
            Assert.That(objs[0].Category, Is.EqualTo(ObjectCategory.None));
            Assert.That(objs[1].NoTouch, Is.False);
            Assert.That(objs[1].Category, Is.EqualTo(ObjectCategory.Solid));
        }

        [Test]
        public void NoTouch_Does_Not_Affect_Triggers_Or_Finish()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.TriggerToggle, 5f, 0f, null, P(("target", 1), ("on", false), ("noTouch", true))));
            level.Objects.Add(Obj(ObjectType.FinishLine, 30f, 0f, null, P(("noTouch", true))));
            var baked = LevelBaker.Bake(level, TestUtil.Config());
            Assert.That(baked.Objects.First(o => o.Type == ObjectType.TriggerToggle).Category, Is.EqualTo(ObjectCategory.Script));
            Assert.That(baked.Objects.First(o => o.Type == ObjectType.FinishLine).Category, Is.EqualTo(ObjectCategory.Finish));
            Assert.That(baked.HasFinish, Is.True);
        }

        [Test]
        public void NoTouch_Orb_Is_Not_Triggerable()
        {
            LevelData Level(bool noTouch)
            {
                var level = TestUtil.Flat();
                level.Objects.Add(Obj(ObjectType.PadRed, 6.5f, 0.5f, null, noTouch ? P(("noTouch", true)) : null));
                return level;
            }
            float Peak(LevelData l)
            {
                var sim = TestUtil.Sim(l);
                float max = 0f;
                for (int i = 0; i < TestUtil.Seconds(1.5f); i++)
                {
                    sim.Step(TickInput.None);
                    max = System.Math.Max(max, sim.Players[0].Y);
                }
                return max;
            }
            Assert.That(Peak(Level(false)), Is.GreaterThan(Peak(Level(true)) + 1f));
        }

        // ---- Tương thích ngược / serializer ----

        [Test]
        public void New_Params_Survive_Serializer_Roundtrip()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.Block, 10.5f, 0.5f, null, P(("noTouch", true), ("skin", "outline"))));
            level.Objects.Add(Obj(ObjectType.TriggerMove, 5f, 0f, null, P(("target", 3), ("dy", 1), ("duration", 0.5), ("easing", "easeOut"), ("rate", 2.5))));
            var back = LevelSerializer.FromJson(LevelSerializer.ToJson(level));

            var block = back.Objects.First(o => o.Type == ObjectType.Block);
            Assert.That(block.GetBool("noTouch", false), Is.True);
            Assert.That(block.GetString("skin", ""), Is.EqualTo("outline"));
            var move = back.Objects.First(o => o.Type == ObjectType.TriggerMove);
            Assert.That(move.GetString("easing", ""), Is.EqualTo("easeOut"));
            Assert.That(move.GetFloat("rate", 0f), Is.EqualTo(2.5f));
        }

        [Test]
        public void Legacy_Move_Without_Rate_Bakes_With_Default_Rate()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.TriggerMove, 5f, 0f, null, P(("target", 1), ("dy", 1), ("duration", 0.5), ("easing", "inOut"))));
            var baked = LevelBaker.Bake(level, TestUtil.Config());
            var mv = baked.Objects.First(o => o.Type == ObjectType.TriggerMove);
            Assert.That(mv.Easing, Is.EqualTo(Ease.InOut));
            Assert.That(mv.Rate, Is.EqualTo(Ease.DefaultRate));
        }
    }
}
