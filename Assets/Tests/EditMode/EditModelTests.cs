using System;
using System.Collections.Generic;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    [TestFixture]
    public class EditModelTests
    {
        static LevelEditModel NewModel() => new LevelEditModel(LevelEditModel.NewLevel());

        [Test]
        public void Place_Then_Undo_Redo_RoundTrips()
        {
            var m = NewModel();
            string empty = LevelSerializer.ToJson(m.Level);
            var o = m.Place(ObjectType.Block, 5.5f, 0.5f);
            Assert.NotNull(o);
            Assert.AreEqual(2, m.Level.Objects.Count);
            string placed = LevelSerializer.ToJson(m.Level);
            Assert.IsTrue(m.Undo());
            Assert.AreEqual(empty, LevelSerializer.ToJson(m.Level));
            Assert.IsTrue(m.Redo());
            Assert.AreEqual(placed, LevelSerializer.ToJson(m.Level));
        }

        [Test]
        public void Place_Duplicate_Is_Ignored()
        {
            var m = NewModel();
            Assert.NotNull(m.Place(ObjectType.Spike, 3.5f, 0.5f));
            Assert.IsNull(m.Place(ObjectType.Spike, 3.5f, 0.5f));
            Assert.AreEqual(2, m.Level.Objects.Count);
        }

        [Test]
        public void Place_FinishLine_Replaces_Existing_And_Undoes()
        {
            var m = NewModel();
            m.Place(ObjectType.FinishLine, 50.4f, 7f);
            var finishes = m.Level.Objects.FindAll(o => o.Type == ObjectType.FinishLine);
            Assert.AreEqual(1, finishes.Count);
            Assert.AreEqual(50f, finishes[0].X);
            Assert.AreEqual(0f, finishes[0].Y);
            m.Undo();
            finishes = m.Level.Objects.FindAll(o => o.Type == ObjectType.FinishLine);
            Assert.AreEqual(1, finishes.Count);
            Assert.AreEqual(100f, finishes[0].X);
        }

        [Test]
        public void Place_Trigger_Gets_Default_Params()
        {
            var m = NewModel();
            var t = m.Place(ObjectType.TriggerMove, 10.5f, 0.5f);
            Assert.AreEqual(1d, t.Params["target"]);
            Assert.AreEqual(2d, t.Params["dy"]);
            Assert.AreEqual("inOut", t.Params["easing"]);
            Assert.IsNull(m.Place(ObjectType.Block, 1.5f, 0.5f).Params);
        }

        [Test]
        public void Erase_Removes_Topmost_And_Undo_Restores_Order()
        {
            var m = NewModel();
            m.Place(ObjectType.Block, 4.5f, 0.5f);
            m.Place(ObjectType.Spike, 4.5f, 0.5f);
            string before = LevelSerializer.ToJson(m.Level);
            Assert.IsTrue(m.EraseAt(4.5f, 0.5f));
            Assert.AreEqual(ObjectType.Block, m.Level.Objects[m.Level.Objects.Count - 1].Type);
            m.Undo();
            Assert.AreEqual(before, LevelSerializer.ToJson(m.Level));
            Assert.IsFalse(m.EraseAt(40.5f, 3.5f));
        }

        [Test]
        public void Drag_Is_One_Undo_Step_And_Cancel_Restores()
        {
            var m = NewModel();
            var a = m.Place(ObjectType.Block, 2.5f, 0.5f);
            var b = m.Place(ObjectType.Block, 3.5f, 0.5f);
            m.SelectRect(2f, 0f, 4f, 1f);
            Assert.AreEqual(2, m.Selection.Count);
            string before = LevelSerializer.ToJson(m.Level);
            int steps = m.History.UndoCount;

            m.BeginDrag();
            m.UpdateDrag(3.2f, 1.1f, 1f);
            m.UpdateDrag(5.1f, 2f, 1f);
            m.EndDrag();
            Assert.AreEqual(7.5f, a.X);
            Assert.AreEqual(2.5f, a.Y);
            Assert.AreEqual(8.5f, b.X);
            Assert.AreEqual(steps + 1, m.History.UndoCount);
            m.Undo();
            Assert.AreEqual(before, LevelSerializer.ToJson(m.Level));

            m.BeginDrag();
            m.UpdateDrag(4f, 4f, 1f);
            m.CancelDrag();
            Assert.AreEqual(before, LevelSerializer.ToJson(m.Level));
            Assert.AreEqual(steps, m.History.UndoCount);
        }

        [Test]
        public void Stroke_Groups_Places_And_Erases_Into_One_Undo_Step()
        {
            var m = NewModel();
            string before = LevelSerializer.ToJson(m.Level);
            m.BeginStroke();
            for (int i = 0; i < 10; i++) m.Place(ObjectType.Block, i + 0.5f, 0.5f);
            m.EraseAt(3.5f, 0.5f);
            Assert.IsFalse(m.Undo());
            m.EndStroke();
            Assert.AreEqual(1, m.History.UndoCount);
            Assert.AreEqual(1 + 9, m.Level.Objects.Count);
            Assert.IsTrue(m.Undo());
            Assert.AreEqual(before, LevelSerializer.ToJson(m.Level));
            int steps = m.History.UndoCount;
            m.BeginStroke();
            m.EndStroke();
            Assert.AreEqual(steps, m.History.UndoCount);
        }

        [Test]
        public void Drag_Without_Movement_Records_Nothing()
        {
            var m = NewModel();
            m.Place(ObjectType.Block, 2.5f, 0.5f);
            m.SelectAt(2.5f, 0.5f);
            int steps = m.History.UndoCount;
            m.BeginDrag();
            m.UpdateDrag(0.2f, 0.1f, 1f);
            m.EndDrag();
            Assert.AreEqual(steps, m.History.UndoCount);
        }

        [Test]
        public void Selection_Survives_Undo_Redo_And_Is_Pruned()
        {
            var m = NewModel();
            var o = m.Place(ObjectType.Block, 2.5f, 0.5f);
            m.SelectAt(2.5f, 0.5f);
            m.RotateSelection(90f);
            Assert.AreEqual(90f, o.Rot);
            m.Undo();
            Assert.AreEqual(0f, o.Rot);
            Assert.AreSame(o, m.Selection[0]);
            m.Undo();
            Assert.AreEqual(0, m.Selection.Count);
        }

        [Test]
        public void Rotate_And_Flip_Selection()
        {
            var m = NewModel();
            var o = m.Place(ObjectType.Spike, 2.5f, 0.5f);
            m.SelectAt(2.5f, 0.5f);
            m.RotateSelection(-90f);
            m.FlipSelectionX();
            m.FlipSelectionY();
            Assert.AreEqual(270f, o.Rot);
            Assert.IsTrue(o.FlipX);
            Assert.IsTrue(o.FlipY);
        }

        [Test]
        public void Copy_Paste_Skips_FinishLine_And_Selects_Pasted()
        {
            var m = NewModel();
            m.Place(ObjectType.Block, 2.5f, 0.5f);
            m.Place(ObjectType.Spike, 3.5f, 1.5f);
            m.SelectAll();
            m.Copy();
            int before = m.Level.Objects.Count;
            m.Paste(10.5f, 0.5f);
            Assert.AreEqual(before + 2, m.Level.Objects.Count);
            Assert.AreEqual(2, m.Selection.Count);
            Assert.AreEqual(10.5f, m.Selection[0].X);
            Assert.AreEqual(11.5f, m.Selection[1].X);
            Assert.AreEqual(1.5f, m.Selection[1].Y);
            Assert.AreEqual(1, m.Level.Objects.FindAll(o => o.Type == ObjectType.FinishLine).Count);
            m.Undo();
            Assert.AreEqual(before, m.Level.Objects.Count);
        }

        [Test]
        public void Cut_Removes_And_Paste_Brings_Back()
        {
            var m = NewModel();
            m.Place(ObjectType.Block, 2.5f, 0.5f);
            m.SelectAt(2.5f, 0.5f);
            m.Cut();
            Assert.AreEqual(1, m.Level.Objects.Count);
            m.Paste(6.5f, 0.5f);
            Assert.AreEqual(2, m.Level.Objects.Count);
            Assert.AreEqual(6.5f, m.Level.Objects[1].X);
        }

        [Test]
        public void SetMeta_Coalesces_Same_Key_And_Undoes_To_Original()
        {
            var m = NewModel();
            string original = m.Level.Name;
            m.SetMeta("name", l => l.Name = "A");
            m.SetMeta("name", l => l.Name = "AB");
            m.SetMeta("name", l => l.Name = "ABC");
            Assert.AreEqual(1, m.History.UndoCount);
            m.SetMeta("bpm", l => l.Bpm = 150f);
            Assert.AreEqual(2, m.History.UndoCount);
            m.Undo();
            Assert.AreEqual("ABC", m.Level.Name);
            m.Undo();
            Assert.AreEqual(original, m.Level.Name);
            m.Redo();
            Assert.AreEqual("ABC", m.Level.Name);
        }

        [Test]
        public void SetMeta_Does_Not_Merge_Across_Redo()
        {
            var m = NewModel();
            m.SetMeta("name", l => l.Name = "A");
            m.Place(ObjectType.Block, 2.5f, 0.5f);
            m.Undo();
            m.SetMeta("name", l => l.Name = "B");
            m.Undo();
            Assert.AreEqual("A", m.Level.Name);
        }

        [Test]
        public void Dirty_Tracks_Edits_And_MarkSaved()
        {
            var m = NewModel();
            Assert.IsFalse(m.Dirty);
            m.Place(ObjectType.Block, 2.5f, 0.5f);
            Assert.IsTrue(m.Dirty);
            m.MarkSaved();
            Assert.IsFalse(m.Dirty);
            m.Undo();
            Assert.IsTrue(m.Dirty);
        }

        [Test]
        public void Revision_Increases_On_Every_Change()
        {
            var m = NewModel();
            int r = m.Revision;
            m.Place(ObjectType.Block, 2.5f, 0.5f);
            Assert.Greater(m.Revision, r);
            r = m.Revision;
            m.Undo();
            Assert.Greater(m.Revision, r);
        }

        [Test]
        public void History_Is_Limited_By_Command_Count()
        {
            var m = NewModel();
            for (int i = 0; i < EditHistory.MaxCommands + 50; i++) m.Place(ObjectType.Block, i + 0.5f, 0.5f);
            Assert.AreEqual(EditHistory.MaxCommands, m.History.UndoCount);
            int undone = 0;
            while (m.Undo()) undone++;
            Assert.AreEqual(EditHistory.MaxCommands, undone);
            Assert.AreEqual(1 + 50, m.Level.Objects.Count);
        }

        [Test]
        public void Random_Operations_Then_Undo_All_Gives_Identical_Json()
        {
            for (int seed = 0; seed < 20; seed++)
            {
                var m = NewModel();
                string start = LevelSerializer.ToJson(m.Level);
                var rng = new Random(seed);
                var types = new[] { ObjectType.Block, ObjectType.Spike, ObjectType.TriggerMove, ObjectType.TriggerColor, ObjectType.OrbYellow };
                int ops = 0;
                for (int i = 0; i < 80; i++)
                {
                    float x = rng.Next(1, 30) + 0.5f, y = rng.Next(0, 6) + 0.5f;
                    switch (rng.Next(9))
                    {
                        case 0: case 1: case 2:
                            if (m.Place(types[rng.Next(types.Length)], x, y, rng.Next(4) * 90f) != null) ops++;
                            break;
                        case 3:
                            if (m.EraseAt(x, y)) ops++;
                            break;
                        case 4:
                            m.SelectRect(x - 3, 0, x + 3, 8, rng.Next(2) == 0);
                            break;
                        case 5:
                            if (m.Selection.Count > 0) { m.RotateSelection(90f); ops++; }
                            break;
                        case 6:
                            if (m.Selection.Count > 0)
                            {
                                m.BeginDrag();
                                m.UpdateDrag(rng.Next(-3, 4), rng.Next(-2, 3), 1f);
                                m.EndDrag();
                            }
                            break;
                        case 7:
                            if (m.Selection.Count > 0) m.DeleteSelection();
                            break;
                        case 8:
                            m.SetMeta("name" + rng.Next(2), l => l.Name = "n" + rng.Next(100));
                            break;
                    }
                }
                while (m.Undo()) { }
                Assert.AreEqual(start, LevelSerializer.ToJson(m.Level), "seed " + seed);
            }
        }

        [Test]
        public void ParamSchema_Defaults_Match_Legacy_Strings()
        {
            Assert.AreEqual("duration=0.5; dx=0; dy=2; easing=inOut; target=1", ParamSchema.Format(ParamSchema.Defaults(ObjectType.TriggerMove)));
            Assert.AreEqual("on=false; target=1", ParamSchema.Format(ParamSchema.Defaults(ObjectType.TriggerToggle)));
            Assert.AreEqual("delay=0.5; target=2", ParamSchema.Format(ParamSchema.Defaults(ObjectType.TriggerSpawn)));
            Assert.AreEqual("channel=bg; color=#FF3366; duration=0.5", ParamSchema.Format(ParamSchema.Defaults(ObjectType.TriggerColor)));
            Assert.AreEqual("duration=0.5; opacity=0.3; target=1", ParamSchema.Format(ParamSchema.Defaults(ObjectType.TriggerAlpha)));
            Assert.AreEqual("channel=bg; color=#FFFFFF; fadeIn=0.05; fadeOut=0.3; hold=0.05", ParamSchema.Format(ParamSchema.Defaults(ObjectType.TriggerPulse)));
            Assert.AreEqual("duration=1; offsetY=0; zoom=1.3", ParamSchema.Format(ParamSchema.Defaults(ObjectType.TriggerCamera)));
            Assert.IsNull(ParamSchema.Defaults(ObjectType.Block));
            Assert.IsNull(ParamSchema.Defaults(ObjectType.FinishLine));
        }

        [Test]
        public void ParamSchema_Parse_Format_RoundTrip_And_Rejects_NonFinite()
        {
            var d = ParamSchema.Parse("target=3; on=true; color=#00FF00; dx=-1.5");
            Assert.AreEqual(3d, d["target"]);
            Assert.AreEqual(true, d["on"]);
            Assert.AreEqual("#00FF00", d["color"]);
            Assert.AreEqual(-1.5d, d["dx"]);
            Assert.AreEqual("color=#00FF00; dx=-1.5; on=true; target=3", ParamSchema.Format(d));
            var bad = ParamSchema.Parse("dx=NaN; dy=Infinity");
            Assert.IsInstanceOf<string>(bad["dx"]);
            Assert.IsInstanceOf<string>(bad["dy"]);
            Assert.IsNull(ParamSchema.Parse("   "));
        }

        [Test]
        public void ParamSchema_Validate_Reports_Errors()
        {
            var defs = ParamSchema.For(ObjectType.TriggerMove);
            var target = System.Linq.Enumerable.First(defs, p => p.Key == "target");
            Assert.IsNull(ParamSchema.Validate(target, 5d));
            Assert.IsNotNull(ParamSchema.Validate(target, 0d));
            Assert.IsNotNull(ParamSchema.Validate(target, 10000d));
            Assert.IsNotNull(ParamSchema.Validate(target, 1.5d));
            Assert.IsNotNull(ParamSchema.Validate(target, "x"));
            var easing = System.Linq.Enumerable.First(defs, p => p.Key == "easing");
            Assert.IsNull(ParamSchema.Validate(easing, "linear"));
            Assert.IsNotNull(ParamSchema.Validate(easing, "bounce"));
            var color = System.Linq.Enumerable.First(ParamSchema.For(ObjectType.TriggerColor), p => p.Key == "color");
            Assert.IsNull(ParamSchema.Validate(color, "#A0B0C0"));
            Assert.IsNotNull(ParamSchema.Validate(color, "red"));
        }

        [Test]
        public void Snap_And_HitTest()
        {
            EditorQueries.Snap(3.7f, -2f, 1f, out float x, out float y);
            Assert.AreEqual(3.5f, x);
            Assert.AreEqual(0.5f, y);
            EditorQueries.Snap(3.37f, 1.3f, 0.5f, out x, out y);
            Assert.AreEqual(3.5f, x);
            Assert.AreEqual(1.5f, y);
            EditorQueries.Snap(3.37f, -1f, 0.25f, out x, out y);
            Assert.AreEqual(3.25f, x);
            Assert.AreEqual(0f, y);

            var l = LevelEditModel.NewLevel();
            var a = new LevelObject(ObjectType.Block, 5.5f, 0.5f);
            var b = new LevelObject(ObjectType.Spike, 5.5f, 0.5f);
            l.Objects.Add(a);
            l.Objects.Add(b);
            Assert.AreSame(b, EditorQueries.HitTest(l, 5.6f, 0.4f));
            Assert.IsNull(EditorQueries.HitTest(l, 7.5f, 0.5f));
            Assert.AreEqual(ObjectType.FinishLine, EditorQueries.HitTest(l, 100.2f, 9f).Type);
        }
    }
}
