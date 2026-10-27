using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Công cụ và camera của editor trong game (FDD E3), chạy trên model thuần.</summary>
    [TestFixture]
    public class EditorToolTests
    {
        static EditorToolController NewTools()
        {
            var level = new LevelData { Name = "t" };
            level.Objects.Add(new LevelObject(ObjectType.FinishLine, 100f, 0f));
            return new EditorToolController(new LevelEditModel(level));
        }

        static int Count(EditorToolController t, ObjectType type) => t.Model.Level.Objects.Count(o => o.Type == type);

        static void Click(EditorToolController t, float x, float y, EditorButton b = EditorButton.Left, EditorMods m = EditorMods.None)
        {
            t.PointerMove(x, y);
            t.PointerDown(b, x, y, m);
            t.PointerUp(b, x, y);
        }

        [Test]
        public void Click_Places_Snapped_Block_And_One_Undo_Removes_It()
        {
            var t = NewTools();
            Click(t, 3.2f, 0.9f);
            var placed = t.Model.Level.Objects.Single(o => o.Type == ObjectType.Block);
            Assert.AreEqual(3.5f, placed.X);
            Assert.AreEqual(0.5f, placed.Y);
            Assert.IsTrue(t.Model.Undo());
            Assert.AreEqual(0, Count(t, ObjectType.Block));
        }

        [Test]
        public void Drag_Paint_Fills_Every_Cell_Even_When_Moving_Fast_And_Is_One_Undo_Step()
        {
            var t = NewTools();
            t.PointerDown(EditorButton.Left, 0.5f, 0.5f);
            t.PointerMove(9.5f, 0.5f); // một frame nhảy 9 ô
            t.PointerUp(EditorButton.Left, 9.5f, 0.5f);
            Assert.AreEqual(10, Count(t, ObjectType.Block));
            Assert.AreEqual(1, t.Model.History.UndoCount);
            t.Model.Undo();
            Assert.AreEqual(0, Count(t, ObjectType.Block));
        }

        [Test]
        public void Right_Button_And_Shift_Left_Erase_In_Place_Tool()
        {
            var t = NewTools();
            Click(t, 1.5f, 0.5f);
            Click(t, 2.5f, 0.5f);
            Click(t, 1.5f, 0.5f, EditorButton.Right);
            Assert.AreEqual(1, Count(t, ObjectType.Block));
            Click(t, 2.5f, 0.5f, EditorButton.Left, EditorMods.Shift);
            Assert.AreEqual(0, Count(t, ObjectType.Block));
        }

        [Test]
        public void Erase_Tool_Removes_Under_Cursor()
        {
            var t = NewTools();
            Click(t, 4.5f, 0.5f);
            t.Tool = EditorTool.Erase;
            Click(t, 4.4f, 0.6f);
            Assert.AreEqual(0, Count(t, ObjectType.Block));
        }

        [Test]
        public void Placement_Respects_User_Length_Limit()
        {
            var t = NewTools();
            Click(t, EditorToolController.MaxUserLength + 20f, 0.5f);
            Click(t, -3f, 0.5f);
            Click(t, -0.2f, 0.5f);
            Assert.AreEqual(0, Count(t, ObjectType.Block), "Ngoài [0, giới hạn] thì không đặt, không kẹp về mép");
            Click(t, EditorToolController.MaxUserLength - 0.6f, 0.5f);
            Assert.AreEqual(1, Count(t, ObjectType.Block));
        }

        [Test]
        public void Select_Click_Then_Drag_Moves_With_Snap_As_One_Undo_Step()
        {
            var t = NewTools();
            Click(t, 2.5f, 0.5f);
            t.Tool = EditorTool.Select;
            t.PointerMove(2.5f, 0.5f);
            t.PointerDown(EditorButton.Left, 2.5f, 0.5f);
            t.PointerMove(4.0f, 1.2f);
            t.PointerMove(5.6f, 2.4f);
            t.PointerUp(EditorButton.Left, 5.6f, 2.4f);
            var o = t.Model.Level.Objects.Single(x => x.Type == ObjectType.Block);
            Assert.AreEqual(5.5f, o.X);
            Assert.AreEqual(2.5f, o.Y);
            Assert.IsTrue(t.Model.Undo());
            Assert.AreEqual(2.5f, o.X);
            Assert.AreEqual(0.5f, o.Y);
        }

        [Test]
        public void Box_Select_Then_Click_Empty_Clears()
        {
            var t = NewTools();
            Click(t, 1.5f, 0.5f);
            Click(t, 2.5f, 0.5f);
            Click(t, 8.5f, 0.5f);
            t.Tool = EditorTool.Select;
            t.PointerMove(0.9f, -0.1f);
            t.PointerDown(EditorButton.Left, 0.9f, -0.1f);
            t.PointerMove(3f, 1f);
            Assert.IsTrue(t.BoxActive);
            t.PointerUp(EditorButton.Left, 3f, 1f);
            Assert.AreEqual(2, t.Model.Selection.Count);
            Click(t, 20f, 5f);
            Assert.AreEqual(0, t.Model.Selection.Count);
        }

        [Test]
        public void Shift_Click_Toggles_Selection_Without_Dragging()
        {
            var t = NewTools();
            Click(t, 1.5f, 0.5f);
            Click(t, 2.5f, 0.5f);
            t.Tool = EditorTool.Select;
            Click(t, 1.5f, 0.5f);
            Click(t, 2.5f, 0.5f, EditorButton.Left, EditorMods.Shift);
            Assert.AreEqual(2, t.Model.Selection.Count);
            Click(t, 1.5f, 0.5f, EditorButton.Left, EditorMods.Shift);
            Assert.AreEqual(1, t.Model.Selection.Count);
            Assert.AreEqual(2.5f, t.Model.Selection[0].X);
        }

        [Test]
        public void Cancel_During_Drag_Restores_Position_And_Adds_No_History()
        {
            var t = NewTools();
            Click(t, 2.5f, 0.5f);
            int before = t.Model.History.UndoCount;
            t.Tool = EditorTool.Select;
            t.PointerDown(EditorButton.Left, 2.5f, 0.5f);
            t.PointerMove(7.5f, 0.5f);
            Assert.IsTrue(t.Key(EditorKey.Cancel));
            t.PointerUp(EditorButton.Left, 7.5f, 0.5f);
            Assert.AreEqual(2.5f, t.Model.Level.Objects.Single(o => o.Type == ObjectType.Block).X);
            Assert.AreEqual(before, t.Model.History.UndoCount);
            Assert.IsTrue(t.Key(EditorKey.Cancel), "Esc lần hai bỏ chọn");
            Assert.IsFalse(t.Key(EditorKey.Cancel), "Không còn gì để hủy: lớp Game hiểu là thoát");
        }

        [Test]
        public void Rotate_Key_Rotates_Brush_Without_Selection_And_Selection_In_Select_Tool()
        {
            var t = NewTools();
            t.Brush = ObjectType.Spike;
            t.Key(EditorKey.Rotate);
            Click(t, 1.5f, 0.5f);
            var spike = t.Model.Level.Objects.Single(o => o.Type == ObjectType.Spike);
            Assert.AreEqual(90f, spike.Rot);
            t.Tool = EditorTool.Select;
            Click(t, 1.5f, 0.5f);
            t.Key(EditorKey.Rotate);
            Assert.AreEqual(180f, spike.Rot);
            Assert.AreEqual(90f, t.BrushRot, "Cọ không đổi khi xoay vùng chọn");
        }

        [Test]
        public void Slope_Brush_Rotation_Becomes_Flips_And_Passes_Validator([Values(0f, 90f, 180f, 270f)] float rot)
        {
            var t = NewTools();
            t.Brush = ObjectType.Slope;
            t.BrushRot = rot;
            Click(t, 1.5f, 0.5f);
            var s = t.Model.Level.Objects.Single(o => o.Type == ObjectType.Slope);
            Assert.AreEqual(0f, s.Rot);
            Assert.AreEqual(rot == 90f || rot == 180f, s.FlipX);
            Assert.AreEqual(rot == 180f || rot == 270f, s.FlipY);
            Assert.That(LevelValidator.Validate(t.Model.Level).Where(m => m.Contains("dốc") || m.Contains("Slope")), Is.Empty);
        }

        [Test]
        public void Slope_Normalization_Matches_Baker_Geometry_For_180()
        {
            var a = new LevelObject(ObjectType.Slope, 1.5f, 0.5f, 180f);
            float r = 180f; bool fx = false, fy = false;
            EditorQueries.NormalizeSlope(ref r, ref fx, ref fy);
            var b = new LevelObject(ObjectType.Slope, 1.5f, 0.5f, r) { FlipX = fx, FlipY = fy };
            var sa = LevelBaker.SlopeOf(a);
            var sb = LevelBaker.SlopeOf(b);
            Assert.AreEqual(sa.Rising, sb.Rising);
            Assert.AreEqual(sa.SolidBelow, sb.SolidBelow);
        }

        [Test]
        public void Group_Rotation_Turns_Positions_Around_Cell_Centre()
        {
            var t = NewTools();
            Click(t, 0.5f, 0.5f);
            Click(t, 1.5f, 0.5f);
            Click(t, 2.5f, 0.5f);
            t.Tool = EditorTool.Select;
            t.PointerDown(EditorButton.Left, -1f, -1f);
            t.PointerUp(EditorButton.Left, 3f, 1f);
            Assert.AreEqual(3, t.Model.Selection.Count);
            t.Key(EditorKey.Rotate);
            var xs = t.Model.Level.Objects.Where(o => o.Type == ObjectType.Block).Select(o => (o.X, o.Y)).OrderBy(p => p.Y).ToArray();
            CollectionAssert.AreEqual(new[] { (1.5f, 0f), (1.5f, 1.5f), (1.5f, 2.5f) }.Select(p => p.Item1), xs.Select(p => p.X));
            // Hàng ngang 3 ô quay thành cột dọc qua tâm (1.5, 0.5); ô dưới cùng bị kẹp ở y = 0.
            CollectionAssert.AreEqual(new[] { 0f, 0.5f, 1.5f }, xs.Select(p => p.Y));
            t.Model.Undo();
            Assert.That(t.Model.Level.Objects.Where(o => o.Type == ObjectType.Block).All(o => o.Y == 0.5f));
        }

        [Test]
        public void Finish_Line_Brush_Keeps_Single_Finish()
        {
            var t = NewTools();
            t.SetBrush(ObjectType.FinishLine);
            Click(t, 42.3f, 3f);
            var finishes = t.Model.Level.Objects.Where(o => o.Type == ObjectType.FinishLine).ToArray();
            Assert.AreEqual(1, finishes.Length);
            Assert.AreEqual(42f, finishes[0].X);
            Assert.AreEqual(0f, finishes[0].Y);
        }

        [Test]
        public void Copy_Paste_At_Cursor_And_Undo_Keys_Are_Blocked_Mid_Gesture()
        {
            var t = NewTools();
            Click(t, 1.5f, 0.5f);
            t.Tool = EditorTool.Select;
            Click(t, 1.5f, 0.5f);
            Assert.IsTrue(t.Key(EditorKey.Copy));
            t.PointerMove(10.2f, 3.7f);
            Assert.IsTrue(t.Key(EditorKey.Paste));
            Assert.AreEqual(2, Count(t, ObjectType.Block));
            Assert.That(t.Model.Level.Objects.Any(o => o.Type == ObjectType.Block && o.X == 10.5f && o.Y == 3.5f));

            t.PointerDown(EditorButton.Left, 10.5f, 3.5f);
            Assert.IsFalse(t.Key(EditorKey.Undo), "Không undo khi đang kéo");
            t.PointerUp(EditorButton.Left, 10.5f, 3.5f);
            Assert.IsTrue(t.Key(EditorKey.Undo));
            Assert.AreEqual(1, Count(t, ObjectType.Block));
        }

        [Test]
        public void Brush_Cycling_And_Snap_Cycling()
        {
            var t = NewTools();
            t.Tool = EditorTool.Select;
            t.Key(EditorKey.NextBrush);
            Assert.AreEqual(ObjectType.Slab, t.Brush);
            Assert.AreEqual(EditorTool.Place, t.Tool);
            t.Key(EditorKey.PrevBrush);
            t.Key(EditorKey.PrevBrush);
            Assert.AreEqual(EditorPalette.All[EditorPalette.All.Count - 1], t.Brush, "Vòng về cuối palette");
            t.Key(EditorKey.CycleSnap);
            Assert.AreEqual(0.5f, t.Snap);
            t.Key(EditorKey.CycleSnap);
            t.Key(EditorKey.CycleSnap);
            Assert.AreEqual(1f, t.Snap);
        }

        [Test]
        public void Palette_Covers_Every_Visible_Object_Type_Once()
        {
            var all = EditorPalette.All;
            Assert.AreEqual(all.Count, all.Distinct().Count());
            Assert.That(all, Does.Contain(ObjectType.FinishLine));
            Assert.That(all, Does.Contain(ObjectType.TriggerMove));
        }

        // ------------------------------------------------------------ Viewport

        [Test]
        public void Zoom_Keeps_Point_Under_Cursor_Fixed_And_Clamps()
        {
            var v = new EditorViewport { Aspect = 2f };
            v.CenterX = 50f; v.CenterY = 10f; v.Width = 40f;
            v.ToWorld(0.75f, 0.25f, out float wx, out float wy);
            v.ZoomAt(0.5f, wx, wy);
            v.ToWorld(0.75f, 0.25f, out float ax, out float ay);
            Assert.AreEqual(wx, ax, 1e-4f);
            Assert.AreEqual(wy, ay, 1e-4f);
            Assert.AreEqual(20f, v.Width, 1e-4f);

            v.ZoomAt(0.0001f, wx, wy);
            Assert.AreEqual(EditorViewport.MinWidth, v.Width);
            v.ZoomAt(1e6f, wx, wy);
            Assert.AreEqual(EditorViewport.MaxWidth, v.Width);
            v.ZoomAt(float.NaN, wx, wy);
            Assert.AreEqual(EditorViewport.MaxWidth, v.Width);
        }

        [Test]
        public void Pan_Is_Clamped_To_Level_Area()
        {
            var v = new EditorViewport { Aspect = 16f / 9f };
            v.Pan(-1000f, -1000f);
            Assert.That(v.LeftX, Is.GreaterThan(-v.Width));
            Assert.That(v.BottomY, Is.GreaterThanOrEqualTo(-EditorViewport.BelowGround - 1e-4f));
            v.Pan(1e7f, 1e7f);
            Assert.That(v.CenterX, Is.LessThanOrEqualTo(v.MaxX + v.Width));
            Assert.That(v.CenterY, Is.LessThanOrEqualTo(EditorViewport.MaxCenterY));
        }

        [Test]
        public void FocusX_Shows_Ground_Near_Bottom()
        {
            var v = new EditorViewport { Aspect = 16f / 9f };
            v.FocusX(200f);
            Assert.That(200f, Is.InRange(v.LeftX, v.RightX));
            Assert.That(0f, Is.InRange(v.BottomY, v.BottomY + v.Height * 0.3f));
        }
    }
}
