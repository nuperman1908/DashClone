using System.Collections.Generic;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>
    /// E17 (FDD F21, F10): Select Filter theo loại/layer/group, Go to Group, Next Free Group và đường nối
    /// trigger → group (target, center, follow). Chạy trên model thuần.
    /// </summary>
    [TestFixture]
    public class EditorSelectTests
    {
        static LevelEditModel Model(out LevelData level)
        {
            level = new LevelData { Name = "t" };
            level.Objects.Add(new LevelObject(ObjectType.FinishLine, 100f, 0f));
            return new LevelEditModel(level);
        }

        static LevelObject Add(LevelData l, ObjectType t, float x, int layer = 0, params int[] groups)
        {
            var o = new LevelObject(t, x, 0.5f) { Layer = layer, GroupIds = groups };
            l.Objects.Add(o);
            return o;
        }

        static LevelObject Trig(LevelData l, ObjectType t, float x, params (string, object)[] ps)
        {
            var o = new LevelObject(t, x, 0f) { Params = new Dictionary<string, object>() };
            foreach (var (k, v) in ps) o.Params[k] = v;
            l.Objects.Add(o);
            return o;
        }

        // ------------------------------------------------------------ Select Filter

        [Test]
        public void Filter_Matches_Every_Active_Criterion()
        {
            var l = new LevelData();
            var a = Add(l, ObjectType.Block, 1f, 2, 5);
            var b = Add(l, ObjectType.Spike, 2f, 2, 5);
            var c = Add(l, ObjectType.Block, 3f, 0, 5, 6);

            var f = new SelectFilter();
            Assert.IsTrue(f.IsEmpty);
            Assert.IsTrue(f.Matches(a) && f.Matches(b) && f.Matches(c), "bộ lọc rỗng khớp tất cả");

            f.Types.Add(ObjectType.Block);
            Assert.IsTrue(f.Matches(a) && !f.Matches(b) && f.Matches(c));
            f.Layer = 2;
            Assert.IsTrue(f.Matches(a) && !f.Matches(b) && !f.Matches(c));
            f.Layer = -1; f.Group = 6;
            Assert.IsTrue(!f.Matches(a) && !f.Matches(b) && f.Matches(c));
            Assert.IsFalse(f.IsEmpty);
        }

        [Test]
        public void Filter_Group_Ignores_Object_Without_GroupIds()
        {
            var o = new LevelObject(ObjectType.Block, 0f, 0f) { GroupIds = null };
            Assert.IsFalse(new SelectFilter { Group = 3 }.Matches(o));
        }

        [Test]
        public void SelectWhere_Four_Modes()
        {
            var m = Model(out var l);
            var b1 = Add(l, ObjectType.Block, 1f, 0, 1);
            var b2 = Add(l, ObjectType.Block, 2f, 1, 1);
            var s1 = Add(l, ObjectType.Spike, 3f, 0, 2);
            var s2 = Add(l, ObjectType.Spike, 4f, 1, 2);

            var spikes = new SelectFilter();
            spikes.Types.Add(ObjectType.Spike);
            Assert.AreEqual(2, m.SelectWhere(spikes));
            CollectionAssert.AreEquivalent(new[] { s1, s2 }, m.Selection);

            var blocks = new SelectFilter();
            blocks.Types.Add(ObjectType.Block);
            Assert.AreEqual(4, m.SelectWhere(blocks, SelectMode.Add));

            Assert.AreEqual(2, m.SelectWhere(new SelectFilter { Layer = 1 }, SelectMode.Within));
            CollectionAssert.AreEquivalent(new[] { b2, s2 }, m.Selection);

            Assert.AreEqual(1, m.SelectWhere(spikes, SelectMode.Subtract));
            CollectionAssert.AreEquivalent(new[] { b2 }, m.Selection);

            Assert.AreEqual(2, m.SelectWhere(new SelectFilter { Group = 1 }), "Replace bỏ vùng chọn cũ");
            CollectionAssert.AreEquivalent(new[] { b1, b2 }, m.Selection);
        }

        [Test]
        public void SelectWhere_Add_Does_Not_Duplicate()
        {
            var m = Model(out var l);
            var b = Add(l, ObjectType.Block, 1f);
            m.Select(new[] { b });
            var f = new SelectFilter();
            f.Types.Add(ObjectType.Block);
            Assert.AreEqual(1, m.SelectWhere(f, SelectMode.Add));
        }

        [Test]
        public void SelectWhere_Skips_Locked_Hidden_And_Other_Current_Layer()
        {
            var m = Model(out var l);
            var open = Add(l, ObjectType.Block, 1f, 0);
            Add(l, ObjectType.Block, 2f, 1);
            Add(l, ObjectType.Block, 3f, 2);
            m.SetLayerLocked(1, true);
            m.SetLayerHidden(2, true);
            var f = new SelectFilter();
            f.Types.Add(ObjectType.Block);
            Assert.AreEqual(1, m.SelectWhere(f));
            Assert.AreSame(open, m.Selection[0]);

            m.SetLayerLocked(1, false);
            m.SetLayerHidden(2, false);
            m.SetCurrentLayer(0);
            Assert.AreEqual(1, m.SelectWhere(f), "chỉ lớp đang sửa");
        }

        [Test]
        public void SelectWhere_Selection_Event_Fires()
        {
            var m = Model(out var l);
            Add(l, ObjectType.Block, 1f);
            int n = 0;
            m.Changed += () => n++;
            var f = new SelectFilter();
            f.Types.Add(ObjectType.Block);
            m.SelectWhere(f);
            Assert.Greater(n, 0);
        }

        [Test]
        public void OfPaletteGroup_Covers_All_Types_Of_That_Group()
        {
            int idx = System.Array.FindIndex(EditorPalette.Groups, g => g.Types.Contains(ObjectType.TriggerMove));
            var f = SelectFilter.OfPaletteGroup(idx);
            foreach (var t in EditorPalette.Groups[idx].Types) Assert.IsTrue(f.Types.Contains(t), t.ToString());
            Assert.AreEqual(EditorPalette.Groups[idx].Types.Length, f.Types.Count);
            Assert.IsTrue(SelectFilter.OfPaletteGroup(-1).IsEmpty);
            Assert.IsTrue(SelectFilter.OfPaletteGroup(999).IsEmpty);
        }

        // ------------------------------------------------------------ Go to Group

        [Test]
        public void SelectGroup_Selects_Members_And_Returns_All_Even_Locked()
        {
            var m = Model(out var l);
            var a = Add(l, ObjectType.Block, 1f, 0, 7);
            var b = Add(l, ObjectType.Spike, 50f, 1, 7);
            Add(l, ObjectType.Block, 60f, 0, 8);
            m.SetLayerLocked(1, true);

            var members = m.SelectGroup(7);
            CollectionAssert.AreEquivalent(new[] { a, b }, members, "view căn camera theo mọi thành viên");
            CollectionAssert.AreEquivalent(new[] { a }, m.Selection, "chỉ chọn object sửa được");
        }

        [Test]
        public void SelectGroup_Additive_And_Unknown_Group()
        {
            var m = Model(out var l);
            var a = Add(l, ObjectType.Block, 1f, 0, 1);
            var b = Add(l, ObjectType.Block, 2f, 0, 2);
            m.SelectGroup(1);
            m.SelectGroup(2, additive: true);
            CollectionAssert.AreEquivalent(new[] { a, b }, m.Selection);

            Assert.IsEmpty(m.SelectGroup(99));
            Assert.IsEmpty(m.Selection, "group không có ai làm trống vùng chọn");
        }

        // ------------------------------------------------------------ Next Free Group

        [Test]
        public void AssignNextFreeGroup_Takes_Smallest_Id_Unused_By_Objects_And_Targets()
        {
            var m = Model(out var l);
            Add(l, ObjectType.Block, 1f, 0, 1, 2);
            Trig(l, ObjectType.TriggerMove, 5f, ("target", 3.0));
            Trig(l, ObjectType.TriggerRotate, 6f, ("target", 1.0), ("center", 4.0));
            var b = Add(l, ObjectType.Block, 9f);
            m.Select(new[] { b });

            Assert.AreEqual(5, m.NextFreeGroup(), "center cũng tính là đã dùng");
            Assert.AreEqual(5, m.AssignNextFreeGroup());
            CollectionAssert.AreEqual(new[] { 5 }, b.GroupIds);
            Assert.AreEqual(6, m.NextFreeGroup());

            Assert.IsTrue(m.Undo());
            Assert.IsEmpty(b.GroupIds);
        }

        [Test]
        public void AssignNextFreeGroup_Needs_Selection_And_Respects_Per_Object_Limit()
        {
            var m = Model(out var l);
            Assert.AreEqual(0, m.AssignNextFreeGroup(), "không có vùng chọn");

            var full = Add(l, ObjectType.Block, 1f, 0, Enumerable.Range(1, EditorQueries.MaxGroupsPerObject).ToArray());
            m.Select(new[] { full });
            Assert.AreEqual(0, m.AssignNextFreeGroup(), "object đã đủ group");
            Assert.AreEqual(EditorQueries.MaxGroupsPerObject, full.GroupIds.Length);
        }

        [Test]
        public void AssignNextFreeGroup_Gives_Same_Group_To_Whole_Selection()
        {
            var m = Model(out var l);
            var a = Add(l, ObjectType.Block, 1f);
            var b = Add(l, ObjectType.Spike, 2f, 0, 4);
            m.Select(new[] { a, b });
            Assert.AreEqual(1, m.AssignNextFreeGroup());
            CollectionAssert.AreEqual(new[] { 1 }, a.GroupIds);
            CollectionAssert.AreEqual(new[] { 1, 4 }, b.GroupIds);
        }

        // ------------------------------------------------------------ Đường nối trigger

        static List<EditorQueries.GroupLink> Links(LevelData l, params LevelObject[] sel)
        {
            var list = new List<EditorQueries.GroupLink>();
            EditorQueries.CollectLinks(l, sel, list);
            return list;
        }

        [Test]
        public void Links_Outgoing_Target_To_Every_Member()
        {
            var l = new LevelData();
            var a = Add(l, ObjectType.Block, 1f, 0, 3);
            var b = Add(l, ObjectType.Block, 2f, 0, 3);
            Add(l, ObjectType.Block, 3f, 0, 4);
            var t = Trig(l, ObjectType.TriggerMove, 0f, ("target", 3.0));

            var links = Links(l, t);
            Assert.AreEqual(2, links.Count);
            Assert.IsTrue(links.All(k => k.Trigger == t && k.Key == "target" && !k.Incoming));
            CollectionAssert.AreEquivalent(new[] { a, b }, links.Select(k => k.Member));
        }

        [Test]
        public void Links_Rotate_Has_Target_And_Center_And_Follow_Has_Target_And_Follow()
        {
            var l = new LevelData();
            var obj = Add(l, ObjectType.Block, 1f, 0, 1);
            var pivot = Add(l, ObjectType.DecoCircle, 2f, 0, 2);
            var leader = Add(l, ObjectType.Block, 3f, 0, 3);
            var rot = Trig(l, ObjectType.TriggerRotate, 0f, ("target", 1.0), ("center", 2.0));
            var fol = Trig(l, ObjectType.TriggerFollow, 0f, ("target", 1.0), ("follow", 3.0));

            var r = Links(l, rot);
            Assert.AreEqual(2, r.Count);
            Assert.AreSame(obj, r.Single(k => k.Key == "target").Member);
            Assert.AreSame(pivot, r.Single(k => k.Key == "center").Member);

            var f = Links(l, fol);
            Assert.AreEqual(2, f.Count);
            Assert.AreSame(leader, f.Single(k => k.Key == "follow").Member);
        }

        [Test]
        public void Links_Center_Zero_And_Missing_Group_Have_No_Link()
        {
            var l = new LevelData();
            Add(l, ObjectType.Block, 1f, 0, 1);
            var rot = Trig(l, ObjectType.TriggerRotate, 0f, ("target", 1.0), ("center", 0.0));
            var ghost = Trig(l, ObjectType.TriggerMove, 1f, ("target", 77.0));
            var color = Trig(l, ObjectType.TriggerColor, 2f);

            Assert.AreEqual(1, Links(l, rot).Count, "center = 0 là tâm riêng, chỉ còn target");
            Assert.IsEmpty(Links(l, ghost));
            Assert.IsEmpty(Links(l, color), "Color không trỏ group");
        }

        [Test]
        public void Links_Incoming_From_Unselected_Triggers()
        {
            var l = new LevelData();
            var block = Add(l, ObjectType.Block, 1f, 0, 5);
            var mover = Trig(l, ObjectType.TriggerMove, 0f, ("target", 5.0));
            var follower = Trig(l, ObjectType.TriggerFollow, 0f, ("target", 9.0), ("follow", 5.0));
            Trig(l, ObjectType.TriggerMove, 0f, ("target", 6.0));

            var links = Links(l, block);
            Assert.AreEqual(2, links.Count);
            Assert.IsTrue(links.All(k => k.Incoming && k.Member == block));
            Assert.AreEqual("target", links.Single(k => k.Trigger == mover).Key);
            Assert.AreEqual("follow", links.Single(k => k.Trigger == follower).Key);
        }

        [Test]
        public void Links_Selected_Trigger_Is_Not_Reported_Twice()
        {
            var l = new LevelData();
            var block = Add(l, ObjectType.Block, 1f, 0, 5);
            var mover = Trig(l, ObjectType.TriggerMove, 0f, ("target", 5.0));

            var links = Links(l, mover, block);
            Assert.AreEqual(1, links.Count);
            Assert.IsFalse(links[0].Incoming);
        }

        [Test]
        public void Links_Trigger_In_Its_Own_Group_Does_Not_Link_To_Itself()
        {
            var l = new LevelData();
            var t = Trig(l, ObjectType.TriggerToggle, 0f, ("target", 2.0));
            t.GroupIds = new[] { 2 };
            Assert.IsEmpty(Links(l, t));
        }

        [Test]
        public void Links_Respect_Cap_And_Append_To_List()
        {
            var l = new LevelData();
            for (int i = 0; i < 10; i++) Add(l, ObjectType.Block, i, 0, 1);
            var t = Trig(l, ObjectType.TriggerMove, 0f, ("target", 1.0));

            var list = new List<EditorQueries.GroupLink>();
            Assert.AreEqual(4, EditorQueries.CollectLinks(l, new[] { t }, list, 4));
            Assert.AreEqual(4, list.Count);
            Assert.AreEqual(10, EditorQueries.CollectLinks(l, new[] { t }, list), "ghi nối vào danh sách sẵn có");
            Assert.AreEqual(14, list.Count);
        }

        [Test]
        public void Links_Empty_Selection_Is_Empty()
        {
            var l = new LevelData();
            Trig(l, ObjectType.TriggerMove, 0f, ("target", 1.0));
            Assert.IsEmpty(Links(l));
        }
    }
}
