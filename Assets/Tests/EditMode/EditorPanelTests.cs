using System;
using System.Collections.Generic;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>
    /// E4 (FDD F19–F22, F25, F26, mục 8): Bảng Chỉnh, nhân đôi, dán có ánh xạ group, lấy mẫu cọ, chọn theo loại/phía,
    /// group, tham số có kiểu, vị trí camera, lớp, giới hạn JSON và validator hai mức. Chạy trên model thuần.
    /// </summary>
    [TestFixture]
    public class EditorPanelTests
    {
        static LevelData Level()
        {
            var l = new LevelData { Name = "t" };
            l.Objects.Add(new LevelObject(ObjectType.FinishLine, 100f, 0f));
            return l;
        }

        static LevelEditModel Model(out LevelData level)
        {
            level = Level();
            return new LevelEditModel(level);
        }

        static LevelObject Trigger(ObjectType t, float x, int target)
            => new LevelObject(t, x, 0f) { Params = new Dictionary<string, object> { ["target"] = (double)target } };

        // ------------------------------------------------------------ Bảng Chỉnh (F19)

        [Test]
        public void Nudge_Moves_Selection_And_Held_Repeat_Is_One_Undo_Step()
        {
            var m = Model(out var l);
            var b = m.Place(ObjectType.Block, 2.5f, 0.5f);
            m.Select(new[] { b });
            m.BeginStroke("Nhích");
            for (int i = 0; i < 8; i++) m.Nudge(0.25f, 0f);
            m.Nudge(0f, 5f);
            m.EndStroke();
            Assert.AreEqual(4.5f, b.X, 1e-4f);
            Assert.AreEqual(5.5f, b.Y, 1e-4f);
            Assert.IsTrue(m.Undo());
            Assert.AreEqual(2.5f, b.X, 1e-4f);
            Assert.AreEqual(0.5f, b.Y, 1e-4f);
            Assert.IsTrue(m.Undo(), "lần đặt block vẫn còn trong lịch sử");
            Assert.IsFalse(l.Objects.Contains(b));
        }

        [Test]
        public void Nudge_Clamps_To_Ground_And_FinishLine_Stays_On_Whole_X()
        {
            var m = Model(out var l);
            var b = m.Place(ObjectType.Block, 2.5f, 0.5f);
            var finish = l.Objects.First(o => o.Type == ObjectType.FinishLine);
            m.Select(new[] { b, finish });
            m.Nudge(0.25f, -5f);
            Assert.AreEqual(0f, b.Y);
            Assert.AreEqual(100f, finish.X, "cột kết thúc làm tròn x nguyên");
            Assert.AreEqual(0f, finish.Y);
        }

        [Test]
        public void Rotate_45_Turns_Blocks_But_Not_Slopes_And_SetRotation_Normalizes()
        {
            var m = Model(out _);
            var b = m.Place(ObjectType.Spike, 2.5f, 0.5f);
            var s = m.Place(ObjectType.Slope, 4.5f, 0.5f);
            m.Select(new[] { b });
            m.RotateSelection(45f);
            Assert.AreEqual(45f, b.Rot);
            m.Select(new[] { s });
            m.RotateSelection(45f);
            Assert.AreEqual(0f, s.Rot, "dốc không nhận góc 45°");
            m.SetRotation(-90f);
            Assert.AreEqual(0f, s.Rot, "dốc quy góc về lật");
            Assert.IsTrue(s.FlipY);
            m.Select(new[] { b });
            m.SetRotation(-30f);
            Assert.AreEqual(330f, b.Rot, 1e-4f);
            m.SetRotation(720f);
            Assert.AreEqual(0f, b.Rot);
            Assert.That(LevelValidator.Validate(m.Level).Where(i => i.Contains("dốc")), Is.Empty);
        }

        [Test]
        public void Scale_Only_Applies_To_Supported_Types_And_Is_Clamped()
        {
            var m = Model(out var l);
            var b = m.Place(ObjectType.Saw, 2.5f, 0.5f);
            var t = m.Place(ObjectType.TriggerMove, 3.5f, 0.5f);
            var finish = l.Objects.First(o => o.Type == ObjectType.FinishLine);
            m.Select(new[] { b, t, finish });
            m.ScaleSelection(10f);
            Assert.AreEqual(LevelEditModel.MaxScale, b.Scale);
            Assert.AreEqual(1f, t.Scale);
            Assert.AreEqual(1f, finish.Scale);
            m.SetScale(0.01f);
            Assert.AreEqual(LevelEditModel.MinScale, b.Scale);
            Assert.IsFalse(ParamSchema.SupportsScale(ObjectType.TriggerColor));
            Assert.IsTrue(ParamSchema.SupportsScale(ObjectType.OrbYellow));
            Assert.AreEqual(1f, m.Place(ObjectType.TriggerAlpha, 9.5f, 0.5f, scale: 3f).Scale, "đặt trigger bỏ qua scale của cọ");
        }

        // ------------------------------------------------------------ Nhân đôi, dán (F20, F21)

        [Test]
        public void Duplicate_Places_Copy_Right_Of_Selection_And_Selects_It()
        {
            var m = Model(out var l);
            var a = m.Place(ObjectType.Block, 2.5f, 0.5f);
            var b = m.Place(ObjectType.Block, 4.5f, 1.5f);
            m.Select(new[] { a, b });
            m.Duplicate();
            Assert.AreEqual(2, m.Selection.Count);
            CollectionAssert.AreEquivalent(new[] { 5.5f, 7.5f }, m.Selection.Select(o => o.X).ToArray());
            Assert.AreEqual(5, l.Objects.Count);
            Assert.IsTrue(m.Undo());
            Assert.AreEqual(3, l.Objects.Count, "nhân đôi là một bước hoàn tác");
        }

        [Test]
        public void Paste_Remaps_Groups_To_Smallest_Free_Ids_And_Retargets_Pasted_Triggers()
        {
            var m = Model(out var l);
            // Cụm cơ chế: trigger Move trỏ group 1, block thuộc group 1. Trigger Toggle trỏ group 7 ở ngoài cụm.
            l.Objects.Add(Trigger(ObjectType.TriggerMove, 2f, 1));
            l.Objects.Add(new LevelObject(ObjectType.Block, 3.5f, 0.5f) { GroupIds = new[] { 1 } });
            l.Objects.Add(Trigger(ObjectType.TriggerToggle, 4f, 7));
            l.Objects.Add(new LevelObject(ObjectType.Block, 40.5f, 0.5f) { GroupIds = new[] { 7, 2 } }); // dùng group 2, 7
            m.Load(l);
            m.Select(l.Objects.Where(o => o.X < 10f && o.Type != ObjectType.FinishLine));
            m.Copy();

            m.Paste(20.5f, 0.5f);
            var first = m.Selection.ToList();
            var block1 = first.Single(o => o.Type == ObjectType.Block);
            var move1 = first.Single(o => o.Type == ObjectType.TriggerMove);
            var toggle1 = first.Single(o => o.Type == ObjectType.TriggerToggle);
            CollectionAssert.AreEqual(new[] { 3 }, block1.GroupIds, "1 và 2 đã dùng, 7 dùng: ID trống nhỏ nhất là 3");
            Assert.AreEqual(3, EditorQueries.TargetOf(move1));
            Assert.AreEqual(7, EditorQueries.TargetOf(toggle1), "trigger trỏ ra ngoài cụm giữ nguyên");

            m.Copy();
            m.Paste(30.5f, 0.5f);
            var block2 = m.Selection.Single(o => o.Type == ObjectType.Block);
            Assert.AreNotEqual(block1.GroupIds[0], block2.GroupIds[0], "dán hai lần ra hai group khác nhau");
            Assert.AreEqual(block2.GroupIds[0], EditorQueries.TargetOf(m.Selection.Single(o => o.Type == ObjectType.TriggerMove)));

            // Bản gốc không bị đụng tới.
            Assert.AreEqual(1, EditorQueries.TargetOf(l.Objects.First(o => o.Type == ObjectType.TriggerMove)));
            Assert.That(LevelValidator.Validate(m.Level).Where(i => i.Contains("group")), Is.Empty);
        }

        [Test]
        public void Paste_Without_Remap_Keeps_Ids()
        {
            var m = Model(out var l);
            l.Objects.Add(new LevelObject(ObjectType.Block, 3.5f, 0.5f) { GroupIds = new[] { 4 } });
            m.Load(l);
            m.Select(new[] { l.Objects[1] });
            m.Copy();
            m.Paste(10.5f, 0.5f, remapGroups: false);
            CollectionAssert.AreEqual(new[] { 4 }, m.Selection[0].GroupIds);
        }

        [Test]
        public void Remap_Matches_Hand_Built_Result()
        {
            var pasted = new List<LevelObject>
            {
                new LevelObject(ObjectType.Block, 0f, 0f) { GroupIds = new[] { 5, 2 } },
                Trigger(ObjectType.TriggerAlpha, 1f, 5),
                Trigger(ObjectType.TriggerSpawn, 2f, 9),
            };
            var map = EditorQueries.RemapGroups(pasted, new HashSet<int> { 1, 2, 3 });
            Assert.AreEqual(4, map[2]);
            Assert.AreEqual(5, map[5]);
            CollectionAssert.AreEqual(new[] { 4, 5 }, pasted[0].GroupIds);
            Assert.AreEqual(5, EditorQueries.TargetOf(pasted[1]));
            Assert.AreEqual(9, EditorQueries.TargetOf(pasted[2]));
        }

        // ------------------------------------------------------------ Chọn, lấy mẫu (F20)

        [Test]
        public void Select_Same_Type_And_Left_Right()
        {
            var m = Model(out _);
            for (int i = 0; i < 5; i++) m.Place(ObjectType.Block, i + 0.5f, 0.5f);
            m.Place(ObjectType.Spike, 2.5f, 1.5f);
            m.Select(new[] { m.Level.Objects.First(o => o.Type == ObjectType.Spike) });
            m.SelectSameType(ObjectType.Block);
            Assert.AreEqual(1, m.Selection.Count);
            m.SelectNone();
            m.SelectSameType(ObjectType.Block);
            Assert.AreEqual(5, m.Selection.Count, "không có vùng chọn thì lấy loại của cọ");
            m.SelectSide(2.5f, right: false);
            Assert.AreEqual(4, m.Selection.Count, "x ≤ 2.5: ba block và gai");
            m.SelectSide(2.5f, right: true);
            Assert.AreEqual(5, m.Selection.Count, "x ≥ 2.5: hai block, gai và hai block còn lại... cùng cột kết thúc");
            Assert.That(m.Selection.Any(o => o.Type == ObjectType.FinishLine), Is.True);
        }

        [Test]
        public void Eyedropper_Copies_Type_Rotation_Flip_And_Scale()
        {
            var level = Level();
            level.Objects.Add(new LevelObject(ObjectType.Spike, 3.5f, 0.5f, 90f) { FlipX = true, Scale = 2f });
            var t = new EditorToolController(new LevelEditModel(level));
            t.PointerMove(3.4f, 0.6f);
            Assert.IsTrue(t.Key(EditorKey.Eyedropper));
            Assert.AreEqual(ObjectType.Spike, t.Brush);
            Assert.AreEqual(90f, t.BrushRot);
            Assert.IsTrue(t.BrushFlipX);
            Assert.AreEqual(2f, t.BrushScale);
            Assert.AreEqual(EditorTool.Place, t.Tool);

            // Nút Lấy mẫu: lần bấm kế tiếp lấy mẫu, không đặt object.
            t.Brush = ObjectType.Block;
            t.PickArmed = true;
            t.PointerDown(EditorButton.Left, 3.5f, 0.5f);
            t.PointerUp(EditorButton.Left, 3.5f, 0.5f);
            Assert.AreEqual(ObjectType.Spike, t.Brush);
            Assert.AreEqual(2, level.Objects.Count);
        }

        [Test]
        public void Clicking_Selected_Object_Again_Selects_The_One_Below()
        {
            var level = Level();
            var bottom = new LevelObject(ObjectType.Block, 3.5f, 0.5f);
            var top = new LevelObject(ObjectType.Spike, 3.5f, 0.5f);
            level.Objects.Add(bottom);
            level.Objects.Add(top);
            var t = new EditorToolController(new LevelEditModel(level)) { Tool = EditorTool.Select };
            void Click() { t.PointerMove(3.5f, 0.5f); t.PointerDown(EditorButton.Left, 3.5f, 0.5f); t.PointerUp(EditorButton.Left, 3.5f, 0.5f); }
            Click();
            Assert.AreSame(top, t.Model.Selection.Single());
            Click();
            Assert.AreSame(bottom, t.Model.Selection.Single());
            Click();
            Assert.AreSame(top, t.Model.Selection.Single());
        }

        [Test]
        public void Alt_Nudge_Keys_Use_Nudge_Step()
        {
            var level = Level();
            var b = new LevelObject(ObjectType.Block, 3.5f, 0.5f);
            level.Objects.Add(b);
            var t = new EditorToolController(new LevelEditModel(level));
            t.Model.Select(new[] { b });
            Assert.AreEqual(1f, t.NudgeStep);
            t.Key(EditorKey.CycleNudge);
            Assert.AreEqual(5f, t.NudgeStep);
            t.Key(EditorKey.NudgeRight);
            Assert.AreEqual(8.5f, b.X);
            t.Key(EditorKey.CycleNudge);
            t.Key(EditorKey.NudgeUp);
            Assert.AreEqual(0.75f, b.Y);
            t.Model.SelectNone();
            Assert.IsFalse(t.Key(EditorKey.NudgeLeft));
        }

        // ------------------------------------------------------------ Group, tham số (F9, F10)

        [Test]
        public void Groups_Are_Cleaned_Sorted_And_Undoable()
        {
            var m = Model(out _);
            var a = m.Place(ObjectType.Block, 1.5f, 0.5f);
            var b = m.Place(ObjectType.Block, 2.5f, 0.5f);
            m.Select(new[] { a, b });
            m.SetGroups(new[] { 5, 3, 3, 0, 10000, -1 });
            CollectionAssert.AreEqual(new[] { 3, 5 }, a.GroupIds);
            m.AddGroup(1);
            CollectionAssert.AreEqual(new[] { 1, 3, 5 }, b.GroupIds);
            m.RemoveGroup(3);
            CollectionAssert.AreEqual(new[] { 1, 5 }, a.GroupIds);
            Assert.AreEqual(2, m.NextFreeGroup());
            m.Undo();
            CollectionAssert.AreEqual(new[] { 1, 3, 5 }, a.GroupIds);
            for (int g = 10; g < 30; g++) m.AddGroup(g);
            Assert.AreEqual(EditorQueries.MaxGroupsPerObject, a.GroupIds.Length);
        }

        [Test]
        public void SetParam_Only_Touches_Objects_Declaring_The_Key()
        {
            var m = Model(out _);
            var move = m.Place(ObjectType.TriggerMove, 1f, 0.5f);
            var block = m.Place(ObjectType.Block, 2.5f, 0.5f);
            m.Select(new[] { move, block });
            m.SetParam("duration", 2.0);
            Assert.AreEqual(2f, move.GetFloat("duration", 0f));
            Assert.IsFalse(block.HasParam("duration"));
            m.SetParam("hidden", true);
            Assert.IsTrue(block.GetBool("hidden", false));
            Assert.IsFalse(move.HasParam("hidden"), "trigger không có tham số hidden");
            m.ClearParam("hidden");
            Assert.IsFalse(block.HasParam("hidden"));
            m.Undo();
            Assert.IsTrue(block.GetBool("hidden", false));
        }

        // ------------------------------------------------------------ Camera, khối editor (F22, 14.4, 14.5)

        [Test]
        public void Bookmarks_StartPos_Guidelines_And_Layers_Round_Trip_Through_Json()
        {
            var m = Model(out var l);
            m.SetBookmark(3, 42.5f, 6f, 24f);
            Assert.IsTrue(m.Dirty);
            Assert.IsFalse(m.History.CanUndo, "lưu vị trí camera không đi qua hoàn tác");
            m.SetMeta("startPos", d => { d.Editor.HasStartPos = true; d.Editor.StartPosX = 30f; });
            m.SetMeta("guides", d => d.Editor.Guidelines.AddRange(new[] { 0.5f, 1.25f }));
            var b = m.Place(ObjectType.Block, 1.5f, 0.5f);
            m.Select(new[] { b });
            m.SetLayer(4);

            var back = LevelSerializer.FromJson(LevelSerializer.ToJson(l));
            Assert.IsTrue(back.Editor.HasBookmark(3));
            Assert.IsFalse(back.Editor.HasBookmark(0));
            Assert.AreEqual(42.5f, back.Editor.Bookmarks[9], 1e-3f);
            Assert.AreEqual(24f, back.Editor.Bookmarks[11], 1e-3f);
            Assert.IsTrue(back.Editor.HasStartPos);
            Assert.AreEqual(30f, back.Editor.StartPosX);
            CollectionAssert.AreEqual(new[] { 0.5f, 1.25f }, back.Editor.Guidelines);
            Assert.AreEqual(4, back.Objects.Single(o => o.Type == ObjectType.Block).Layer);

            // Hoàn tác thông tin level không đụng vị trí camera.
            m.Undo(); m.Undo(); m.Undo(); m.Undo();
            Assert.IsFalse(l.Editor.HasStartPos);
            Assert.That(l.Editor.Guidelines, Is.Empty);
            Assert.IsTrue(l.Editor.HasBookmark(3));
        }

        [Test]
        public void Empty_Editor_Block_Is_Not_Written()
        {
            var json = LevelSerializer.ToJson(Level());
            Assert.That(json, Does.Not.Contain("\"editor\""));
            Assert.That(json, Does.Not.Contain("layer"));
        }

        // ------------------------------------------------------------ Lớp (F25)

        [Test]
        public void Locked_And_Other_Layers_Are_Not_Editable()
        {
            var m = Model(out var l);
            var a = m.Place(ObjectType.Block, 1.5f, 0.5f);
            m.SetCurrentLayer(2);
            var b = m.Place(ObjectType.Block, 1.5f, 1.5f);
            Assert.AreEqual(2, b.Layer);
            m.SelectAll();
            Assert.AreSame(b, m.Selection.Single(), "chỉ chọn trong lớp đang sửa");
            Assert.IsFalse(m.EraseAt(1.5f, 0.5f), "object lớp khác không xóa được");
            m.SetCurrentLayer(-1);
            m.SetLayerLocked(0, true);
            m.SelectAll();
            CollectionAssert.DoesNotContain(m.Selection, a);
            m.SetLayerHidden(2, true);
            m.SelectAll();
            Assert.That(m.Selection, Is.Empty, "lớp 0 khóa, lớp 2 ẩn (cột kết thúc ở lớp 0)");
            Assert.AreEqual(3, l.Objects.Count);
        }

        // ------------------------------------------------------------ Lịch sử (F26)

        [Test]
        public void Undo_Limit_Is_Configurable_And_Clamped()
        {
            var m = Model(out _);
            m.History.Limit = 10;
            Assert.AreEqual(EditHistory.MinLimit, m.History.Limit);
            m.History.Limit = 5000;
            Assert.AreEqual(EditHistory.MaxLimit, m.History.Limit);
            m.History.Limit = 60;
            for (int i = 0; i < 80; i++) m.Place(ObjectType.Block, i + 0.5f, 0.5f);
            Assert.AreEqual(60, m.History.UndoCount);
        }

        [Test]
        public void Random_E4_Operations_Then_Undo_All_Restores_Original_Json()
        {
            var rng = new Random(7);
            var m = Model(out var l);
            for (int i = 0; i < 20; i++) m.Place(ObjectType.Block, i + 0.5f, 0.5f + i % 3);
            m.History.Clear();
            string original = LevelSerializer.ToJson(l);
            m.History.Limit = EditHistory.MaxLimit;
            int ops = 0;
            for (int step = 0; step < 150; step++)
            {
                var objs = l.Objects.Where(o => o.Type != ObjectType.FinishLine).ToList();
                if (objs.Count == 0) break;
                m.Select(objs.OrderBy(_ => rng.Next()).Take(rng.Next(1, 4)));
                int before = m.History.UndoCount;
                switch (rng.Next(9))
                {
                    case 0: m.Nudge(0.25f * rng.Next(-4, 5), rng.Next(0, 3)); break;
                    case 1: m.RotateSelection(rng.Next(2) == 0 ? 45f : -90f); break;
                    case 2: m.ScaleSelection(rng.Next(2) == 0 ? 2f : 0.5f); break;
                    case 3: m.Duplicate(); break;
                    case 4: m.Copy(); m.Paste(rng.Next(0, 200) + 0.5f, 0.5f); break;
                    case 5: m.SetGroups(new[] { rng.Next(1, 5) }); break;
                    case 6: m.SetParam("hidden", rng.Next(2) == 0); break;
                    case 7: m.FlipSelectionX(); break;
                    case 8: m.DeleteSelection(); break;
                }
                ops += m.History.UndoCount - before;
            }
            while (m.Undo()) { }
            Assert.AreEqual(original, LevelSerializer.ToJson(l));
            Assert.Greater(ops, 50);
        }

        // ------------------------------------------------------------ JSON độc, validator hai mức (mục 8)

        [Test]
        public void MiniJson_Rejects_Infinity_Deep_Nesting_And_Huge_Strings()
        {
            Assert.Throws<FormatException>(() => MiniJson.Parse("[1e999]"));
            Assert.Throws<FormatException>(() => MiniJson.Parse(new string('[', 200) + new string(']', 200)));
            Assert.Throws<FormatException>(() => MiniJson.Parse("\"" + new string('a', MiniJson.MaxStringLength + 10) + "\""));
            Assert.DoesNotThrow(() => MiniJson.Parse(new string('[', 30) + new string(']', 30)));
            Assert.Throws<FormatException>(() => LevelSerializer.FromJson(@"{""objects"": [{""id"": 1, ""x"": 1e999, ""y"": 0}]}"));
        }

        [Test]
        public void Serializer_Clamps_Wild_Numbers()
        {
            var l = LevelSerializer.FromJson(@"{""objects"": [{""id"": 1, ""x"": 1e30, ""y"": -1e30, ""rot"": 1170, ""scale"": 1e9, ""layer"": 5000}]}");
            var o = l.Objects[0];
            Assert.AreEqual((float)LevelSerializer.SaneCoord, o.X);
            Assert.AreEqual((float)-LevelSerializer.SaneCoord, o.Y);
            Assert.AreEqual(90f, o.Rot);
            Assert.AreEqual(LevelSerializer.MaxScale, o.Scale);
            Assert.AreEqual(LevelSerializer.MaxLayer, o.Layer);
            Assert.That(LevelValidator.Check(l).Any(i => i.Severity == IssueSeverity.Error && i.ObjectIndex == 0), Is.True);
        }

        [Test]
        public void Validator_Splits_Errors_And_Warnings_With_Object_Index()
        {
            var l = new LevelData { Name = "x" };
            l.Objects.Add(new LevelObject(ObjectType.Block, 1.5f, 0.5f));
            l.Objects.Add(new LevelObject(ObjectType.Block, 1.5f, 0.5f));
            var issues = LevelValidator.Check(l);
            var dup = issues.Single(i => i.Message.Contains("trùng"));
            Assert.AreEqual(IssueSeverity.Warning, dup.Severity);
            Assert.AreEqual(1, dup.ObjectIndex);
            var finish = issues.Single(i => i.Message.Contains("FinishLine"));
            Assert.AreEqual(IssueSeverity.Error, finish.Severity);
            Assert.AreEqual(-1, finish.ObjectIndex);
            Assert.AreEqual(1, LevelValidator.CountErrors(issues));
        }

        [Test]
        public void Validator_Applies_User_Limits()
        {
            var l = Level();
            l.Objects[0].X = 6000f;
            for (int i = 0; i < 12; i++) l.Objects.Add(new LevelObject(ObjectType.TriggerPulse, i, 0f));
            Assert.That(LevelValidator.Check(l).Where(i => i.Severity == IssueSeverity.Error), Is.Empty, "không có giới hạn người dùng thì 6000 vẫn hợp lệ");
            Assert.That(LevelValidator.Check(l, LevelLimits.User).Where(i => i.Severity == IssueSeverity.Error), Is.Empty, "giới hạn mặc định không chặn số trigger, độ dài 6000 vẫn được");
            var limits = new LevelLimits { MaxObjects = 10, MaxTriggers = 5, MaxLength = 5000f };
            var issues = LevelValidator.Check(l, limits);
            Assert.That(issues.Any(i => i.Message.Contains("tối đa 10")), Is.True);
            Assert.That(issues.Any(i => i.Message.Contains("12 trigger")), Is.True);
            Assert.That(issues.Any(i => i.ObjectIndex == 0 && i.Message.Contains("ngoài 0..5000")), Is.True);
        }

        [Test]
        public void Validator_Finds_Spawn_Cycles()
        {
            var l = Level();
            // A (group 1) gọi group 2; B (group 2) gọi group 1.
            var a = Trigger(ObjectType.TriggerSpawn, 2f, 2); a.GroupIds = new[] { 1 };
            var b = Trigger(ObjectType.TriggerSpawn, 3f, 1); b.GroupIds = new[] { 2 };
            l.Objects.Add(a);
            l.Objects.Add(b);
            int cycle = LevelValidator.FindSpawnCycle(l);
            Assert.That(cycle == 1 || cycle == 2, Is.True, "vòng gồm A hoặc B");
            Assert.That(LevelValidator.Check(l).Any(i => i.Severity == IssueSeverity.Error && i.Message.Contains("vòng Spawn")), Is.True);
            b.Params["target"] = 3.0;
            l.Objects.Add(new LevelObject(ObjectType.Block, 5.5f, 0.5f) { GroupIds = new[] { 3 } });
            Assert.AreEqual(-1, LevelValidator.FindSpawnCycle(l));
            // Tự gọi chính mình.
            var self = Trigger(ObjectType.TriggerSpawn, 4f, 9); self.GroupIds = new[] { 9 };
            l.Objects.Add(self);
            Assert.AreEqual(l.Objects.IndexOf(self), LevelValidator.FindSpawnCycle(l));
        }

        // ------------------------------------------------------------ Palette (F3)

        [Test]
        public void Palette_Search_Ignores_Accents_And_Every_Type_Has_A_Name()
        {
            var portals = EditorPalette.Search("cong");
            CollectionAssert.Contains(portals, ObjectType.PortalShip);
            CollectionAssert.DoesNotContain(portals, ObjectType.Block);
            Assert.That(EditorPalette.Search("ORB DEN"), Is.EqualTo(new[] { ObjectType.OrbBlack }));
            Assert.That(EditorPalette.Search("trigger").Count, Is.EqualTo(42), "17 trigger cũ + Camera Offset/Static/Follow, End, Hide, Trail, Reverse, Teleport + Player Control, Gravity, Time Warp, Follow Player Y + Item Edit/Compare/Persistent, Reset Group + Time, Time Event, Time Control, Sequence, Advanced Random + Area Move, Area Rotate, Advanced Follow, Keyframe");
            Assert.That(EditorPalette.Search("  ").Count, Is.EqualTo(EditorPalette.All.Count));
            foreach (var t in EditorPalette.All)
            {
                Assert.AreNotEqual(t.ToString(), EditorPalette.DisplayName(t), t.ToString());
                Assert.GreaterOrEqual(EditorPalette.GroupOf(t), 0);
            }
        }
    }
}
