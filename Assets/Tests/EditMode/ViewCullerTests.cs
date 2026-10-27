using System;
using System.Collections.Generic;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Cắt object theo vùng nhìn hai trục, hysteresis, object khổng lồ và chặn trên cho pool.</summary>
    public class ViewCullerTests
    {
        sealed class Set
        {
            public float[] X, Y, R;
        }

        /// <summary>Object ngẫu nhiên, đã sắp theo x như BakedLevel.</summary>
        static Set Random(int n, int seed, float length, float height, float maxR)
        {
            var rnd = new System.Random(seed);
            var xs = new float[n];
            for (int i = 0; i < n; i++) xs[i] = (float)rnd.NextDouble() * length;
            Array.Sort(xs);
            var s = new Set { X = xs, Y = new float[n], R = new float[n] };
            for (int i = 0; i < n; i++)
            {
                s.Y[i] = (float)rnd.NextDouble() * height;
                s.R[i] = 0.5f + (float)rnd.NextDouble() * (maxR - 0.5f);
            }
            return s;
        }

        static ViewCuller Make(Set s, bool[] excluded = null) => new ViewCuller(s.X, s.Y, s.R, excluded);

        static HashSet<int> Visible(ViewCuller c) => new HashSet<int>(c.Visible.Take(c.VisibleCount));

        static ViewRange View(float cx, float cy, float w = 20f, float h = 11f)
            => new ViewRange(cx - w / 2, cy - h / 2, cx + w / 2, cy + h / 2);

        [Test]
        public void FirstUpdate_SelectsObjectsOverlappingTheEnterRect()
        {
            var s = Random(2000, 1, 300f, 60f, 2f);
            var c = Make(s);
            var v = View(100f, 20f);
            c.Update(v);

            var enter = v.Expanded(c.EnterMargin);
            var expected = Enumerable.Range(0, s.X.Length).Where(i => enter.Overlaps(s.X[i], s.Y[i], s.R[i]));
            Assert.That(Visible(c), Is.EquivalentTo(expected));
            Assert.That(c.VisibleCount, Is.GreaterThan(0));
        }

        [Test]
        public void ObjectsAboveAndBelowTheViewAreCulled()
        {
            // Cùng một dải x, chỉ khác y: chỉ object trong tầm nhìn dọc được chọn.
            var x = new[] { 10f, 10f, 10f, 10f };
            var y = new[] { -30f, 5f, 8f, 90f };
            var r = new[] { 1f, 1f, 1f, 1f };
            var c = new ViewCuller(x, y, r);
            c.Update(View(10f, 6f));
            Assert.That(Visible(c), Is.EquivalentTo(new[] { 1, 2 }));
        }

        [Test]
        public void RandomSweep_MatchesBruteForceModelWithHysteresis()
        {
            var s = Random(3000, 7, 400f, 120f, 3f);
            var c = Make(s);
            var model = new HashSet<int>();
            var rnd = new System.Random(99);
            float cx = 0f, cy = 8f;
            for (int step = 0; step < 400; step++)
            {
                // Camera đi tới, lên xuống, thỉnh thoảng nhảy xa (hồi sinh, teleport).
                cx += (float)rnd.NextDouble() * 1.5f;
                cy += (float)(rnd.NextDouble() - 0.5) * 3f;
                if (step % 97 == 96) { cx = (float)rnd.NextDouble() * 350f; cy = (float)rnd.NextDouble() * 100f; }
                var v = View(cx, cy);
                c.Update(v);

                var keep = v.Expanded(c.ExitMargin);
                var enter = v.Expanded(c.EnterMargin);
                model.RemoveWhere(i => !keep.Overlaps(s.X[i], s.Y[i], s.R[i]));
                for (int i = 0; i < s.X.Length; i++)
                    if (enter.Overlaps(s.X[i], s.Y[i], s.R[i])) model.Add(i);

                Assert.That(Visible(c), Is.EquivalentTo(model), $"step {step}");
                Assert.That(c.Visible.Take(c.VisibleCount).Distinct().Count(), Is.EqualTo(c.VisibleCount), "không trùng");
            }
        }

        [Test]
        public void EnteredAndExited_ExplainEveryChange()
        {
            var s = Random(1500, 3, 200f, 40f, 2f);
            var c = Make(s);
            var prev = new HashSet<int>();
            for (int step = 0; step < 120; step++)
            {
                c.Update(View(step * 1.7f, 10f + (step % 17)));
                var now = Visible(c);
                var expected = new HashSet<int>(prev);
                expected.ExceptWith(c.Exited);
                expected.UnionWith(c.Entered);
                Assert.That(now, Is.EquivalentTo(expected), $"step {step}");
                Assert.That(c.Entered.Intersect(c.Exited), Is.Empty);
                Assert.That(c.Entered.All(i => !prev.Contains(i)), "Entered chỉ gồm object mới");
                Assert.That(c.Exited.All(i => prev.Contains(i)), "Exited chỉ gồm object đang hiện");
                prev = now;
            }
        }

        [Test]
        public void Hysteresis_ObjectNearTheEdgeDoesNotFlicker()
        {
            var c = new ViewCuller(new[] { 0f }, new[] { 0f }, new[] { 0.5f });
            c.EnterMargin = 1f;
            c.ExitMargin = 3f;

            // Mép phải của vùng nhìn ở x = -2: cách object 2 - 0.5 = 1,5 > lề vào 1 → chưa hiện.
            c.Update(new ViewRange(-22f, -5f, -2f, 5f));
            Assert.That(c.VisibleCount, Is.EqualTo(0));

            // Mép phải ở -1,2: 0,7 < 1 → hiện.
            c.Update(new ViewRange(-21.2f, -5f, -1.2f, 5f));
            Assert.That(c.VisibleCount, Is.EqualTo(1));

            // Lùi về -2 rồi -3: vẫn trong lề ra 3 → giữ nguyên, không nhấp nháy.
            c.Update(new ViewRange(-22f, -5f, -2f, 5f));
            Assert.That(c.VisibleCount, Is.EqualTo(1));
            Assert.That(c.Exited, Is.Empty);
            c.Update(new ViewRange(-23f, -5f, -3f, 5f));
            Assert.That(c.VisibleCount, Is.EqualTo(1));

            // Lùi hẳn (> 3 + 0,5 từ mép) → bỏ.
            c.Update(new ViewRange(-25f, -5f, -5f, 5f));
            Assert.That(c.VisibleCount, Is.EqualTo(0));
            Assert.That(c.Exited, Is.EquivalentTo(new[] { 0 }));
        }

        [Test]
        public void HysteresisAlsoAppliesOnYAxis()
        {
            var c = new ViewCuller(new[] { 0f }, new[] { 20f }, new[] { 0.5f });
            c.Update(new ViewRange(-10f, 0f, 10f, 10f));      // đỉnh 10, cách 9,5 → chưa hiện
            Assert.That(c.VisibleCount, Is.EqualTo(0));
            c.Update(new ViewRange(-10f, 9f, 10f, 19f));      // cách 0,5 → hiện
            Assert.That(c.VisibleCount, Is.EqualTo(1));
            c.Update(new ViewRange(-10f, 0f, 10f, 17f));      // đáy object 19,5, đỉnh vùng nhìn 17: cách 2,5 < lề ra 3 → giữ
            Assert.That(c.VisibleCount, Is.EqualTo(1));
            c.Update(new ViewRange(-10f, 0f, 10f, 16f));      // cách 3,5 > lề ra → bỏ
            Assert.That(c.VisibleCount, Is.EqualTo(0));
        }

        [Test]
        public void BigObject_IsVisibleWhenItsEdgeReachesTheView()
        {
            // Tâm cách xa 30 block nhưng bán kính 40: vẫn phải hiện. Không làm phình cửa sổ tìm của object thường.
            var x = new[] { 0f, 30f, 500f };
            var y = new[] { 5f, 5f, 5f };
            var r = new[] { 1f, 40f, 1f };
            var c = new ViewCuller(x, y, r);
            c.Update(new ViewRange(-20f, 0f, 0f, 10f));
            Assert.That(Visible(c), Is.EquivalentTo(new[] { 0, 1 }));
        }

        [Test]
        public void ExcludedAndInvalidObjects_NeverShow()
        {
            var x = new[] { 1f, 2f, float.NaN, 3f, 4f, 5f };
            var y = new[] { 1f, 1f, 1f, float.PositiveInfinity, 1f, 1f };
            var r = new[] { 1f, 1f, 1f, 1f, -1f, 1f };
            var excluded = new[] { false, true, false, false, false, false };
            var c = new ViewCuller(x, y, r, excluded);
            c.Update(new ViewRange(-100f, -100f, 100f, 100f));
            Assert.That(Visible(c), Is.EquivalentTo(new[] { 0, 5 }));
            Assert.That(c.IsVisible(1), Is.False);
            Assert.That(c.IsVisible(2), Is.False);
        }

        [Test]
        public void UnchangedView_ProducesNoEvents()
        {
            var s = Random(500, 5, 100f, 30f, 2f);
            var c = Make(s);
            var v = View(40f, 10f);
            c.Update(v);
            int n = c.VisibleCount;
            Assert.That(n, Is.GreaterThan(0));
            Assert.That(c.Entered, Is.Not.Empty);

            c.Update(v);
            Assert.That(c.VisibleCount, Is.EqualTo(n));
            Assert.That(c.Entered, Is.Empty);
            Assert.That(c.Exited, Is.Empty);
        }

        [Test]
        public void NaNView_IsIgnored()
        {
            var s = Random(300, 2, 80f, 20f, 2f);
            var c = Make(s);
            c.Update(View(30f, 8f));
            var before = Visible(c);
            c.Update(new ViewRange(float.NaN, 0f, 10f, 10f));
            Assert.That(Visible(c), Is.EquivalentTo(before));
        }

        [Test]
        public void ChangingMargins_IsAppliedOnTheNextUpdate()
        {
            var c = new ViewCuller(new[] { 0f }, new[] { 0f }, new[] { 0.5f });
            var v = new ViewRange(-30f, -5f, -5f, 5f); // cách 4,5
            c.Update(v);
            Assert.That(c.VisibleCount, Is.EqualTo(0));
            c.EnterMargin = 5f;
            c.Update(v);
            Assert.That(c.VisibleCount, Is.EqualTo(1));
        }

        [Test]
        public void UnsortedInput_Throws()
        {
            Assert.Throws<ArgumentException>(() => new ViewCuller(new[] { 2f, 1f }, new[] { 0f, 0f }, new[] { 1f, 1f }));
            Assert.Throws<ArgumentException>(() => new ViewCuller(new[] { 1f }, new[] { 0f, 0f }, new[] { 1f }));
        }

        [Test]
        public void EmptySet_IsFine()
        {
            var c = new ViewCuller(new float[0], new float[0], new float[0]);
            c.Update(View(0f, 0f));
            Assert.That(c.VisibleCount, Is.EqualTo(0));
            Assert.That(c.EstimatePeak(20f, 11f), Is.EqualTo(0));
        }

        [Test]
        public void EstimatePeak_IsAnUpperBoundOfWhatTheViewCanShow()
        {
            var s = Random(4000, 11, 300f, 80f, 2f);
            var c = Make(s);
            float w = 20f, h = 11f;
            int peak = c.EstimatePeak(w, h);

            int seen = 0;
            // Một bộ đếm đi quét cả hai chiều: hysteresis giữ lại object cũ nên đây là trường hợp đông nhất.
            for (float cx = 0f; cx < 300f; cx += 0.9f)
                for (float cy = 0f; cy < 80f; cy += 2.3f)
                {
                    c.Update(View(cx, cy, w, h));
                    seen = Math.Max(seen, c.VisibleCount);
                }
            // Và mỗi vị trí thử trên bộ đếm mới (không hysteresis).
            for (float cx = 0f; cx < 300f; cx += 3.7f)
                for (float cy = 0f; cy < 80f; cy += 2.3f)
                {
                    var probe = Make(s);
                    probe.Update(View(cx, cy, w, h));
                    seen = Math.Max(seen, probe.VisibleCount);
                }
            Assert.That(seen, Is.GreaterThan(0));
            Assert.That(peak, Is.GreaterThanOrEqualTo(seen));
        }

        [Test]
        public void EstimatePeak_UsesTheYExtent()
        {
            // 40 tầng cao, mỗi tầng 100 object: cửa sổ cao 11 chỉ chứa vài tầng, ít hơn nhiều so với đếm theo x thôi.
            int rows = 40, cols = 100;
            var x = new float[rows * cols];
            var y = new float[rows * cols];
            var r = new float[rows * cols];
            int k = 0;
            for (int col = 0; col < cols; col++)
                for (int row = 0; row < rows; row++, k++)
                {
                    x[k] = col * 0.5f;
                    y[k] = row * 2f;
                    r[k] = 0.5f;
                }
            var c = new ViewCuller(x, y, r);
            int peak = c.EstimatePeak(20f, 11f);
            Assert.That(peak, Is.LessThan(rows * cols / 3), "Y phải làm giảm chặn trên");
            c.Update(new ViewRange(5f, 20f, 25f, 31f));
            Assert.That(peak, Is.GreaterThanOrEqualTo(c.VisibleCount));
        }

        [Test]
        public void Dense20k_VisibleCountStaysSmall()
        {
            // 20.000 object dồn trong 200 block × 100 tầng: màn hình chỉ thấy một phần nhỏ.
            const int n = 20000;
            var x = new float[n];
            var y = new float[n];
            var r = new float[n];
            for (int i = 0; i < n; i++)
            {
                x[i] = 5f + (i / 100) * 1f; // đã tăng dần
                y[i] = i % 100;
                r[i] = 0.7f;
            }
            var c = new ViewCuller(x, y, r);
            int max = 0;
            for (float cx = 10f; cx < 200f; cx += 0.5f)
            {
                c.Update(View(cx, 12f, 20f, 11f));
                max = Math.Max(max, c.VisibleCount);
            }
            Assert.That(max, Is.LessThan(n / 10));
            Assert.That(c.EstimatePeak(20f, 11f), Is.GreaterThanOrEqualTo(max));
        }
    }
}
