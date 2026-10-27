using System;
using System.Collections.Generic;

namespace DashClone.Core
{
    /// <summary>
    /// Chọn object nằm trong vùng nhìn, theo cả hai trục. Toán thuần (không dùng Unity) để test bằng dotnet;
    /// lớp vẽ chỉ việc gắn/bỏ renderer theo kết quả.
    /// <para>
    /// Đầu vào là tâm và bán kính bao của từng object (hình tròn chứa trọn hình vẽ, đã tính scale, xoay, lệch tâm).
    /// Object phải sắp theo x tăng dần (đúng thứ tự <see cref="BakedLevel.Objects"/>).
    /// </para>
    /// <para>
    /// Mỗi lần <see cref="Update"/>: object đang hiện chỉ bị bỏ khi ra khỏi vùng nhìn mở rộng <see cref="ExitMargin"/>,
    /// object mới chỉ vào khi chạm vùng mở rộng <see cref="EnterMargin"/> (nhỏ hơn). Khoảng chênh đó là hysteresis,
    /// object sát mép không bật tắt liên tục khi camera rung nhẹ. Chi phí: O(đang hiện) để giữ/bỏ, cộng O(cửa sổ x)
    /// để tìm object mới, và không làm gì cả khi vùng nhìn không đổi.
    /// </para>
    /// </summary>
    public sealed class ViewCuller
    {
        public const float DefaultEnterMargin = 1f;
        public const float DefaultExitMargin = 3f;
        /// <summary>Object có bán kính lớn hơn mức này không vào phép tìm theo x (một object khổng lồ sẽ nới cửa sổ cho tất cả).</summary>
        public const float BigRadius = 6f;

        readonly float[] _x;
        readonly float[] _y;
        readonly float[] _r;
        readonly int[] _sorted;   // chỉ số object thường, x tăng dần
        readonly float[] _sx;     // x của _sorted
        readonly int[] _big;      // object khổng lồ: xét hết mỗi lần
        readonly float _maxR;     // bán kính lớn nhất trong object thường
        readonly bool[] _in;
        readonly int[] _visible;
        readonly List<int> _entered = new List<int>();
        readonly List<int> _exited = new List<int>();

        int _count;
        float _enterMargin = DefaultEnterMargin;
        float _exitMargin = DefaultExitMargin;
        ViewRange _last;
        bool _hasLast;

        /// <param name="x">Tâm x, tăng dần (chỉ xét các object được đưa vào).</param>
        /// <param name="y">Tâm y.</param>
        /// <param name="radius">Bán kính bao.</param>
        /// <param name="excluded">Object không bao giờ hiện qua đây (vd. object động tự xử lý riêng). Null = không loại ai.</param>
        public ViewCuller(float[] x, float[] y, float[] radius, bool[] excluded = null)
        {
            if (x == null || y == null || radius == null) throw new ArgumentNullException();
            int n = x.Length;
            if (y.Length != n || radius.Length != n || (excluded != null && excluded.Length != n))
                throw new ArgumentException("Các mảng phải cùng độ dài.");
            _x = x;
            _y = y;
            _r = radius;
            _in = new bool[n];

            var sorted = new List<int>(n);
            var big = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (excluded != null && excluded[i]) continue;
                // Dữ liệu hỏng (NaN, vô cực, bán kính âm) thì không vẽ, để không phá phép tìm nhị phân.
                if (!IsFinite(x[i]) || !IsFinite(y[i]) || !IsFinite(radius[i]) || radius[i] < 0f) continue;
                if (radius[i] > BigRadius) { big.Add(i); continue; }
                if (sorted.Count > 0 && x[i] < x[sorted[sorted.Count - 1]])
                    throw new ArgumentException("Object phải sắp theo x tăng dần.");
                sorted.Add(i);
                _maxR = Math.Max(_maxR, radius[i]);
            }
            _sorted = sorted.ToArray();
            _big = big.ToArray();
            _sx = new float[_sorted.Length];
            for (int k = 0; k < _sx.Length; k++) _sx[k] = x[_sorted[k]];
            _visible = new int[_sorted.Length + _big.Length];
        }

        static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>Lề để một object mới được tính là hiện (block ngoài mép màn hình).</summary>
        public float EnterMargin
        {
            get => _enterMargin;
            set { _enterMargin = Math.Max(0f, value); _hasLast = false; }
        }

        /// <summary>Lề để object đang hiện bị bỏ; không nhỏ hơn <see cref="EnterMargin"/>.</summary>
        public float ExitMargin
        {
            get => _exitMargin;
            set { _exitMargin = Math.Max(0f, value); _hasLast = false; }
        }

