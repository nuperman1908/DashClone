using System;
using System.Collections.Generic;
using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Vẽ object của level theo cửa sổ camera, dùng pool SpriteRenderer (TECH_PLAN 6, 7):
    /// không Instantiate/Destroy lúc chơi, chỉ object trong vùng nhìn thấy mới có renderer.
    /// </summary>
    public sealed class LevelView
    {
        const float Margin = 4f;

        readonly Transform _root;
        readonly ObjectVisuals _visuals;
        readonly Material _material;
        readonly Stack<SpriteRenderer> _free = new Stack<SpriteRenderer>();

        BakedLevel _level;
        float[] _minX = Array.Empty<float>();
        float[] _baseX = Array.Empty<float>();
        float[] _baseY = Array.Empty<float>();
        float[] _alpha = Array.Empty<float>();
        // Màu, thứ tự vẽ, tốc độ quay của từng object: theo loại, trang trí lấy từ tham số color / z / spin.
        Color[] _tint = Array.Empty<Color>();
        int[] _order = Array.Empty<int>();
        float[] _spin = Array.Empty<float>();
        SpriteRenderer[] _active = Array.Empty<SpriteRenderer>();
        int _lo, _hi; // [lo, hi) đang có renderer
        bool _showEditorOnly;

        public LevelView(Transform parent, ObjectVisuals visuals, Material material)
        {
            _root = new GameObject("LevelObjects").transform;
            _root.SetParent(parent, false);
            _visuals = visuals;
            _material = material;
        }

        public int ActiveCount => _hi - _lo;

        /// <summary>Gắn level mới và tạo sẵn đủ renderer cho cửa sổ đông object nhất (không cấp phát lúc chơi).</summary>
        public void Bind(BakedLevel level, float viewWidth)
        {
            ReleaseAll();
            _level = level;
            int n = level.Count;
            _active = new SpriteRenderer[n];
            _minX = new float[n];
            _baseX = new float[n];
            _baseY = new float[n];
            _alpha = new float[n];
            for (int i = 0; i < n; i++) _alpha[i] = 1f;
            _tint = new Color[n];
            _order = new int[n];
            _spin = new float[n];
            for (int i = 0; i < n; i++)
            {
                var type = level.Objects[i].Type;
                if (!_visuals.Has(type)) continue;
                ref readonly var def = ref _visuals.Get(type);
                _tint[i] = def.Color;
                _order[i] = def.Order;
                _spin[i] = def.SpinDegPerSec;
                if (!ObjectRegistry.IsDecoration(type)) continue;
                var src = level.Source.Objects[level.Objects[i].SourceIndex];
                if (src.Params == null) continue;
                string hex = src.GetString("color", null);
                if (hex != null && LevelSerializer.TryParseColor(hex, out float r, out float g, out float b))
                    _tint[i] = new Color(r, g, b, def.Color.a);
                _order[i] = ObjectVisuals.DecoOrder(src.GetString("z", ObjectRegistry.DefaultDecoLayer));
                _spin[i] = src.GetFloat("spin", def.SpinDegPerSec);
            }
            // Object sắp theo x tâm; cửa sổ dùng x tâm cộng lề đủ lớn cho object to (cưa, portal).
            for (int i = 0; i < n; i++)
                _minX[i] = level.Objects[i].X;
            _lo = _hi = 0;

            float window = viewWidth + 2f * (Margin + 2f);
            int peak = 0;
            for (int a = 0, b = 0; a < n; a++)
            {
                while (b < n && _minX[b] <= _minX[a] + window) b++;
                peak = Math.Max(peak, b - a);
            }
            foreach (var dyn in level.DynamicByCategory) peak += dyn.Length;
            for (int i = _free.Count; i < peak; i++)
            {
                var sr = Create();
                sr.gameObject.SetActive(false);
                _free.Push(sr);
            }
        }

        /// <summary>Hiện khối đặc biệt (chế độ hitbox/debug).</summary>
        public bool ShowEditorOnly
        {
            get => _showEditorOnly;
            set
            {
                if (_showEditorOnly == value) return;
                _showEditorOnly = value;
                ReleaseAll();
            }
        }

        public void UpdateWindow(float viewMinX, float viewMaxX, GameSimulation sim, float time)
        {
            if (_level == null) return;
            float scaleMargin = Margin + 2f;
            int lo = LowerBound(viewMinX - scaleMargin);
            int hi = LowerBound(viewMaxX + scaleMargin);

            if (lo >= _hi || hi <= _lo)
            {
                ReleaseRange(_lo, _hi);
                _lo = _hi = lo;
            }
            else
            {
                if (lo > _lo) ReleaseRange(_lo, lo);
                if (hi < _hi) ReleaseRange(hi, _hi);
            }
            for (int i = lo; i < hi; i++)
            {
                if (_level.IsDynamic[i]) continue; // object động được xử lý riêng bên dưới
                bool hidden = sim != null && sim.IsHidden(i);
                if (hidden) Release(i);
                else if (_active[i] == null) Acquire(i);
            }
            _lo = lo;
            _hi = Math.Max(lo, hi);

            // Object bị trigger Move: vị trí thay đổi, nên xét cửa sổ theo vị trí hiện tại.
            for (int c = 0; c < _level.DynamicByCategory.Length; c++)
            {
                var dyn = _level.DynamicByCategory[c];
                for (int d = 0; d < dyn.Length; d++)
                {
                    int i = dyn[d];
                    float x = _minX[i] + (sim != null ? sim.OffsetX(i) : 0f);
                    bool visible = x >= viewMinX - scaleMargin && x <= viewMaxX + scaleMargin && !(sim != null && sim.IsHidden(i));
                    if (!visible) Release(i);
                    else if (_active[i] == null) Acquire(i);
                    if (_active[i] != null && sim != null)
                        _active[i].transform.localPosition = new Vector3(_baseX[i] + sim.OffsetX(i), _baseY[i] + sim.OffsetY(i), 0f);
                }
            }

            Animate(sim, time);
        }

        /// <summary>Độ trong suốt của object (trigger Alpha), 1 = bình thường.</summary>
        public void SetAlpha(int index, float alpha)
        {
            if (index >= 0 && index < _alpha.Length) _alpha[index] = Mathf.Clamp01(alpha);
        }

        public float GetAlpha(int index) => index >= 0 && index < _alpha.Length ? _alpha[index] : 1f;

        void Release(int i)
        {
            var sr = _active[i];
            if (sr == null) return;
            sr.gameObject.SetActive(false);
            _free.Push(sr);
            _active[i] = null;
        }

        int LowerBound(float x)
        {
            int a = 0, b = _minX.Length;
            while (a < b)
            {
                int m = (a + b) >> 1;
                if (_minX[m] < x) a = m + 1;
                else b = m;
            }
            return a;
        }

        void Acquire(int i)
        {
            ref readonly var obj = ref _level.Objects[i];
            if (!_visuals.Has(obj.Type)) return;
            ref readonly var def = ref _visuals.Get(obj.Type);
            if (def.EditorOnly && !_showEditorOnly) return;

            var src = _level.Source.Objects[obj.SourceIndex];
            var sr = _free.Count > 0 ? _free.Pop() : Create();
            sr.gameObject.SetActive(true);
            sr.sprite = def.Sprite;
            // Áp ngay độ mờ hiện tại (trigger Alpha), kể cả khi object được Move kéo vào màn hình.
            sr.color = _alpha[i] >= 1f ? _tint[i] : _tint[i].WithAlpha(_tint[i].a * _alpha[i]);
            sr.sortingOrder = _order[i];

            Vector2 world = Pose(sr.transform, def, src);
            _baseX[i] = world.x;
            _baseY[i] = world.y;
            _active[i] = sr;
        }

        /// <summary>Đặt vị trí, góc, scale của sprite theo object (dùng chung với bản mờ của cọ trong editor).</summary>
        public static Vector2 Pose(Transform t, in VisualDef def, LevelObject src)
        {
            float scale = src.Scale <= 0f ? 1f : src.Scale;
            Vector2 size = def.Size, offset = def.Offset;
            // Khối có hitbox ghi đè (level nhập từ GD) vẽ đúng bằng hitbox: thanh mỏng, nửa khối...
            if (src.Type == ObjectType.Block && src.Params != null && src.HasParam(LevelBaker.HitboxWidthParam))
            {
                size = new Vector2(src.GetFloat(LevelBaker.HitboxWidthParam, 1f), src.GetFloat(LevelBaker.HitboxHeightParam, 1f));
                offset = new Vector2(src.GetFloat(LevelBaker.HitboxOffsetXParam, 0f), src.GetFloat(LevelBaker.HitboxOffsetYParam, 0f));
            }
            // Lệch tâm cục bộ xoay cùng object (góc trong level theo chiều kim đồng hồ).
            var off = new Vector2(src.FlipX ? -offset.x : offset.x, src.FlipY ? -offset.y : offset.y) * scale;
            var rot = Quaternion.Euler(0f, 0f, -src.Rot);
            Vector2 world = new Vector2(src.X, src.Y) + (Vector2)(rot * off);
            t.localPosition = new Vector3(world.x, world.y, 0f);
            t.localRotation = rot;
            t.localScale = new Vector3(size.x * scale * (src.FlipX ? -1f : 1f), size.y * scale * (src.FlipY ? -1f : 1f), 1f);
            return world;
        }

        SpriteRenderer Create()
        {
            var go = new GameObject("Obj");
            go.transform.SetParent(_root, false);
            var sr = go.AddComponent<SpriteRenderer>();
            if (_material != null) sr.sharedMaterial = _material;
            return sr;
        }

        void Animate(GameSimulation sim, float time)
        {
            float pulse = 1f + 0.08f * Mathf.Sin(time * 6f);
            for (int i = _lo; i < _hi; i++)
                AnimateOne(i, sim, time, pulse);
            // Object động có x gốc ngoài [lo, hi) nhưng đang hiện (Move kéo vào màn hình): vẫn phải cập nhật
            // độ mờ, màu, quay. Object động trong [lo, hi) đã được xử lý ở vòng trên.
            for (int c = 0; c < _level.DynamicByCategory.Length; c++)
            {
                var dyn = _level.DynamicByCategory[c];
                for (int d = 0; d < dyn.Length; d++)
                {
                    int i = dyn[d];
                    if (i < _lo || i >= _hi) AnimateOne(i, sim, time, pulse);
                }
            }
        }

        void AnimateOne(int i, GameSimulation sim, float time, float pulse)
        {
            var sr = _active[i];
            if (sr == null) return;
            var type = _level.Objects[i].Type;
            ref readonly var def = ref _visuals.Get(type);
            float a = _alpha[i];
            var tint = _tint[i];
            if (!def.Pulse) sr.color = a >= 1f ? tint : tint.WithAlpha(tint.a * a);
            if (_spin[i] != 0f)
                sr.transform.localRotation = Quaternion.Euler(0f, 0f, _spin[i] * time - _level.Source.Objects[_level.Objects[i].SourceIndex].Rot);
            if (def.Pulse)
            {
                bool used = sim != null && sim.IsActivated(0, i) && !_level.Objects[i].Multi;
                float s = (used ? 0.7f : pulse) * def.Size.x;
                sr.transform.localScale = new Vector3(s, s, 1f);
                sr.color = def.Color.WithAlpha((used ? 0.3f : def.Color.a) * a);
            }
        }

        void ReleaseRange(int from, int to)
        {
            for (int i = from; i < to; i++)
            {
                var sr = _active[i];
                if (sr == null) continue;
                sr.gameObject.SetActive(false);
                _free.Push(sr);
                _active[i] = null;
            }
        }

        public void ReleaseAll()
        {
            ReleaseRange(0, _active.Length);
            _lo = _hi = 0;
        }
    }
}
