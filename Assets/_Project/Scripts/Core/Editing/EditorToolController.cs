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
    }

    /// <summary>
    /// Bộ công cụ của editor trong game (FDD 4.2): biến thao tác con trỏ/phím (đã đổi sang tọa độ thế giới)
    /// thành lệnh trên <see cref="LevelEditModel"/>. Không biết gì về Unity, nên mọi quy tắc test được bằng dotnet.
    /// </summary>
    public sealed class EditorToolController
    {
        /// <summary>Chiều dài tối đa của level người dùng (FDD 8, [T]).</summary>
        public const float MaxUserLength = 5000f;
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

        Gesture _gesture;
        EditorButton _button;
        bool _boxAdditive;
        float _originX, _originY;
        float _lastX, _lastY;
        float _lastCellX = float.NaN, _lastCellY = float.NaN;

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
            var hit = EditorQueries.HitTest(Model.Level, x, y);
            if (hit == null)
            {
                _gesture = Gesture.Box;
                _boxAdditive = additive;
                _originX = x; _originY = y;
                return;
            }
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
            if (Brush == ObjectType.FinishLine) { sx = (float)Math.Round(x); sy = 0f; }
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
                case EditorKey.Rotate:
                    if (hasSel && Tool == EditorTool.Select) Model.RotateSelection(90f);
                    else BrushRot = (BrushRot + 90f) % 360f;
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

        /// <summary>Chọn cọ và chuyển sang công cụ Đặt.</summary>
        public void SetBrush(ObjectType type)
        {
            Brush = type;
            Tool = EditorTool.Place;
            Hover(CursorX, CursorY);
        }
    }
}
