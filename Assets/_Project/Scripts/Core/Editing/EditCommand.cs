using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>Một thao tác chỉnh sửa có thể hoàn tác. Object được giữ theo tham chiếu để vùng chọn còn đúng sau undo/redo.</summary>
    public abstract class EditCommand
    {
        public abstract string Name { get; }
        public abstract void Apply(LevelData level);
        public abstract void Revert(LevelData level);
        /// <summary>Ước lượng bộ nhớ để giới hạn lịch sử.</summary>
        public abstract int ApproxBytes { get; }
    }

    public sealed class AddObjectsCommand : EditCommand
    {
        readonly List<LevelObject> _objects;
        public AddObjectsCommand(List<LevelObject> objects) { _objects = objects; }
        public override string Name => "Thêm";
        public override int ApproxBytes => 160 * _objects.Count + 32;
        public override void Apply(LevelData l) => l.Objects.AddRange(_objects);
        public override void Revert(LevelData l) => l.Objects.RemoveRange(l.Objects.Count - _objects.Count, _objects.Count);
    }

    public sealed class RemoveObjectsCommand : EditCommand
    {
        readonly int[] _indices;       // tăng dần
        readonly LevelObject[] _objects;

        public RemoveObjectsCommand(LevelData level, IEnumerable<LevelObject> targets)
        {
            var set = new HashSet<LevelObject>(targets);
            var idx = new List<int>();
            var objs = new List<LevelObject>();
            for (int i = 0; i < level.Objects.Count; i++)
                if (set.Contains(level.Objects[i])) { idx.Add(i); objs.Add(level.Objects[i]); }
            _indices = idx.ToArray();
            _objects = objs.ToArray();
        }

        public int Count => _objects.Length;
        public override string Name => "Xóa";
        public override int ApproxBytes => 168 * _objects.Length + 32;

        public override void Apply(LevelData l)
        {
            for (int k = _indices.Length - 1; k >= 0; k--) l.Objects.RemoveAt(_indices[k]);
        }

        public override void Revert(LevelData l)
        {
            for (int k = 0; k < _indices.Length; k++) l.Objects.Insert(_indices[k], _objects[k]);
        }
    }

    public sealed class ModifyObjectsCommand : EditCommand
    {
        readonly LevelObject[] _targets, _before, _after;

        /// <param name="before">Bản sao trạng thái trước khi sửa.</param>
        public ModifyObjectsCommand(LevelObject[] targets, LevelObject[] before)
        {
            _targets = targets;
            _before = before;
            _after = new LevelObject[targets.Length];
            for (int i = 0; i < targets.Length; i++) _after[i] = targets[i].Clone();
        }

        public override string Name => "Sửa object";
        public override int ApproxBytes => 400 * _targets.Length + 32;
        public override void Apply(LevelData l) { for (int i = 0; i < _targets.Length; i++) _targets[i].CopyFrom(_after[i]); }
        public override void Revert(LevelData l) { for (int i = 0; i < _targets.Length; i++) _targets[i].CopyFrom(_before[i]); }
    }

    public sealed class SetMetaCommand : EditCommand
    {
        readonly LevelData _before;
        LevelData _after;
        public string Key { get; }

        public SetMetaCommand(string key, LevelData before, LevelData after)
        {
            Key = key;
            _before = before;
            _after = after;
        }

        /// <summary>Gộp thêm lần sửa cùng trường (gõ từng chữ vào ô tên chỉ tạo một bước hoàn tác).</summary>
        public void Merge(LevelData after) => _after = after;

        public override string Name => "Sửa thông tin level";
        public override int ApproxBytes => 256;
        public override void Apply(LevelData l) => l.CopyMetaFrom(_after);
        public override void Revert(LevelData l) => l.CopyMetaFrom(_before);
    }

    public sealed class CompositeCommand : EditCommand
    {
        readonly List<EditCommand> _items;
        readonly string _name;
        public CompositeCommand(string name, List<EditCommand> items) { _name = name; _items = items; }
        public override string Name => _name;
        public override int ApproxBytes { get { int n = 32; foreach (var c in _items) n += c.ApproxBytes; return n; } }
        public override void Apply(LevelData l) { foreach (var c in _items) c.Apply(l); }
        public override void Revert(LevelData l) { for (int i = _items.Count - 1; i >= 0; i--) _items[i].Revert(l); }
    }
}
