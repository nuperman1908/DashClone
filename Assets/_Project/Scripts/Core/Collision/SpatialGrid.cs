using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>
    /// Lưới không gian ô 4×4 block (TECH_PLAN 4). Dựng một lần khi bake, sau đó chỉ đọc.
    /// Truy vấn không cấp phát: trả chỉ số object (tăng dần) vào buffer cho trước.
    /// </summary>
    public sealed class SpatialGrid
    {
        public const float CellSize = 4f;

        readonly Dictionary<long, Range> _cells = new Dictionary<long, Range>();
        readonly int[] _items;
        readonly int[] _stamp;
        int _query;

        struct Range
        {
            public int Start;
            public int Count;
        }

        public SpatialGrid(Aabb[] bounds, Func<int, bool> include)
        {
            var temp = new Dictionary<long, List<int>>();
            var keys = new List<long>();
            for (int i = 0; i < bounds.Length; i++)
            {
                if (!include(i))
                    continue;
                CellRange(bounds[i], out int x0, out int y0, out int x1, out int y1);
                for (int cy = y0; cy <= y1; cy++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    long key = Key(cx, cy);
                    if (!temp.TryGetValue(key, out var list))
                    {
                        list = new List<int>();
                        temp.Add(key, list);
                        keys.Add(key);
                    }
                    list.Add(i);
                }
            }

            int total = 0;
            foreach (var k in keys) total += temp[k].Count;
            _items = new int[total];
            int offset = 0;
            foreach (var k in keys)
            {
                var list = temp[k];
                for (int j = 0; j < list.Count; j++)
                    _items[offset + j] = list[j];
                _cells.Add(k, new Range { Start = offset, Count = list.Count });
                offset += list.Count;
            }
            _stamp = new int[bounds.Length];
        }

        static long Key(int cx, int cy) => ((long)cx << 32) ^ (uint)cy;

        static void CellRange(in Aabb b, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = (int)Math.Floor(b.MinX / CellSize);
            y0 = (int)Math.Floor(b.MinY / CellSize);
            x1 = (int)Math.Floor(b.MaxX / CellSize);
            y1 = (int)Math.Floor(b.MaxY / CellSize);
        }

        /// <summary>
        /// Ghi chỉ số các object có ô chạm <paramref name="area"/> vào <paramref name="results"/>, sắp tăng dần.
        /// Trả về số phần tử. Chỉ là bước lọc thô; người gọi tự kiểm tra giao nhau thật.
        /// </summary>
        public int Query(in Aabb area, int[] results)
        {
            _query++;
            if (_query == int.MaxValue)
            {
                Array.Clear(_stamp, 0, _stamp.Length);
                _query = 1;
            }
            CellRange(area, out int x0, out int y0, out int x1, out int y1);
            int n = 0;
            for (int cy = y0; cy <= y1; cy++)
            for (int cx = x0; cx <= x1; cx++)
            {
                if (!_cells.TryGetValue(Key(cx, cy), out var r))
                    continue;
                for (int j = 0; j < r.Count; j++)
                {
                    int idx = _items[r.Start + j];
                    if (_stamp[idx] == _query)
                        continue;
                    _stamp[idx] = _query;
                    if (n < results.Length)
                        results[n++] = idx;
                }
            }
            // Sắp xếp chèn: tập nhỏ, giữ thứ tự xử lý tất định (theo x rồi theo chỉ số).
            for (int i = 1; i < n; i++)
            {
                int v = results[i];
                int k = i - 1;
                while (k >= 0 && results[k] > v)
                {
                    results[k + 1] = results[k];
                    k--;
                }
                results[k + 1] = v;
            }
            return n;
        }
    }
}
