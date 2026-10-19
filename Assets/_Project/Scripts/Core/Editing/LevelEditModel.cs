using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>
    /// Mô hình chỉnh sửa level dùng chung cho cửa sổ Unity Editor và editor trong game:
    /// vùng chọn, đặt/xóa/di chuyển/xoay/lật, sao chép dán, hoàn tác. Không phụ thuộc UnityEngine.
    /// </summary>
    public sealed class LevelEditModel
    {
        readonly List<LevelObject> _selection = new List<LevelObject>();
        readonly List<LevelObject> _clipboard = new List<LevelObject>();
        LevelObject[] _dragTargets, _dragBefore;

        public LevelData Level { get; private set; }
        public EditHistory History { get; } = new EditHistory();
        public IReadOnlyList<LevelObject> Selection => _selection;
        public bool Dirty { get; private set; }
        /// <summary>Tăng sau mỗi thay đổi (kể cả undo/redo); view dùng để biết khi nào cần vẽ lại.</summary>
        public int Revision { get; private set; }
        public bool IsDragging => _dragTargets != null;
        public bool HasClipboard => _clipboard.Count > 0;
        public event Action Changed;

        public LevelEditModel(LevelData level) { Load(level); }

        public static LevelData NewLevel()
        {
            var l = new LevelData { Name = "Level mới" };
            l.Objects.Add(new LevelObject(ObjectType.FinishLine, 100f, 0f));
            return l;
        }

        public void Load(LevelData level)
        {
            Level = level;
            _selection.Clear();
            _dragTargets = _dragBefore = null;
            _stroke = null;
            History.Clear();
            Dirty = false;
            Revision++;
            Changed?.Invoke();
        }

        public void MarkSaved()
        {
            Dirty = false;
            Changed?.Invoke();
        }

        void Touch()
        {
            Dirty = true;
            Revision++;
            Changed?.Invoke();
        }

        void Exec(EditCommand c)
        {
            if (_stroke != null)
            {
                c.Apply(Level);
                _stroke.Add(c);
            }
            else History.Do(Level, c);
            Touch();
        }

        // ------------------------------------------------------------ Nét vẽ

        List<EditCommand> _stroke;
        public bool IsStroking => _stroke != null;

        /// <summary>Gom các lần đặt/xóa liên tiếp (vẽ kéo chuột) thành một bước hoàn tác.</summary>
        public void BeginStroke()
        {
            if (_stroke == null && !IsDragging) _stroke = new List<EditCommand>();
        }

        public void EndStroke()
        {
            if (_stroke == null) return;
            var items = _stroke;
            _stroke = null;
            if (items.Count == 1) History.Record(items[0]);
            else if (items.Count > 1) History.Record(new CompositeCommand("Vẽ", items));
        }

        // ------------------------------------------------------------ Hoàn tác

        public bool Undo()
        {
            if (IsDragging || IsStroking || !History.Undo(Level)) return false;
            PruneSelection();
            Touch();
            return true;
        }

        public bool Redo()
        {
            if (IsDragging || IsStroking || !History.Redo(Level)) return false;
            PruneSelection();
            Touch();
            return true;
        }

        void PruneSelection()
        {
            var live = new HashSet<LevelObject>(Level.Objects);
            _selection.RemoveAll(o => !live.Contains(o));
        }

        // ------------------------------------------------------------ Đặt, xóa

        /// <summary>Đặt object. Trả về null nếu đã có object cùng loại ở đúng vị trí đó.</summary>
        public LevelObject Place(ObjectType type, float x, float y, float rot = 0f, bool flipX = false, bool flipY = false, float scale = 1f)
        {
            if (type == ObjectType.FinishLine)
            {
                var finish = new LevelObject(type, (float)Math.Round(x), 0f);
                var cmds = new List<EditCommand>();
                var old = Level.Objects.FindAll(o => o.Type == ObjectType.FinishLine);
                if (old.Count > 0) cmds.Add(new RemoveObjectsCommand(Level, old));
                cmds.Add(new AddObjectsCommand(new List<LevelObject> { finish }));
                Exec(new CompositeCommand("Đặt cột kết thúc", cmds));
                return finish;
            }
            foreach (var o in Level.Objects)
                if (o.Type == type && Math.Abs(o.X - x) < 1e-4f && Math.Abs(o.Y - y) < 1e-4f) return null;
            var placed = new LevelObject(type, x, y, rot) { FlipX = flipX, FlipY = flipY, Scale = Math.Max(0.1f, scale) };
            placed.Params = ParamSchema.Defaults(type);
            Exec(new AddObjectsCommand(new List<LevelObject> { placed }));
            return placed;
        }

        public bool EraseAt(float x, float y)
        {
            var hit = EditorQueries.HitTest(Level, x, y);
            if (hit == null) return false;
            _selection.Remove(hit);
            Exec(new RemoveObjectsCommand(Level, new[] { hit }));
            return true;
        }

        public void DeleteSelection()
        {
            if (_selection.Count == 0) return;
            var cmd = new RemoveObjectsCommand(Level, _selection);
            _selection.Clear();
            Exec(cmd);
        }

        // ------------------------------------------------------------ Chọn

        public void SelectNone()
        {
            if (_selection.Count == 0) return;
            _selection.Clear();
            Revision++;
            Changed?.Invoke();
        }

        public void SelectAt(float x, float y, bool additive = false)
        {
            var hit = EditorQueries.HitTest(Level, x, y);
            if (!additive) _selection.Clear();
            if (hit != null)
            {
                if (additive && _selection.Remove(hit)) { }
                else _selection.Add(hit);
            }
            Revision++;
            Changed?.Invoke();
        }

        public void SelectRect(float minX, float minY, float maxX, float maxY, bool additive = false)
        {
            if (!additive) _selection.Clear();
            foreach (var o in Level.Objects)
                if (o.X >= minX && o.X <= maxX && (o.Type == ObjectType.FinishLine || (o.Y >= minY && o.Y <= maxY)) && !_selection.Contains(o))
                    _selection.Add(o);
            Revision++;
            Changed?.Invoke();
        }

        public void SelectAll()
        {
            _selection.Clear();
            _selection.AddRange(Level.Objects);
            Revision++;
            Changed?.Invoke();
        }

        // ------------------------------------------------------------ Kéo

        public void BeginDrag()
        {
            if (_selection.Count == 0 || IsDragging) return;
            _dragTargets = _selection.ToArray();
            _dragBefore = new LevelObject[_dragTargets.Length];
            for (int i = 0; i < _dragTargets.Length; i++) _dragBefore[i] = _dragTargets[i].Clone();
        }

        /// <summary>Dịch toàn bộ vùng chọn theo (dx, dy) tính từ lúc BeginDrag; kết quả snap theo <paramref name="snap"/>.</summary>
        public void UpdateDrag(float dx, float dy, float snap)
        {
            if (!IsDragging) return;
            float step = snap <= 0f ? 1f : Math.Min(snap, 1f);
            dx = (float)Math.Round(dx / step) * step;
            dy = (float)Math.Round(dy / step) * step;
            for (int i = 0; i < _dragTargets.Length; i++)
            {
                var o = _dragTargets[i];
                var b = _dragBefore[i];
                o.X = Math.Min(LevelData.MaxLength, Math.Max(0f, b.X + dx));
                o.Y = Math.Max(0f, b.Y + dy);
                if (o.Type == ObjectType.FinishLine) { o.X = (float)Math.Round(o.X); o.Y = 0f; }
            }
            Revision++;
            Changed?.Invoke();
        }

        public void EndDrag()
        {
            if (!IsDragging) return;
            var targets = _dragTargets;
            var before = _dragBefore;
            _dragTargets = _dragBefore = null;
            bool moved = false;
            for (int i = 0; i < targets.Length && !moved; i++)
                moved = targets[i].X != before[i].X || targets[i].Y != before[i].Y;
            if (!moved) return;
            History.Record(new ModifyObjectsCommand(targets, before));
            Touch();
        }

        public void CancelDrag()
        {
            if (!IsDragging) return;
            for (int i = 0; i < _dragTargets.Length; i++) _dragTargets[i].CopyFrom(_dragBefore[i]);
            _dragTargets = _dragBefore = null;
            Revision++;
            Changed?.Invoke();
        }

        // ------------------------------------------------------------ Sửa

        /// <summary>Sửa các object đã chọn trong một bước hoàn tác.</summary>
        public void ModifySelection(Action<LevelObject> mutate) => Modify(_selection.ToArray(), mutate);

        public void Modify(LevelObject target, Action<LevelObject> mutate) => Modify(new[] { target }, mutate);

        void Modify(LevelObject[] targets, Action<LevelObject> mutate)
        {
            if (targets.Length == 0) return;
            var before = new LevelObject[targets.Length];
            for (int i = 0; i < targets.Length; i++) before[i] = targets[i].Clone();
            foreach (var o in targets) mutate(o);
            History.Record(new ModifyObjectsCommand(targets, before));
            Touch();
        }

        /// <summary>
        /// Xoay từng object đã chọn thêm <paramref name="degrees"/>. Chọn nhiều thì vị trí cũng xoay quanh tâm
        /// khung chọn (FDD 4.3). Dốc được quy về lật thay vì nhận góc lạ.
        /// </summary>
        public void RotateSelection(float degrees)
        {
            float cx = 0f, cy = 0f;
            bool group = _selection.Count > 1;
            if (group)
            {
                float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                foreach (var o in _selection)
                {
                    if (o.Type == ObjectType.FinishLine) continue;
                    minX = Math.Min(minX, o.X); maxX = Math.Max(maxX, o.X);
                    minY = Math.Min(minY, o.Y); maxY = Math.Max(maxY, o.Y);
                }
                group = minX <= maxX;
                // Tâm đặt vào giữa ô để nhóm nằm trên tâm ô vẫn nằm trên tâm ô sau khi xoay.
                cx = (float)Math.Floor((minX + maxX) * 0.5f) + 0.5f;
                cy = (float)Math.Floor((minY + maxY) * 0.5f) + 0.5f;
            }
            double rad = degrees * Math.PI / 180.0;
            float cos = (float)Math.Round(Math.Cos(rad), 6), sin = (float)Math.Round(Math.Sin(rad), 6);
            ModifySelection(o =>
            {
                if (o.Type == ObjectType.FinishLine) return;
                o.Rot = ((o.Rot + degrees) % 360f + 360f) % 360f;
                if (EditorQueries.IsSlope(o.Type))
                {
                    float r = o.Rot; bool fx = o.FlipX, fy = o.FlipY;
                    EditorQueries.NormalizeSlope(ref r, ref fx, ref fy);
                    o.Rot = r; o.FlipX = fx; o.FlipY = fy;
                }
                if (!group) return;
                // Góc trong level theo chiều kim đồng hồ: (dx, dy) → (dx cos + dy sin, -dx sin + dy cos).
                float dx = o.X - cx, dy = o.Y - cy;
                o.X = Math.Min(LevelData.MaxLength, Math.Max(0f, cx + dx * cos + dy * sin));
                o.Y = Math.Max(0f, cy - dx * sin + dy * cos);
            });
        }

        public void FlipSelectionX() => ModifySelection(o => o.FlipX = !o.FlipX);
        public void FlipSelectionY() => ModifySelection(o => o.FlipY = !o.FlipY);

        /// <summary>Sửa thông tin level. Các lần sửa liên tiếp cùng <paramref name="key"/> gộp thành một bước hoàn tác.</summary>
        public void SetMeta(string key, Action<LevelData> mutate)
        {
            var before = Level.Clone();
            before.Objects = null;
            mutate(Level);
            var after = Level.Clone();
            after.Objects = null;
            if (History.Top is SetMetaCommand top && top.Key == key && !History.CanRedo)
            {
                top.Merge(after);
                Touch();
                return;
            }
            History.Record(new SetMetaCommand(key, before, after));
            Touch();
        }

        // ------------------------------------------------------------ Sao chép

        public void Copy()
        {
            _clipboard.Clear();
            foreach (var o in _selection)
                if (o.Type != ObjectType.FinishLine) _clipboard.Add(o.Clone());
        }

        public void Cut()
        {
            Copy();
            DeleteSelection();
        }

        /// <summary>Dán sao cho object ở góc trái-dưới của nhóm nằm tại (x, y). Vùng chọn chuyển sang bản dán.</summary>
        public void Paste(float x, float y)
        {
            if (_clipboard.Count == 0) return;
            float minX = float.MaxValue, minY = float.MaxValue;
            foreach (var o in _clipboard) { minX = Math.Min(minX, o.X); minY = Math.Min(minY, o.Y); }
            var added = new List<LevelObject>(_clipboard.Count);
            foreach (var o in _clipboard)
            {
                var c = o.Clone();
                c.X = Math.Min(LevelData.MaxLength, Math.Max(0f, x + (o.X - minX)));
                c.Y = Math.Max(0f, y + (o.Y - minY));
                added.Add(c);
            }
            Exec(new AddObjectsCommand(added));
            _selection.Clear();
            _selection.AddRange(added);
            Revision++;
            Changed?.Invoke();
        }
    }
}