        public int TotalCount => _in.Length;
        public int VisibleCount => _count;
        /// <summary>Chỉ số các object đang hiện, [0, VisibleCount). Thứ tự không xác định; mảng được dùng lại giữa các lần Update.</summary>
        public int[] Visible => _visible;
        /// <summary>Object mới hiện ở lần Update gần nhất.</summary>
        public IReadOnlyList<int> Entered => _entered;
        /// <summary>Object vừa bị bỏ ở lần Update gần nhất.</summary>
        public IReadOnlyList<int> Exited => _exited;

        public bool IsVisible(int i) => i >= 0 && i < _in.Length && _in[i];

        /// <summary>Cập nhật tập object hiện theo vùng nhìn mới. Vùng nhìn chứa NaN thì bỏ qua.</summary>
        public void Update(in ViewRange view)
        {
            _entered.Clear();
            _exited.Clear();
            if (!IsFinite(view.MinX + view.MaxX + view.MinY + view.MaxY)) return;
            // Vùng nhìn không đổi thì tập hiện cũng không đổi (object tĩnh).
            if (_hasLast && _last.Equals(view)) return;
            _last = view;
            _hasLast = true;

            var keep = view.Expanded(Math.Max(_exitMargin, _enterMargin));
            int w = 0;
            for (int k = 0; k < _count; k++)
            {
                int i = _visible[k];
                if (keep.Overlaps(_x[i], _y[i], _r[i])) _visible[w++] = i;
                else
                {
                    _in[i] = false;
                    _exited.Add(i);
                }
            }
            _count = w;

            var enter = view.Expanded(_enterMargin);
            int lo = LowerBound(enter.MinX - _maxR);
            int hi = UpperBound(enter.MaxX + _maxR);
            for (int s = lo; s < hi; s++)
                TryEnter(_sorted[s], enter);
            for (int b = 0; b < _big.Length; b++)
                TryEnter(_big[b], enter);
        }

        void TryEnter(int i, in ViewRange enter)
        {
            if (_in[i] || !enter.Overlaps(_x[i], _y[i], _r[i])) return;
            _in[i] = true;
            _visible[_count++] = i;
            _entered.Add(i);
        }

        /// <summary>
        /// Chặn trên số object thường có mặt cùng lúc khi vùng nhìn rộng <paramref name="width"/>, cao <paramref name="height"/>
        /// ở bất kỳ vị trí nào của level (dùng để tạo sẵn pool renderer). Đã tính lề (cả lề giữ lại) và bán kính bao.
        /// </summary>
        public int EstimatePeak(float width, float height)
        {
            if (!(width >= 0f) || !(height >= 0f)) return _big.Length;
            // Tập hiện luôn nằm trong vùng nhìn mở rộng bằng lề lớn hơn (lề vào hoặc lề ra, như Update giữ lại).
            float m = Math.Max(_enterMargin, _exitMargin);
            float w = width + 2f * (m + _maxR);
            float h = height + 2f * (m + _maxR);
            float step = w * 0.25f;
            // Cửa sổ lấy mẫu rộng w + step bắt đầu cách nhau ≤ step: mọi cửa sổ rộng w đều nằm trọn trong một cửa sổ mẫu.
            int peak = 0;
            var ys = new List<float>();
            int a = 0;
            while (a < _sx.Length)
            {
                float x0 = _sx[a];
                int b = UpperBound(x0 + w + step);
                ys.Clear();
                for (int s = a; s < b; s++) ys.Add(_y[_sorted[s]]);
                ys.Sort();
                for (int j = 0, i = 0; j < ys.Count; j++)
                {
                    while (ys[j] - ys[i] > h) i++;
                    peak = Math.Max(peak, j - i + 1);
                }
                a = Math.Max(a + 1, LowerBound(x0 + step));
            }
            return peak + _big.Length;
        }

        /// <summary>Chỉ số đầu tiên có x ≥ value.</summary>
        int LowerBound(float value)
        {
            int a = 0, b = _sx.Length;
            while (a < b)
            {
                int m = (a + b) >> 1;
                if (_sx[m] < value) a = m + 1;
                else b = m;
            }
            return a;
        }

        /// <summary>Chỉ số đầu tiên có x &gt; value.</summary>
        int UpperBound(float value)
        {
            int a = 0, b = _sx.Length;
            while (a < b)
            {
                int m = (a + b) >> 1;
                if (_sx[m] <= value) a = m + 1;
                else b = m;
            }
            return a;
        }
    }
}
