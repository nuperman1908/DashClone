using System;

namespace DashClone.Core
{
    public enum EditorTool { Place, Erase, Select }
    public enum EditorButton { Left, Right, Middle }

    [Flags]
    public enum EditorMods { None = 0, Shift = 1, Ctrl = 2 }

    /// <summary>Lệnh bàn phím của editor, đã tách khỏi phím vật lý (lớp Game ánh xạ phím sang đây).</summary>
    public enum EditorKey
    {
        Undo, Redo, Delete, Copy, Cut, Paste, SelectAll,
        Rotate, FlipX, FlipY, Cancel,
        NextBrush, PrevBrush, CycleSnap,
        // F19–F21 (E4)
        Duplicate, Eyedropper, RotateCcw, Rotate45, Rotate45Ccw,
        NudgeLeft, NudgeRight, NudgeUp, NudgeDown, CycleNudge,
        SelectSameType, SelectLeft, SelectRight,
    }

    /// <summary>
    /// Bộ công cụ của editor trong game (FDD 4.2): biến thao tác con trỏ/phím (đã đổi sang tọa độ thế giới)
    /// thành lệnh trên <see cref="LevelEditModel"/>. Không biết gì về Unity, nên mọi quy tắc test được bằng dotnet.
    /// </summary>
    public sealed class EditorToolController
    {
        /// <summary>Chiều dài tối đa của level người dùng (FDD 8, [T]).</summary>
        public const float MaxUserLength = LevelData.MaxLength;
        /// <summary>Khung chọn nhỏ hơn mức này (block) coi như một cú bấm.</summary>
        public const float ClickSlop = 0.1f;

        enum Gesture { None, Paint, Erase, Move, Box }

        public LevelEditModel Model { get; }
        public EditorTool Tool = EditorTool.Place;
        public ObjectType Brush = ObjectType.Block;
        public float BrushRot;
        public bool BrushFlipX, BrushFlipY;
        public float BrushScale = 1f;
        public float Snap = 1f;
        /// <summary>Bước nhích của Bảng Chỉnh (F19), một trong <see cref="NudgeSteps"/>.</summary>
        public float NudgeStep = 1f;
        public static readonly float[] NudgeSteps = { 0.25f, 0.5f, 1f, 5f };
        /// <summary>Bấm chuột trái kế tiếp lấy mẫu cọ từ object dưới con trỏ (nút Lấy mẫu, F20).</summary>
        public bool PickArmed;
        /// <summary>x của vạch hướng dẫn nhịp (tăng dần) và bật snap vào vạch (F24).</summary>
        public float[] GuideXs = Array.Empty<float>();
        public bool SnapToGuides;
        /// <summary>Snap vào vạch khi con trỏ cách vạch không quá bấy nhiêu block.</summary>
        public const float GuideSnapRadius = 0.5f;

        Gesture _gesture;
        EditorButton _button;
        bool _boxAdditive;
        float _originX, _originY;
        float _lastX, _lastY;
        float _lastCellX = float.NaN, _lastCellY = float.NaN;
        bool _cycleOnClick;

        /// <summary>Vị trí con trỏ (thế giới) và ô đã snap dưới nó.</summary>
        public float CursorX { get; private set; }
        public float CursorY { get; private set; }
        public float GhostX { get; private set; }
        public float GhostY { get; private set; }

        public bool Busy => _gesture != Gesture.None;
        public bool BoxActive => _gesture == Gesture.Box;
        public bool ShowGhost => Tool == EditorTool.Place && (_gesture == Gesture.None || _gesture == Gesture.Paint);
        public float BoxMinX => Math.Min(_originX, CursorX);
        public float BoxMaxX => Math.Max(_originX, CursorX);
        public float BoxMinY => Math.Min(_originY, CursorY);
        public float BoxMaxY => Math.Max(_originY, CursorY);

        public EditorToolController(LevelEditModel model) { Model = model; }

