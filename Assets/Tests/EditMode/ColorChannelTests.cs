using System.Collections.Generic;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>E14 (FDD_GDObjectEditor): kênh màu 1..999 và kênh đặc biệt, Color/Pulse theo kênh, tham số channel, lưu/đọc.</summary>
    public class ColorChannelTests
    {
        static LevelObject Obj(ObjectType t, float x, float y, Dictionary<string, object> p = null)
            => new LevelObject(t, x, y) { GroupIds = new int[0], Params = p };

        static Dictionary<string, object> P(params (string k, object v)[] kv)
        {
            var d = new Dictionary<string, object>();
            foreach (var (k, v) in kv) d[k] = v is int i ? (double)i : v is float f ? (double)f : v;
            return d;
        }

        static void AreRgb(Rgb expected, Rgb actual)
        {
            Assert.That(actual.R, Is.EqualTo(expected.R).Within(1e-4f), "R " + actual);
            Assert.That(actual.G, Is.EqualTo(expected.G).Within(1e-4f), "G " + actual);
            Assert.That(actual.B, Is.EqualTo(expected.B).Within(1e-4f), "B " + actual);
        }

        static readonly Rgb Red = new Rgb(1f, 0f, 0f);
        static readonly Rgb Blue = new Rgb(0f, 0f, 1f);

        // ---- Phân giải kênh ----

        [Test]
        public void TryParse_Accepts_Numbers_Names_And_Numeric_Strings()
        {
            Assert.That(ColorChannel.TryParse(5.0, out int c) && c == 5, Is.True);
            Assert.That(ColorChannel.TryParse(999.0, out c) && c == 999, Is.True);
            Assert.That(ColorChannel.TryParse("bg", out c) && c == ColorChannel.Bg, Is.True);
            Assert.That(ColorChannel.TryParse("ground", out c) && c == ColorChannel.Ground, Is.True);
            Assert.That(ColorChannel.TryParse("line", out c) && c == ColorChannel.Line, Is.True);
            Assert.That(ColorChannel.TryParse("object", out c) && c == ColorChannel.ObjectColor, Is.True);
            Assert.That(ColorChannel.TryParse("12", out c) && c == 12, Is.True);
        }

        [Test]
        public void TryParse_Rejects_Out_Of_Range_Fractions_And_Garbage()
        {
            Assert.That(ColorChannel.TryParse(0.0, out _), Is.False);
            Assert.That(ColorChannel.TryParse(1000.0, out _), Is.False);
            Assert.That(ColorChannel.TryParse(1.5, out _), Is.False);
            Assert.That(ColorChannel.TryParse(double.NaN, out _), Is.False);
            Assert.That(ColorChannel.TryParse("sky", out _), Is.False);
            Assert.That(ColorChannel.TryParse("0", out _), Is.False);
            Assert.That(ColorChannel.TryParse("-3", out _), Is.False);
            Assert.That(ColorChannel.TryParse(true, out _), Is.False);
            Assert.That(ColorChannel.TryParse(null, out _), Is.False);
        }

        [Test]
        public void NameOf_Round_Trips_Through_TryParse()
        {
            foreach (int id in new[] { 1, 42, 999, ColorChannel.Bg, ColorChannel.Ground, ColorChannel.Line, ColorChannel.ObjectColor })
            {
                Assert.That(ColorChannel.TryParse(ColorChannel.NameOf(id), out int back), Is.True, "id " + id);
                Assert.AreEqual(id, back);
            }
        }

        [Test]
        public void Read_Uses_Fallback_When_Missing_Or_Invalid()
        {
            Assert.AreEqual(ColorChannel.Bg, ColorChannel.Read(Obj(ObjectType.TriggerColor, 0, 0), ColorChannel.Bg));
            Assert.AreEqual(ColorChannel.Bg, ColorChannel.Read(Obj(ObjectType.TriggerColor, 0, 0, P(("channel", "nope"))), ColorChannel.Bg));
            Assert.AreEqual(7, ColorChannel.Read(Obj(ObjectType.TriggerColor, 0, 0, P(("channel", 7))), ColorChannel.Bg));
            Assert.AreEqual(ColorChannel.Ground, ColorChannel.Read(Obj(ObjectType.TriggerColor, 0, 0, P(("channel", "ground"))), ColorChannel.Bg));
        }

        // ---- Trạng thái kênh ----

        static LevelData LevelWith(params LevelObject[] objects)
        {
            var l = new LevelData { BackgroundColor = "#000000", GroundColor = "#00FF00" };
            l.Objects.AddRange(objects);
            return l;
        }

        [Test]
        public void Reset_Builds_Slots_For_Special_Used_And_Declared_Channels()
        {
            var l = LevelWith(Obj(ObjectType.Block, 1, 1, P(("channel", 5))), Obj(ObjectType.TriggerColor, 2, 0, P(("channel", 9))));
            l.ChannelColors[20] = "#FF0000";
            var st = new ColorChannelState();
            st.Reset(l);
            foreach (int c in new[] { 5, 9, 20, ColorChannel.Bg, ColorChannel.Ground, ColorChannel.Line, ColorChannel.ObjectColor,
                ColorChannel.Line3D, ColorChannel.P1, ColorChannel.P2, ColorChannel.Lbg })
                Assert.That(st.SlotOf(c), Is.GreaterThanOrEqualTo(0), "channel " + c);
            Assert.AreEqual(-1, st.SlotOf(6));
            Assert.AreEqual(ColorChannel.SpecialIds.Length + 3, st.Count, "kênh đặc biệt + 3 kênh người dùng (5, 9, 20)");
            AreRgb(Red, st.GetChannel(20, Rgb.White));
            AreRgb(Rgb.White, st.GetChannel(5, Blue)); // kênh người dùng chưa đặt màu: trắng
            AreRgb(new Rgb(0f, 1f, 0f), st.GetChannel(ColorChannel.Ground, Blue));
            AreRgb(Blue, st.GetChannel(6, Blue)); // kênh không dùng: fallback
        }

        [Test]
        public void Slot_Indices_Are_Stable_Between_Resets()
        {
            var l = LevelWith(Obj(ObjectType.Block, 1, 1, P(("channel", 5))));
            var st = new ColorChannelState();
            st.Reset(l);
            int before = st.SlotOf(5);
            st.Apply(5, Red, 0f);
            st.Reset(l);
            Assert.AreEqual(before, st.SlotOf(5));
            AreRgb(Rgb.White, st.GetChannel(5, Blue)); // Reset trả về màu gốc
        }

        [Test]
        public void Apply_Tweens_Only_The_Targeted_Channel()
        {
            var l = LevelWith(Obj(ObjectType.Block, 1, 1, P(("channel", 5))), Obj(ObjectType.Block, 2, 1, P(("channel", 6))));
            var st = new ColorChannelState();
            st.Reset(l);
            st.Apply(5, Red, 1f);
            st.Advance(0.5f);
            AreRgb(new Rgb(1f, 0.5f, 0.5f), st.GetChannel(5, Blue));
            AreRgb(Rgb.White, st.GetChannel(6, Blue));
            AreRgb(new Rgb(0f, 0f, 0f), st.GetChannel(ColorChannel.Bg, Blue));
            st.Advance(1f);
            AreRgb(Red, st.GetChannel(5, Blue));
        }

        [Test]
        public void Apply_Zero_Duration_Is_Instant_And_Retargets_From_Current()
        {
            var l = LevelWith(Obj(ObjectType.Block, 1, 1, P(("channel", 5))));
            var st = new ColorChannelState();
            st.Reset(l);
            st.Apply(5, Red, 0f);
            AreRgb(Red, st.GetChannel(5, Blue));
            st.Apply(5, Blue, 1f);
            st.Advance(0.5f);
            AreRgb(new Rgb(0.5f, 0f, 0.5f), st.GetChannel(5, Blue));
            st.Apply(5, Red, 1f); // đổi hướng giữa chừng: bắt đầu từ màu hiện tại
            AreRgb(new Rgb(0.5f, 0f, 0.5f), st.GetChannel(5, Blue));
        }

        [Test]
        public void Pulse_Blends_Then_Fades_Out_Per_Channel()
        {
            var l = LevelWith(Obj(ObjectType.Block, 1, 1, P(("channel", 5))), Obj(ObjectType.Block, 2, 1, P(("channel", 6))));
            var st = new ColorChannelState();
            st.Reset(l);
            st.Pulse(5, Red, 0.1f, 0.2f, 0.4f);
            st.Advance(0.15f); // đang giữ: trọn màu nhịp sáng
            AreRgb(Red, st.GetChannel(5, Blue));
            AreRgb(Rgb.White, st.GetChannel(6, Blue));
            st.Advance(0.35f); // 0.5s: 0.2s vào fadeOut(0.4s) -> trọng số 0.5
            AreRgb(new Rgb(1f, 0.5f, 0.5f), st.GetChannel(5, Blue));
            st.Advance(1f);
            AreRgb(Rgb.White, st.GetChannel(5, Blue)); // hết nhịp, về màu nền của kênh
        }

        [Test]
        public void Unknown_Channel_Is_A_Noop()
        {
            var st = new ColorChannelState();
            st.Reset(LevelWith());
            Assert.DoesNotThrow(() => { st.Apply(77, Red, 1f); st.Pulse(77, Red, 0.1f, 0.1f, 0.1f); st.Advance(0.5f); });
            Assert.AreEqual(ColorChannel.SpecialIds.Length, st.Count);
        }

        [Test]
        public void Bg_And_Ground_Behave_Like_Any_Other_Channel()
        {
            var st = new ColorChannelState();
            st.Reset(LevelWith());
            st.Apply(ColorChannel.Bg, Red, 0f);
            st.Pulse(ColorChannel.Ground, Blue, 0f, 1f, 0f);
            st.Advance(0.1f);
            AreRgb(Red, st.GetChannel(ColorChannel.Bg, Rgb.White));
            AreRgb(Blue, st.GetChannel(ColorChannel.Ground, Rgb.White));
        }

        // ---- LevelData ----

        [Test]
        public void BaseColor_Routes_Bg_Ground_And_User_Channels()
        {
            var l = new LevelData();
            l.SetBaseColor(ColorChannel.Bg, "#111111");
            l.SetBaseColor(ColorChannel.Ground, "#222222");
            l.SetBaseColor(5, "#333333");
            Assert.AreEqual("#111111", l.BackgroundColor);
            Assert.AreEqual("#222222", l.GroundColor);
            Assert.AreEqual("#333333", l.BaseColorOf(5));
            Assert.AreEqual("#FFFFFF", l.BaseColorOf(6));
            Assert.AreEqual(1, l.ChannelColors.Count);
            l.SetBaseColor(5, "#ffffff"); // trắng = mặc định, xóa mục
            Assert.AreEqual(0, l.ChannelColors.Count);
        }

        [Test]
        public void Clone_And_CopyMetaFrom_Copy_Channel_Colors_Independently()
        {
            var a = new LevelData();
            a.SetBaseColor(5, "#FF0000");
            var clone = a.Clone();
            a.SetBaseColor(5, "#00FF00");
            Assert.AreEqual("#FF0000", clone.BaseColorOf(5));

            var b = new LevelData();
            b.CopyMetaFrom(a);
            a.SetBaseColor(5, "#0000FF");
            Assert.AreEqual("#00FF00", b.BaseColorOf(5));
        }

        // ---- Lưu / đọc ----

        [Test]
        public void Serializer_RoundTrips_Channel_Colors_And_Channel_Params()
        {
            var l = LevelWith(Obj(ObjectType.Block, 3, 1, P(("channel", 5))), Obj(ObjectType.TriggerColor, 4, 0, P(("channel", "line"), ("color", "#FF0000"), ("duration", 1))),
                Obj(ObjectType.FinishLine, 10, 0));
            l.SetBaseColor(5, "#336699");
            l.SetBaseColor(ColorChannel.Line, "#AABBCC");
            string json = LevelSerializer.ToJson(l);
            var back = LevelSerializer.FromJson(json);
            Assert.AreEqual("#336699", back.BaseColorOf(5));
            Assert.AreEqual("#AABBCC", back.BaseColorOf(ColorChannel.Line));
            Assert.AreEqual(2, back.ChannelColors.Count);
            Assert.AreEqual(5, ColorChannel.Read(back.Objects[0], 0));
            Assert.AreEqual(ColorChannel.Line, ColorChannel.Read(back.Objects[1], 0));
            Assert.AreEqual(json, LevelSerializer.ToJson(back));
        }

        [Test]
        public void Serializer_Omits_Channels_Block_When_Empty()
        {
            Assert.That(LevelSerializer.ToJson(new LevelData()), Does.Not.Contain("\"channels\""));
        }

        [Test]
        public void Old_Levels_With_String_Channel_Load_And_Run_Unchanged()
        {
            var l = LevelWith(Obj(ObjectType.TriggerColor, 2, 0, P(("channel", "ground"), ("color", "#FF0000"), ("duration", 0))),
                Obj(ObjectType.TriggerPulse, 3, 0, P(("channel", "bg"), ("color", "#FFFFFF"))));
            var back = LevelSerializer.FromJson(LevelSerializer.ToJson(l));
            Assert.AreEqual(ColorChannel.Ground, ColorChannel.Read(back.Objects[0], 0));
            Assert.AreEqual(ColorChannel.Bg, ColorChannel.Read(back.Objects[1], 0));
            Assert.That(LevelValidator.Check(back).Any(i => i.Severity == IssueSeverity.Error && i.Message.Contains("channel")), Is.False);
        }

        [Test]
        public void Serializer_Ignores_Bad_Channel_Entries()
        {
            var l = new LevelData();
            l.SetBaseColor(5, "#336699");
            string json = LevelSerializer.ToJson(l)
                .Replace("\"5\"", "\"banana\"");
            var back = LevelSerializer.FromJson(json);
            Assert.AreEqual(0, back.ChannelColors.Count);
        }

        // ---- Schema và validator ----

        [Test]
        public void Schema_Color_And_Pulse_Use_Channel_Kind_With_Same_Defaults()
        {
            foreach (var t in new[] { ObjectType.TriggerColor, ObjectType.TriggerPulse })
            {
                var def = ParamSchema.For(t).Single(d => d.Key == "channel");
                Assert.AreEqual(ParamKind.Channel, def.Kind);
                Assert.That(def.Required, Is.True);
                Assert.AreEqual("bg", def.Default);
            }
            Assert.AreEqual("channel=bg; color=#FF3366; duration=0.5", ParamSchema.Format(ParamSchema.Defaults(ObjectType.TriggerColor)));
        }

        [Test]
        public void Schema_Offers_Optional_Channel_On_Blocks_And_Decorations_Only()
        {
            var block = ParamSchema.For(ObjectType.Block).Single(d => d.Key == "channel");
            Assert.AreEqual(ParamKind.Channel, block.Kind);
            Assert.That(block.Required, Is.False);
            Assert.That(ParamSchema.For(ObjectType.Saw).Any(d => d.Key == "channel"), Is.True);
            Assert.That(ParamSchema.For(ObjectType.Spike).Any(d => d.Key == "channel"), Is.True);
            Assert.That(ParamSchema.For(ObjectType.FinishLine)?.Any(d => d.Key == "channel") ?? false, Is.False);
            Assert.That(ParamSchema.For(ObjectType.TriggerMove).Any(d => d.Key == "channel"), Is.False);
            // Tham số tùy chọn không có trong giá trị mặc định: khối mới không bị gán kênh.
            Assert.IsNull(ParamSchema.Defaults(ObjectType.Block));
        }

        [Test]
        public void Schema_Validate_Channel()
        {
            var def = ParamSchema.For(ObjectType.TriggerColor).Single(d => d.Key == "channel");
            Assert.IsNull(ParamSchema.Validate(def, "bg"));
            Assert.IsNull(ParamSchema.Validate(def, "object"));
            Assert.IsNull(ParamSchema.Validate(def, 12.0));
            Assert.IsNotNull(ParamSchema.Validate(def, 0.0));
            Assert.IsNotNull(ParamSchema.Validate(def, 1000.0));
            Assert.IsNotNull(ParamSchema.Validate(def, "sky"));
            Assert.IsNotNull(ParamSchema.Validate(def, true));
        }

        [Test]
        public void Validator_Flags_Invalid_Channel_On_Any_Object()
        {
            var l = LevelWith(Obj(ObjectType.Block, 1, 1, P(("channel", 1000))), Obj(ObjectType.TriggerColor, 2, 0, P(("channel", "sky"))),
                Obj(ObjectType.Block, 4, 1, P(("channel", 5))), Obj(ObjectType.FinishLine, 10, 0));
            var errors = LevelValidator.Check(l).Where(i => i.Severity == IssueSeverity.Error && i.Message.Contains("channel")).ToList();
            Assert.AreEqual(2, errors.Count);
            CollectionAssert.AreEquivalent(new[] { 0, 1 }, errors.Select(e => e.ObjectIndex));
        }
    }
}
