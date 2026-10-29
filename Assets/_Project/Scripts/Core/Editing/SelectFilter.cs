using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>Cách bộ lọc chọn kết hợp với vùng chọn hiện tại (FDD F21, Select Filter).</summary>
    public enum SelectMode
    {
        /// <summary>Chọn mọi object sửa được khớp bộ lọc, bỏ vùng chọn cũ.</summary>
        Replace,
        /// <summary>Thêm các object khớp vào vùng chọn.</summary>
        Add,
        /// <summary>Bỏ khỏi vùng chọn các object khớp.</summary>
        Subtract,
        /// <summary>Giữ lại trong vùng chọn chỉ các object khớp (thu hẹp).</summary>
        Within,
    }

    /// <summary>
    /// Bộ lọc chọn theo loại, layer, group (FDD F21). Mỗi tiêu chí để trống nghĩa là không lọc theo nó;
    /// object phải khớp mọi tiêu chí đang bật.
    /// </summary>
    public sealed class SelectFilter
    {
        /// <summary>Các loại được chọn; rỗng = mọi loại.</summary>
        public readonly HashSet<ObjectType> Types = new HashSet<ObjectType>();
        /// <summary>Layer cần khớp; -1 = mọi layer.</summary>
        public int Layer = -1;
        /// <summary>Group ID cần mang; 0 = mọi group.</summary>
        public int Group;

        public bool IsEmpty => Types.Count == 0 && Layer < 0 && Group <= 0;

        public bool Matches(LevelObject o)
        {
            if (Types.Count > 0 && !Types.Contains(o.Type)) return false;
            if (Layer >= 0 && o.Layer != Layer) return false;
            if (Group > 0 && (o.GroupIds == null || System.Array.IndexOf(o.GroupIds, Group) < 0)) return false;
            return true;
        }

        /// <summary>Bộ lọc theo một nhóm của palette (chỉ số trong <see cref="EditorPalette.Groups"/>).</summary>
        public static SelectFilter OfPaletteGroup(int index)
        {
            var f = new SelectFilter();
            if (index < 0 || index >= EditorPalette.Groups.Length) return f;
            foreach (var t in EditorPalette.Groups[index].Types) f.Types.Add(t);
            return f;
        }
    }
}
