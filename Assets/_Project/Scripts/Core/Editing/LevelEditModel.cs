using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>
    /// Mô hình chỉnh sửa level dùng chung cho cửa sổ Unity Editor và editor trong game:
    /// vùng chọn, đặt/xóa/di chuyển/xoay/lật/scale, sao chép dán (có ánh xạ group), group, tham số, lớp, hoàn tác.
    /// Không phụ thuộc UnityEngine.
    /// </summary>
    public sealed class LevelEditModel
    {
        public const float MinScale = 0.25f;
        public const float MaxScale = 4f;

        readonly List<LevelObject> _selection = new List<LevelObject>();
        readonly List<LevelObject> _clipboard = new List<LevelObject>();
        readonly HashSet<int> _lockedLayers = new HashSet<int>();
        readonly HashSet<int> _hiddenLayers = new HashSet<int>();
        LevelObject[] _dragTargets, _dragBefore;

        public LevelData Level { get; private set; }
        public EditHistory History { get; } = new EditHistory();
        public IReadOnlyList<LevelObject> Selection => _selection;
        public IReadOnlyList<LevelObject> Clipboard => _clipboard;
        public bool Dirty { get; private set; }
        /// <summary>Tăng sau mỗi thay đổi (kể cả undo/redo); view dùng để biết khi nào cần vẽ lại.</summary>
        public int Revision { get; private set; }
        /// <summary>Tăng khi nội dung level đổi (không tính đổi vùng chọn); dùng để bake lại.</summary>
        public int ContentRevision { get; private set; }
        public bool IsDragging => _dragTargets != null;
        public bool HasClipboard => _clipboard.Count > 0;
        public event Action Changed;

        /// <summary>Lớp đang sửa (FDD F25): -1 = mọi lớp. Object ngoài lớp này không chọn/xóa được.</summary>
        public int CurrentLayer { get; private set; } = -1;
        public IReadOnlyCollection<int> LockedLayers => _lockedLayers;
        public IReadOnlyCollection<int> HiddenLayers => _hiddenLayers;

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
            ContentRevision++;
            Changed?.Invoke();
        }

        public void MarkSaved()
        {
            Dirty = false;
            Changed?.Invoke();
        }

        /// <summary>Đánh dấu có thay đổi chưa lưu (ví dụ vừa khôi phục bản tự lưu).</summary>
        public void MarkDirty()
        {
            Dirty = true;
            Revision++;
            Changed?.Invoke();
        }

        void Touch()
        {
            Dirty = true;
            Revision++;
            ContentRevision++;
            Changed?.Invoke();
        }

        void SelectionChanged()
        {
            Revision++;
            Changed?.Invoke();
        }

        void Exec(EditCommand c)
        {
            c.Apply(Level);
            Record(c);
            Touch();
        }

        /// <summary>Ghi lệnh đã áp dụng: vào nhóm đang mở nếu có, không thì thẳng vào lịch sử.</summary>
        void Record(EditCommand c)
        {
            if (_stroke != null) _stroke.Add(c);
            else History.Record(c);
        }

        // ------------------------------------------------------------ Nhóm lệnh

        List<EditCommand> _stroke;
        string _strokeName;
        public bool IsStroking => _stroke != null;

        /// <summary>
        /// Gom các thao tác liên tiếp (vẽ kéo chuột, giữ nút nhích) thành một bước hoàn tác. Lồng nhau thì chỉ nhóm ngoài cùng có tác dụng.
        /// </summary>
        public void BeginStroke(string name = "Vẽ")
        {
            if (_stroke == null && !IsDragging)
            {
                _stroke = new List<EditCommand>();
                _strokeName = name;
            }
        }

        public void EndStroke()
        {
            if (_stroke == null) return;
            var items = _stroke;
            _stroke = null;
            if (items.Count == 1) History.Record(items[0]);
            else if (items.Count > 1) History.Record(new CompositeCommand(_strokeName, items));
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

        // ------------------------------------------------------------ Lớp chỉnh sửa (F25)

        /// <summary>Object có sửa được không: lớp không khóa, không ẩn, và thuộc lớp đang sửa (nếu có).</summary>
        public bool IsEditable(LevelObject o)
            => !_lockedLayers.Contains(o.Layer) && !_hiddenLayers.Contains(o.Layer) && (CurrentLayer < 0 || o.Layer == CurrentLayer);

        public bool IsLayerHidden(int layer) => _hiddenLayers.Contains(layer);
        public bool IsLayerLocked(int layer) => _lockedLayers.Contains(layer);

        public void SetCurrentLayer(int layer)
        {
            CurrentLayer = Math.Max(-1, Math.Min(LevelSerializer.MaxLayer, layer));
            _selection.RemoveAll(o => !IsEditable(o));
            SelectionChanged();
        }

        public void SetLayerLocked(int layer, bool locked)
        {
            if (locked) _lockedLayers.Add(layer); else _lockedLayers.Remove(layer);
            _selection.RemoveAll(o => !IsEditable(o));
            SelectionChanged();
        }

        public void SetLayerHidden(int layer, bool hidden)
        {
            if (hidden) _hiddenLayers.Add(layer); else _hiddenLayers.Remove(layer);
            _selection.RemoveAll(o => !IsEditable(o));
            // Ẩn lớp đổi thứ được vẽ: coi như đổi nội dung để view bake lại (không đánh dấu chưa lưu).
            ContentRevision++;
            SelectionChanged();
        }

        LevelObject HitTest(float x, float y) => EditorQueries.HitTest(Level, x, y, IsEditable);

        // ------------------------------------------------------------ Đặt, xóa

        /// <summary>Đặt object. Trả về null nếu đã có object cùng loại ở đúng vị trí đó.</summary>
        public LevelObject Place(ObjectType type, float x, float y, float rot = 0f, bool flipX = false, bool flipY = false, float scale = 1f)
        {
            int layer = Math.Max(0, CurrentLayer);
            if (type == ObjectType.FinishLine)
            {
                var finish = new LevelObject(type, (float)Math.Round(x), 0f) { Layer = layer };
                var cmds = new List<EditCommand>();
                var old = Level.Objects.FindAll(o => o.Type == ObjectType.FinishLine);
                if (old.Count > 0)
                {
                    cmds.Add(new RemoveObjectsCommand(Level, old));
                    foreach (var o in old) _selection.Remove(o);
                }
                cmds.Add(new AddObjectsCommand(new List<LevelObject> { finish }));
                foreach (var c in cmds) c.Apply(Level);
                Record(new CompositeCommand("Đặt cột kết thúc", cmds));
                Touch();
                return finish;
            }
            foreach (var o in Level.Objects)
                if (o.Type == type && Math.Abs(o.X - x) < 1e-4f && Math.Abs(o.Y - y) < 1e-4f) return null;
            if (!ParamSchema.SupportsScale(type)) scale = 1f;
            var placed = new LevelObject(type, x, y, rot)
            {
                FlipX = flipX, FlipY = flipY, Scale = Clamp(scale, MinScale, MaxScale), Layer = layer,
            };
            placed.Params = ParamSchema.Defaults(type);
            Exec(new AddObjectsCommand(new List<LevelObject> { placed }));
            return placed;
        }

        public bool EraseAt(float x, float y)
        {
            var hit = HitTest(x, y);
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
            SelectionChanged();
        }

        /// <summary>
        /// Chọn object tại điểm. Bấm lại vào object đang là vùng chọn duy nhất thì chọn object nằm ngay dưới nó
        /// (FDD 4.3: hai object chồng nhau).
        /// </summary>
        public void SelectAt(float x, float y, bool additive = false)
        {
            var hits = EditorQueries.HitTestAll(Level, x, y, IsEditable);
            LevelObject hit = hits.Count > 0 ? hits[0] : null;
            if (!additive && hits.Count > 1 && _selection.Count == 1)
            {
                int i = hits.IndexOf(_selection[0]);
                if (i >= 0) hit = hits[(i + 1) % hits.Count];
            }
            if (!additive) _selection.Clear();
            if (hit != null)
            {
                if (additive && _selection.Remove(hit)) { }
                else _selection.Add(hit);
            }
            SelectionChanged();
        }

        public void SelectRect(float minX, float minY, float maxX, float maxY, bool additive = false)
        {
            if (!additive) _selection.Clear();
            var have = new HashSet<LevelObject>(_selection);
            foreach (var o in Level.Objects)
                if (IsEditable(o) && o.X >= minX && o.X <= maxX && (o.Type == ObjectType.FinishLine || (o.Y >= minY && o.Y <= maxY)) && have.Add(o))
                    _selection.Add(o);
            SelectionChanged();
        }

        public void SelectAll()
        {
            _selection.Clear();
            foreach (var o in Level.Objects) if (IsEditable(o)) _selection.Add(o);
            SelectionChanged();
        }

        /// <summary>Chọn đúng các object cho trước (ví dụ bấm vào một lỗi trong danh sách kiểm tra).</summary>
        public void Select(IEnumerable<LevelObject> objects)
        {
            _selection.Clear();
            var live = new HashSet<LevelObject>(Level.Objects);
            foreach (var o in objects) if (live.Contains(o) && !_selection.Contains(o)) _selection.Add(o);
            SelectionChanged();
        }

        /// <summary>Chọn mọi object cùng loại (F20). Có vùng chọn thì lấy các loại trong vùng chọn, không thì lấy <paramref name="fallback"/>.</summary>
        public void SelectSameType(ObjectType fallback)
        {
            var types = new HashSet<ObjectType>();
            foreach (var o in _selection) types.Add(o.Type);
            if (types.Count == 0) types.Add(fallback);
            _selection.Clear();
            foreach (var o in Level.Objects) if (types.Contains(o.Type) && IsEditable(o)) _selection.Add(o);
            SelectionChanged();
        }

        /// <summary>Chọn mọi object bên trái (x ≤ <paramref name="x"/>) hoặc bên phải (x ≥ <paramref name="x"/>), F20.</summary>
        public void SelectSide(float x, bool right, bool additive = false)
        {
            if (!additive) _selection.Clear();
            var have = new HashSet<LevelObject>(_selection);
            foreach (var o in Level.Objects)
                if (IsEditable(o) && (right ? o.X >= x : o.X <= x) && have.Add(o)) _selection.Add(o);
            SelectionChanged();
        }

        /// <summary>
        /// Chọn theo bộ lọc loại / layer / group (F21). Chỉ đụng tới object sửa được. Trả về số object trong vùng chọn sau đó.
        /// </summary>
        public int SelectWhere(SelectFilter filter, SelectMode mode = SelectMode.Replace)
        {
            switch (mode)
            {
                case SelectMode.Within:
                    _selection.RemoveAll(o => !filter.Matches(o));
                    break;
                case SelectMode.Subtract:
                    _selection.RemoveAll(o => filter.Matches(o));
                    break;
                default:
                {
                    if (mode == SelectMode.Replace) _selection.Clear();
                    var have = new HashSet<LevelObject>(_selection);
                    foreach (var o in Level.Objects)
                        if (IsEditable(o) && filter.Matches(o) && have.Add(o)) _selection.Add(o);
                    break;
                }
            }
            SelectionChanged();
            return _selection.Count;
        }

        /// <summary>
        /// Go to Group (F21): chọn các object sửa được thuộc group <paramref name="group"/>. Trả về mọi thành viên của group
        /// (kể cả ở layer ẩn/khóa) để view căn camera.
        /// </summary>
        public List<LevelObject> SelectGroup(int group, bool additive = false)
        {
            var members = EditorQueries.InGroup(Level, group);
            if (!additive) _selection.Clear();
            var have = new HashSet<LevelObject>(_selection);
            foreach (var o in members)
                if (IsEditable(o) && have.Add(o)) _selection.Add(o);
            SelectionChanged();
            return members;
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
                o.X = ClampX(b.X + dx);
                o.Y = Math.Max(0f, b.Y + dy);
                if (o.Type == ObjectType.FinishLine) { o.X = (float)Math.Round(o.X); o.Y = 0f; }
            }
            Revision++;
            ContentRevision++;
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
            Record(new ModifyObjectsCommand(targets, before));
            Touch();
        }

        public void CancelDrag()
        {
            if (!IsDragging) return;
            for (int i = 0; i < _dragTargets.Length; i++) _dragTargets[i].CopyFrom(_dragBefore[i]);
            _dragTargets = _dragBefore = null;
            Revision++;
            ContentRevision++;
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
            Record(new ModifyObjectsCommand(targets, before));
            Touch();
        }

        static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;
        static float ClampX(float x) => Math.Min(LevelData.MaxLength, Math.Max(0f, x));

        /// <summary>Nhích vùng chọn (Bảng Chỉnh, F19). Cột kết thúc chỉ đi theo trục x, bước nguyên.</summary>
        public void Nudge(float dx, float dy)
        {
            if (_selection.Count == 0 || (dx == 0f && dy == 0f)) return;
            ModifySelection(o =>
            {
                if (o.Type == ObjectType.FinishLine)
                {
                    o.X = (float)Math.Round(ClampX(o.X + dx));
                    return;
                }
                o.X = ClampX(o.X + dx);
                o.Y = Math.Max(0f, o.Y + dy);
            });
        }

        /// <summary>
        /// Xoay từng object đã chọn thêm <paramref name="degrees"/>. Chọn nhiều thì vị trí cũng xoay quanh tâm
        /// khung chọn (FDD 4.3). Dốc được quy về lật thay vì nhận góc lạ; góc không phải bội 90° thì dốc đứng yên.
        /// </summary>
        public void RotateSelection(float degrees)
        {
            if (_selection.Count == 0) return;
            float cx = 0f, cy = 0f;
            bool group = _selection.Count > 1;
            bool quarter = Math.Abs(degrees % 90f) < 1e-3f;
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
                bool slope = EditorQueries.IsSlope(o.Type);
                if (slope && !quarter) return;
                o.Rot = NormalizeAngle(o.Rot + degrees);
                if (slope)
                {
                    float r = o.Rot; bool fx = o.FlipX, fy = o.FlipY;
                    EditorQueries.NormalizeSlope(ref r, ref fx, ref fy);
                    o.Rot = r; o.FlipX = fx; o.FlipY = fy;
                }
                if (!group) return;
                // Góc trong level theo chiều kim đồng hồ: (dx, dy) → (dx cos + dy sin, -dx sin + dy cos).
                float dx = o.X - cx, dy = o.Y - cy;
                o.X = ClampX(cx + dx * cos + dy * sin);
                o.Y = Math.Max(0f, cy - dx * sin + dy * cos);
            });
        }

        /// <summary>Đặt góc tuyệt đối cho mọi object đã chọn (ô nhập góc của Bảng Chỉnh). Dốc chỉ nhận bội 90°.</summary>
        public void SetRotation(float degrees)
        {
            if (_selection.Count == 0 || float.IsNaN(degrees) || float.IsInfinity(degrees)) return;
            float target = NormalizeAngle(degrees);
            ModifySelection(o =>
            {
                if (o.Type == ObjectType.FinishLine) return;
                if (EditorQueries.IsSlope(o.Type))
                {
                    if (Math.Abs(target % 90f) > 1e-3f) return;
                    float r = target; bool fx = o.FlipX, fy = o.FlipY;
                    EditorQueries.NormalizeSlope(ref r, ref fx, ref fy);
                    o.Rot = r; o.FlipX = fx; o.FlipY = fy;
                    return;
                }
                o.Rot = target;
            });
        }

        public static float NormalizeAngle(float deg)
        {
            float r = ((deg % 360f) + 360f) % 360f;
            return r >= 360f - 1e-4f ? 0f : r;
        }

        public void FlipSelectionX() => ModifySelection(o => o.FlipX = !o.FlipX);
        public void FlipSelectionY() => ModifySelection(o => o.FlipY = !o.FlipY);

        /// <summary>Nhân scale của object đã chọn (chỉ loại có hỗ trợ scale, kẹp 0.25–4).</summary>
        public void ScaleSelection(float factor)
        {
            if (!(factor > 0f) || float.IsInfinity(factor)) return;
            ModifySelection(o => { if (ParamSchema.SupportsScale(o.Type)) o.Scale = Clamp(o.Scale * factor, MinScale, MaxScale); });
        }

        public void SetScale(float scale)
        {
            if (!(scale > 0f) || float.IsInfinity(scale)) return;
            ModifySelection(o => { if (ParamSchema.SupportsScale(o.Type)) o.Scale = Clamp(scale, MinScale, MaxScale); });
        }

        /// <summary>Đặt vị trí của một object (ô X/Y trong inspector).</summary>
        public void SetPosition(LevelObject o, float x, float y)
        {
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsInfinity(x) || float.IsInfinity(y)) return;
            Modify(o, t =>
            {
                t.X = ClampX(x);
                t.Y = t.Type == ObjectType.FinishLine ? 0f : Math.Max(0f, y);
                if (t.Type == ObjectType.FinishLine) t.X = (float)Math.Round(t.X);
            });
        }

        /// <summary>Đặt tham số cho mọi object đã chọn có khai báo khóa này trong <see cref="ParamSchema"/>.</summary>
        public void SetParam(string key, object value)
        {
            var targets = _selection.FindAll(o => ParamSchema.Find(o.Type, key) != null).ToArray();
            Modify(targets, o =>
            {
                if (o.Params == null) o.Params = new Dictionary<string, object>();
                o.Params[key] = value;
            });
        }

        /// <summary>Bỏ tham số tùy chọn (trả về mặc định).</summary>
        public void ClearParam(string key)
        {
            var targets = _selection.FindAll(o => o.Params != null && o.Params.ContainsKey(key)).ToArray();
            Modify(targets, o =>
            {
                o.Params.Remove(key);
                if (o.Params.Count == 0) o.Params = null;
            });
        }

        // ------------------------------------------------------------ Group (F10)

        /// <summary>Thay toàn bộ group của các object đã chọn. Bỏ ID ngoài 1..9999 và ID trùng.</summary>
        public void SetGroups(IEnumerable<int> groups)
        {
            var clean = CleanGroups(groups);
            ModifySelection(o => o.GroupIds = (int[])clean.Clone());
        }

        public void AddGroup(int group)
        {
            if (group < 1 || group > ParamSchema.MaxGroupId) return;
            ModifySelection(o =>
            {
                if (Array.IndexOf(o.GroupIds, group) >= 0 || o.GroupIds.Length >= EditorQueries.MaxGroupsPerObject) return;
                var g = new int[o.GroupIds.Length + 1];
                o.GroupIds.CopyTo(g, 0);
                g[g.Length - 1] = group;
                Array.Sort(g);
                o.GroupIds = g;
            });
        }

        public void RemoveGroup(int group)
            => ModifySelection(o => o.GroupIds = Array.FindAll(o.GroupIds, g => g != group));

        static int[] CleanGroups(IEnumerable<int> groups)
        {
            var set = new SortedSet<int>();
            foreach (int g in groups)
            {
                if (g < 1 || g > ParamSchema.MaxGroupId) continue;
                set.Add(g);
                if (set.Count >= EditorQueries.MaxGroupsPerObject) break;
            }
            var a = new int[set.Count];
            set.CopyTo(a);
            return a;
        }

        /// <summary>Group ID nhỏ nhất chưa có object hay trigger nào dùng.</summary>
        public int NextFreeGroup() => EditorQueries.SmallestFreeGroup(EditorQueries.UsedGroups(Level), 1);

        /// <summary>Next Free Group (F21): thêm group trống nhỏ nhất vào vùng chọn. Trả về group đã gán, hoặc 0 nếu hết ID hay không có vùng chọn.</summary>
        public int AssignNextFreeGroup()
        {
            if (_selection.Count == 0) return 0;
            int g = NextFreeGroup();
            if (g <= 0) return 0;
            AddGroup(g);
            // Object đã đủ MaxGroupsPerObject group thì không nhận thêm.
            return _selection.Exists(o => Array.IndexOf(o.GroupIds, g) >= 0) ? g : 0;
        }

        /// <summary>Gán lớp chỉnh sửa cho vùng chọn (F25).</summary>
        public void SetLayer(int layer)
        {
            layer = Math.Max(0, Math.Min(LevelSerializer.MaxLayer, layer));
            ModifySelection(o => o.Layer = layer);
            _selection.RemoveAll(o => !IsEditable(o));
        }

        // ------------------------------------------------------------ Thông tin level

        /// <summary>Sửa thông tin level. Các lần sửa liên tiếp cùng <paramref name="key"/> gộp thành một bước hoàn tác.</summary>
        public void SetMeta(string key, Action<LevelData> mutate)
        {
            var before = Level.Clone();
            before.Objects = null;
            mutate(Level);
            var after = Level.Clone();
            after.Objects = null;
            if (_stroke == null && History.Top is SetMetaCommand top && top.Key == key && !History.CanRedo)
            {
                top.Merge(after);
                Touch();
                return;
            }
            Record(new SetMetaCommand(key, before, after));
            Touch();
        }

        /// <summary>Lưu vị trí camera vào ô <paramref name="slot"/> (F22). Không đi qua hoàn tác.</summary>
        public void SetBookmark(int slot, float centerX, float centerY, float width)
        {
            if (slot < 0 || slot >= EditorMeta.BookmarkCount) return;
            var b = Level.Editor.Bookmarks;
            b[slot * 3] = centerX;
            b[slot * 3 + 1] = centerY;
            b[slot * 3 + 2] = width;
            Dirty = true;
            SelectionChanged();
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

        /// <summary>
        /// Dán sao cho object ở góc trái-dưới của nhóm nằm tại (x, y). Vùng chọn chuyển sang bản dán.
        /// Group ID trong bản dán được đổi sang ID trống (F21) nếu <paramref name="remapGroups"/>.
        /// </summary>
        public void Paste(float x, float y, bool remapGroups = true)
        {
            if (_clipboard.Count == 0) return;
            float minX = float.MaxValue, minY = float.MaxValue;
            foreach (var o in _clipboard) { minX = Math.Min(minX, o.X); minY = Math.Min(minY, o.Y); }
            AddCopies(_clipboard, x - minX, y - minY, remapGroups, "Dán");
        }

        /// <summary>
        /// Nhân đôi vùng chọn (Ctrl+D, F20): bản sao nằm ngay bên phải khung chọn (lệch đúng bề rộng, làm tròn lên
        /// theo block) để không chồng lên bản gốc; group được ánh xạ như khi dán.
        /// </summary>
        public void Duplicate(bool remapGroups = true)
        {
            var src = _selection.FindAll(o => o.Type != ObjectType.FinishLine);
            if (src.Count == 0) return;
            float minX = float.MaxValue, maxX = float.MinValue;
            foreach (var o in src) { minX = Math.Min(minX, o.X); maxX = Math.Max(maxX, o.X); }
            float shift = Math.Max(1f, (float)Math.Ceiling(maxX - minX + 1f - 1e-4f));
            AddCopies(src, shift, 0f, remapGroups, "Nhân đôi");
        }

        void AddCopies(List<LevelObject> source, float dx, float dy, bool remapGroups, string name)
        {
            var added = new List<LevelObject>(source.Count);
            foreach (var o in source)
            {
                var c = o.Clone();
                c.X = ClampX(o.X + dx);
                c.Y = Math.Max(0f, o.Y + dy);
                if (CurrentLayer >= 0) c.Layer = CurrentLayer;
                added.Add(c);
            }
            if (remapGroups) EditorQueries.RemapGroups(added, EditorQueries.UsedGroups(Level));
            var cmd = new AddObjectsCommand(added);
            cmd.Apply(Level);
            Record(cmd);
            _selection.Clear();
            _selection.AddRange(added);
            Touch();
        }
    }
}