        // ------------------------------------------------------------ Con trỏ

        public void PointerDown(EditorButton button, float x, float y, EditorMods mods = EditorMods.None)
        {
            if (_gesture != Gesture.None || button == EditorButton.Middle) return;
            Hover(x, y);
            _button = button;
            _lastX = x; _lastY = y;
            bool shift = (mods & EditorMods.Shift) != 0;

            if (PickArmed && button == EditorButton.Left)
            {
                PickArmed = false;
                PickBrush(x, y);
                return;
            }
            if (button == EditorButton.Right || Tool == EditorTool.Erase || (Tool == EditorTool.Place && shift))
            {
                _gesture = Gesture.Erase;
                Model.BeginStroke();
                Model.EraseAt(x, y);
                return;
            }
            if (Tool == EditorTool.Place)
            {
                _gesture = Gesture.Paint;
                _lastCellX = _lastCellY = float.NaN;
                Model.BeginStroke();
                PlaceAtGhost();
                return;
            }

            // Công cụ Chọn.
            bool additive = shift || (mods & EditorMods.Ctrl) != 0;
            var hit = EditorQueries.HitTest(Model.Level, x, y, Model.IsEditable);
            if (hit == null)
            {
                _gesture = Gesture.Box;
                _boxAdditive = additive;
                _originX = x; _originY = y;
                return;
            }
            // Bấm (không kéo) lại vào object đang chọn duy nhất: lúc thả chọn object nằm dưới nó.
            _cycleOnClick = !additive && Model.Selection.Count == 1 && ReferenceEquals(Model.Selection[0], hit);
            if (additive || !Contains(hit)) Model.SelectAt(x, y, additive);
            if (!Contains(hit)) return; // vừa bỏ chọn bằng Shift
            _gesture = Gesture.Move;
            _originX = x; _originY = y;
            Model.BeginDrag();
        }

