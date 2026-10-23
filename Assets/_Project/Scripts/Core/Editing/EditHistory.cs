using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>Lịch sử hoàn tác/làm lại theo lệnh, giới hạn theo số lệnh và bộ nhớ.</summary>
    public sealed class EditHistory
    {
        public const int MaxCommands = 200;
        public const int MaxBytes = 20 * 1024 * 1024;
        /// <summary>Khoảng cho phép của <see cref="Limit"/> (cài đặt editor, F26).</summary>
        public const int MinLimit = 50, MaxLimit = 1000;

        readonly List<EditCommand> _undo = new List<EditCommand>();
        readonly List<EditCommand> _redo = new List<EditCommand>();
        int _bytes;
        int _limit = MaxCommands;

        /// <summary>Số lệnh tối đa giữ lại (mặc định 200); trần bộ nhớ 20 MB vẫn áp dụng.</summary>
        public int Limit
        {
            get => _limit;
            set
            {
                _limit = value < MinLimit ? MinLimit : value > MaxLimit ? MaxLimit : value;
                Trim();
            }
        }

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;
        public int UndoCount => _undo.Count;
        public EditCommand Top => _undo.Count > 0 ? _undo[_undo.Count - 1] : null;

        /// <summary>Áp dụng lệnh rồi ghi vào lịch sử.</summary>
        public void Do(LevelData level, EditCommand c)
        {
            c.Apply(level);
            Push(c);
        }

        /// <summary>Ghi lệnh đã được áp dụng sẵn (kéo thả: đối tượng đã di chuyển trực tiếp).</summary>
        public void Record(EditCommand c) => Push(c);

        void Push(EditCommand c)
        {
            _undo.Add(c);
            _bytes += c.ApproxBytes;
            _redo.Clear();
            Trim();
        }

        void Trim()
        {
            while (_undo.Count > 1 && (_undo.Count > _limit || _bytes > MaxBytes))
            {
                _bytes -= _undo[0].ApproxBytes;
                _undo.RemoveAt(0);
            }
        }

        public bool Undo(LevelData level)
        {
            if (_undo.Count == 0) return false;
            var c = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            _bytes -= c.ApproxBytes;
            c.Revert(level);
            _redo.Add(c);
            return true;
        }

        public bool Redo(LevelData level)
        {
            if (_redo.Count == 0) return false;
            var c = _redo[_redo.Count - 1];
            _redo.RemoveAt(_redo.Count - 1);
            c.Apply(level);
            _undo.Add(c);
            _bytes += c.ApproxBytes;
            return true;
        }

        public void Clear()
        {
            _undo.Clear();
            _redo.Clear();
            _bytes = 0;
        }
    }
}
