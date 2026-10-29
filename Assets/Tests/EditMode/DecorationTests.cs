using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Object trang trí: chỉ là hình, không va chạm, có màu / lớp vẽ / quay trong tham số.</summary>
    public class DecorationTests
    {
        static readonly ObjectType[] All =
        {
            ObjectType.DecoSquare, ObjectType.DecoBlock, ObjectType.DecoCircle, ObjectType.DecoRing, ObjectType.DecoTriangle,
            ObjectType.DecoSlope, ObjectType.DecoGlow, ObjectType.DecoArrow, ObjectType.DecoGear, ObjectType.DecoLine,
        };

        /// <summary>Trang trí kiểu GD (dải 110..139).</summary>
        static readonly ObjectType[] GdStyle =
        {
            ObjectType.DecoSlab, ObjectType.DecoSlopeWide, ObjectType.DecoPillar, ObjectType.DecoPillarTall, ObjectType.DecoBar,
            ObjectType.DecoBeam, ObjectType.DecoChain, ObjectType.DecoSpikeTiny, ObjectType.DecoSpikeLow, ObjectType.DecoSpikeTall,
            ObjectType.DecoDot, ObjectType.DecoCircleBig, ObjectType.DecoRingBig, ObjectType.DecoHalo, ObjectType.DecoGlowSmall,
            ObjectType.DecoGearBig, ObjectType.DecoGearSmall, ObjectType.DecoBlockBig, ObjectType.DecoBlockMini, ObjectType.DecoSquareBig,
            ObjectType.DecoArrowLong, ObjectType.DecoTriangleBig, ObjectType.DecoSlopeSmall,
        };

        [Test]
        public void Gd_Style_Decoration_Ids_Are_Stable_And_In_Range()
        {
            Assert.That((int)ObjectType.DecoSlab, Is.EqualTo(110));
            Assert.That((int)ObjectType.DecoSlopeSmall, Is.EqualTo(132));
            foreach (var t in GdStyle) Assert.That((int)t, Is.InRange(110, 139), t.ToString());
            Assert.That(GdStyle.Distinct().Count(), Is.EqualTo(GdStyle.Length));
            Assert.That(ObjectRegistry.IsDecoration((ObjectType)109), Is.False);
            Assert.That(ObjectRegistry.IsDecoration((ObjectType)140), Is.False);
        }

        [Test]
        public void Gd_Style_Decoration_Has_No_Gameplay_Role_And_Is_Passable()
        {
            foreach (var t in GdStyle)
            {
                Assert.That(ObjectRegistry.IsDecoration(t), t.ToString());
                Assert.That(ObjectRegistry.CategoryOf(t), Is.EqualTo(ObjectCategory.None), t.ToString());
                Assert.That(ObjectRegistry.HandlerOf(t), Is.Null, t.ToString());
            }
            var l = TestUtil.Flat();
            for (int i = 0; i < GdStyle.Length; i++)
                for (int y = 0; y < 4; y++)
                    l.Add(GdStyle[i], 5f + i, 0.5f + y);
            var sim = TestUtil.Sim(l);
            TestUtil.Run(sim, TestUtil.Seconds(3f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
            Assert.That(sim.Players[0].Form, Is.EqualTo(FormKind.Cube));
        }

        [Test]
        public void Gd_Style_Decoration_Is_In_Palette_Tabs_With_Params()
        {
            foreach (var t in GdStyle)
            {
                Assert.That(EditorPalette.GroupOf(t), Is.GreaterThanOrEqualTo(0), t.ToString());
                Assert.That(EditorPalette.DisplayName(t), Is.Not.EqualTo(t.ToString()), "thiếu tên hiển thị: " + t);
                Assert.That(ParamSchema.SupportsScale(t), t.ToString());
                Assert.That(ParamSchema.Defaults(t)["z"], Is.EqualTo(ObjectRegistry.DefaultDecoLayer), t.ToString());
                Assert.That(ParamSchema.Find(t, "color"), Is.Not.Null, t.ToString());
            }
            CollectionAssert.IsSubsetOf(GdStyle, EditorPalette.Search("trang tri"));
            // Nhóm "Trang trí" gốc giữ nguyên 10 loại.
            CollectionAssert.AreEquivalent(All, EditorPalette.Groups[EditorPalette.GroupOf(ObjectType.DecoSquare)].Types);
        }

        [Test]
        public void Gd_Style_Decoration_Does_Not_Extend_Level_End_Or_Warn_When_Stacked()
        {
            var end = new LevelData { Name = "t" };
            end.Add(ObjectType.Block, 10f, 0.5f).Add(ObjectType.DecoHalo, 300f, 3f);
            Assert.That(LevelBaker.Bake(end, TestUtil.Config()).FinishX, Is.LessThan(30f));

            var l = TestUtil.Flat();
            l.Add(ObjectType.DecoPillar, 5f, 0.5f).Add(ObjectType.DecoPillar, 5f, 0.5f);
            Assert.That(LevelValidator.Check(l).Count(i => i.Message.Contains("trùng")), Is.EqualTo(0));
        }

        [Test]
        public void Decoration_Has_No_Gameplay_Role()
        {
            foreach (var t in All)
            {
                Assert.That(ObjectRegistry.IsDecoration(t), t.ToString());
                Assert.That(ObjectRegistry.CategoryOf(t), Is.EqualTo(ObjectCategory.None), t.ToString());
                Assert.That(ObjectRegistry.HandlerOf(t), Is.Null, t.ToString());
            }
            Assert.That(ObjectRegistry.IsDecoration(ObjectType.Block), Is.False);
            Assert.That(ObjectRegistry.IsDecoration(ObjectType.TriggerCamera), Is.False);
        }

        [Test]
        public void Player_Passes_Through_Decoration()
        {
            // Hàng trang trí đủ loại chắn ngang đường chạy: không chết, không bị đỡ, không đổi form.
            var l = TestUtil.Flat();
            for (int i = 0; i < All.Length; i++)
                for (int y = 0; y < 4; y++)
                    l.Add(All[i], 5f + i, 0.5f + y);
            var sim = TestUtil.Sim(l);
            TestUtil.Run(sim, TestUtil.Seconds(3f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running));
            Assert.That(sim.Players[0].X, Is.GreaterThan(20f));
            Assert.That(sim.Players[0].Form, Is.EqualTo(FormKind.Cube));
        }

        [Test]
        public void Decoration_Does_Not_Extend_Level_End()
        {
            var l = new LevelData { Name = "t" };
            l.Add(ObjectType.Block, 10f, 0.5f).Add(ObjectType.DecoGlow, 300f, 3f);
            var baked = LevelBaker.Bake(l, TestUtil.Config());
            Assert.That(baked.FinishX, Is.LessThan(30f));
        }

        [Test]
        public void Stacked_Decoration_Is_Not_A_Duplicate_Warning()
        {
            var l = TestUtil.Flat();
            l.Add(ObjectType.DecoSquare, 5f, 0.5f).Add(ObjectType.DecoSquare, 5f, 0.5f);
            l.Add(ObjectType.Block, 8f, 0.5f).Add(ObjectType.Block, 8f, 0.5f);
            var issues = LevelValidator.Check(l);
            Assert.That(issues.Count(i => i.Message.Contains("trùng")), Is.EqualTo(1));
        }

        [Test]
        public void Palette_And_Params()
        {
            int group = EditorPalette.GroupOf(ObjectType.DecoSquare);
            Assert.That(group, Is.GreaterThanOrEqualTo(0));
            CollectionAssert.AreEquivalent(All, EditorPalette.Groups[group].Types);
            CollectionAssert.IsSubsetOf(All, EditorPalette.Search("trang tri"));

            foreach (var t in All)
            {
                Assert.That(ParamSchema.SupportsScale(t), t.ToString());
                var d = ParamSchema.Defaults(t);
                Assert.That(d["color"], Is.EqualTo("#FFFFFF"));
                Assert.That(d["z"], Is.EqualTo(ObjectRegistry.DefaultDecoLayer));
                var z = ParamSchema.Find(t, "z");
                Assert.That(ParamSchema.Validate(z, "T2"), Is.Null);
                Assert.That(ParamSchema.Validate(z, "X9"), Is.Not.Null);
                Assert.That(ParamSchema.Find(t, "spin"), Is.Not.Null);
                Assert.That(ParamSchema.Find(t, "opacity"), Is.Not.Null);
            }
        }

        [Test]
        public void Decoration_Params_Survive_Json()
        {
            var l = TestUtil.Flat();
            var o = new LevelObject(ObjectType.DecoGear, 3f, 2f, 45f) { Scale = 2.5f, GroupIds = new[] { 4 } };
            o.Params = ParamSchema.Defaults(ObjectType.DecoGear);
            o.Params["color"] = "#12AB34";
            o.Params["z"] = "T3";
            o.Params["spin"] = 90d;
            l.Objects.Add(o);
            var back = LevelSerializer.FromJson(LevelSerializer.ToJson(l)).Objects.Single(x => x.Type == ObjectType.DecoGear);
            Assert.That(back.GetString("color", ""), Is.EqualTo("#12AB34"));
            Assert.That(back.GetString("z", ""), Is.EqualTo("T3"));
            Assert.That(back.GetFloat("spin", 0f), Is.EqualTo(90f));
            Assert.That(back.Scale, Is.EqualTo(2.5f));
        }
    }
}