        public void PointerMove(float x, float y)
        {
            Hover(x, y);
            switch (_gesture)
            {
                case Gesture.Paint:
                case Gesture.Erase:
                    // Lấy mẫu dọc đoạn đi qua để kéo nhanh không bỏ sót ô.
                    float step = Math.Max(0.1f, Math.Min(Snap, 1f) * 0.5f);
                    float dx = x - _lastX, dy = y - _lastY;
                    int n = Math.Min(2000, Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dy * dy) / step)));
                    for (int i = 1; i <= n; i++)
                    {
                        float px = _lastX + dx * i / n, py = _lastY + dy * i / n;
                        if (_gesture == Gesture.Erase) Model.EraseAt(px, py);
                        else
                        {
                            SnapBrush(px, py, out float sx, out float sy);
                            PlaceAt(sx, sy);
                        }
                    }
                    break;
                case Gesture.Move:
                    Model.UpdateDrag(x - _originX, y - _originY, Snap);
                    break;
            }
            _lastX = x; _lastY = y;
        }

        public void PointerUp(EditorButton button, float x, float y)
        {
            if (_gesture == Gesture.None || button != _button) return;
            PointerMove(x, y);
            var g = _gesture;
            _gesture = Gesture.None;
            switch (g)
            {
                case Gesture.Paint:
                case Gesture.Erase:
                    Model.EndStroke();
                    break;
                case Gesture.Move:
                    Model.EndDrag();
                    if (_cycleOnClick && Math.Abs(x - _originX) < ClickSlop && Math.Abs(y - _originY) < ClickSlop)
                        Model.SelectAt(x, y);
                    _cycleOnClick = false;
                    break;
                case Gesture.Box:
                    if (BoxMaxX - BoxMinX < ClickSlop && BoxMaxY - BoxMinY < ClickSlop)
                    {
                        if (!_boxAdditive) Model.SelectNone();
                    }
                    else Model.SelectRect(BoxMinX, BoxMinY, BoxMaxX, BoxMaxY, _boxAdditive);
                    break;
            }
        }

        /// <summary>Hủy thao tác đang dở (kéo thì trả object về chỗ cũ). Trả về false nếu không có gì để hủy.</summary>
        public bool CancelGesture()
        {
            var g = _gesture;
            _gesture = Gesture.None;
            switch (g)
            {
                case Gesture.Paint:
                case Gesture.Erase: Model.EndStroke(); return true;
                case Gesture.Move: Model.CancelDrag(); return true;
                case Gesture.Box: return true;
                default: return false;
            }
        }

        void Hover(float x, float y)
        {
            CursorX = x;
            CursorY = y;
            SnapBrush(x, y, out float sx, out float sy);
            GhostX = sx;
            GhostY = sy;
        }

        void SnapBrush(float x, float y, out float sx, out float sy)
        {
            EditorQueries.Snap(x, y, Snap, out sx, out sy);
            if (SnapToGuides && GuideXs.Length > 0)
            {
                float g = NearestGuide(x);
                if (!float.IsNaN(g) && Math.Abs(g - x) <= GuideSnapRadius) sx = g;
            }
            if (Brush == ObjectType.FinishLine) { sx = (float)Math.Round(x); sy = 0f; }
        }

        /// <summary>x của vạch nhịp gần nhất, hoặc NaN.</summary>
        public float NearestGuide(float x)
        {
            var g = GuideXs;
            if (g.Length == 0) return float.NaN;
            int i = Array.BinarySearch(g, x);
            if (i >= 0) return g[i];
            i = ~i;
            if (i == 0) return g[0];
            if (i >= g.Length) return g[g.Length - 1];
            return x - g[i - 1] <= g[i] - x ? g[i - 1] : g[i];
        }

        /// <summary>Lấy mẫu cọ (F20): loại, góc, lật, scale của object trên cùng tại điểm. Trả về false nếu không có gì.</summary>
        public bool PickBrush(float x, float y)
        {
            var hit = EditorQueries.HitTest(Model.Level, x, y, Model.IsEditable);
            if (hit == null) return false;
            Brush = hit.Type;
            BrushRot = hit.Rot;
            BrushFlipX = hit.FlipX;
            BrushFlipY = hit.FlipY;
            BrushScale = hit.Scale;
            Tool = EditorTool.Place;
            Hover(x, y);
            return true;
        }

        void PlaceAtGhost() => PlaceAt(GhostX, GhostY);

        void PlaceAt(float x, float y)
        {
            if (x < 0f || x > MaxUserLength) return;
            if (x == _lastCellX && y == _lastCellY) return;
            _lastCellX = x; _lastCellY = y;
            float rot = BrushRot;
            bool fx = BrushFlipX, fy = BrushFlipY;
            if (EditorQueries.IsSlope(Brush)) EditorQueries.NormalizeSlope(ref rot, ref fx, ref fy);
            Model.Place(Brush, x, y, rot, fx, fy, BrushScale);
        }

        bool Contains(LevelObject o)
        {
            var sel = Model.Selection;
            for (int i = 0; i < sel.Count; i++)
                if (ReferenceEquals(sel[i], o)) return true;
            return false;
        }

        // ------------------------------------------------------------ Phím

        /// <summary>Thực hiện lệnh phím. Trả về false nếu lệnh không làm gì (ví dụ Cancel khi không còn gì để hủy).</summary>
        public bool Key(EditorKey key)
        {
            if (Busy && key != EditorKey.Cancel) return false;
            bool hasSel = Model.Selection.Count > 0;
            switch (key)
            {
                case EditorKey.Undo: return Model.Undo();
                case EditorKey.Redo: return Model.Redo();
                case EditorKey.Delete:
                    if (!hasSel) return false;
                    Model.DeleteSelection();
                    return true;
                case EditorKey.Copy:
                    if (!hasSel) return false;
                    Model.Copy();
                    return true;
                case EditorKey.Cut:
                    if (!hasSel) return false;
                    Model.Cut();
                    return true;
                case EditorKey.Paste:
                    if (!Model.HasClipboard) return false;
                    EditorQueries.Snap(CursorX, CursorY, Snap, out float px, out float py);
                    Model.Paste(px, py);
                    Tool = EditorTool.Select;
                    return true;
                case EditorKey.SelectAll:
                    Model.SelectAll();
                    Tool = EditorTool.Select;
                    return true;
                case EditorKey.Rotate: Rotate(90f); return true;
                case EditorKey.RotateCcw: Rotate(-90f); return true;
                case EditorKey.Rotate45: Rotate(45f); return true;
                case EditorKey.Rotate45Ccw: Rotate(-45f); return true;
                case EditorKey.Duplicate:
                    if (!hasSel) return false;
                    Model.Duplicate();
                    Tool = EditorTool.Select;
                    return true;
                case EditorKey.Eyedropper:
                    return PickBrush(CursorX, CursorY);
                case EditorKey.NudgeLeft: return Nudge(-1, 0);
                case EditorKey.NudgeRight: return Nudge(1, 0);
                case EditorKey.NudgeUp: return Nudge(0, 1);
                case EditorKey.NudgeDown: return Nudge(0, -1);
                case EditorKey.CycleNudge:
                    int n = Array.IndexOf(NudgeSteps, NudgeStep);
                    NudgeStep = NudgeSteps[(n + 1) % NudgeSteps.Length];
                    return true;
                case EditorKey.SelectSameType:
                    Model.SelectSameType(Brush);
                    Tool = EditorTool.Select;
                    return true;
                case EditorKey.SelectLeft:
                case EditorKey.SelectRight:
                    Model.SelectSide(CursorX, key == EditorKey.SelectRight);
                    Tool = EditorTool.Select;
                    return true;
                case EditorKey.FlipX:
                    if (hasSel && Tool == EditorTool.Select) Model.FlipSelectionX();
                    else BrushFlipX = !BrushFlipX;
                    return true;
                case EditorKey.FlipY:
                    if (hasSel && Tool == EditorTool.Select) Model.FlipSelectionY();
                    else BrushFlipY = !BrushFlipY;
                    return true;
                case EditorKey.Cancel:
                    if (CancelGesture()) return true;
                    if (PickArmed) { PickArmed = false; return true; }
                    if (hasSel) { Model.SelectNone(); return true; }
                    return false;
                case EditorKey.NextBrush:
                case EditorKey.PrevBrush:
                    SetBrush(EditorPalette.Step(Brush, key == EditorKey.NextBrush ? 1 : -1));
                    return true;
                case EditorKey.CycleSnap:
                    int i = Array.IndexOf(EditorQueries.SnapSteps, Snap);
                    Snap = EditorQueries.SnapSteps[(i + 1) % EditorQueries.SnapSteps.Length];
                    Hover(CursorX, CursorY);
                    return true;
            }
            return false;
        }

        /// <summary>Có vùng chọn và đang ở công cụ Chọn thì xoay vùng chọn, không thì xoay cọ.</summary>
        public void Rotate(float degrees)
        {
            if (Model.Selection.Count > 0 && Tool == EditorTool.Select) Model.RotateSelection(degrees);
            else BrushRot = LevelEditModel.NormalizeAngle(BrushRot + degrees);
        }

        /// <summary>Nhích vùng chọn theo hướng (−1, 0, 1) nhân bước <see cref="NudgeStep"/>.</summary>
        public bool Nudge(int dirX, int dirY)
        {
            if (Model.Selection.Count == 0) return false;
            Model.Nudge(dirX * NudgeStep, dirY * NudgeStep);
            return true;
        }

        /// <summary>Chọn cọ và chuyển sang công cụ Đặt.</summary>
        public void SetBrush(ObjectType type)
        {
            Brush = type;
            Tool = EditorTool.Place;
            Hover(CursorX, CursorY);
        }
    }
}
