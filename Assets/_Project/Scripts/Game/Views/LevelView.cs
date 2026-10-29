using System;
using System.Collections.Generic;
using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Vẽ object của level trong vùng camera, dùng pool SpriteRenderer (TECH_PLAN 6, 7):
    /// không Instantiate/Destroy lúc chơi, chỉ object chạm vùng nhìn (theo cả x và y) mới có renderer.
    /// Việc chọn object do <see cref="ViewCuller"/> làm, ở đây chỉ gắn/bỏ renderer và cập nhật hình theo danh sách đang hiện.
    /// </summary>
    public sealed class LevelView
    {
        // Phóng to bán kính bao để chứa nhịp đập (pulse) của orb/pad.
        const float RadiusSlack = 1.1f;

        readonly Transform _root;
        readonly ObjectVisuals _visuals;
        readonly Material _material;
        readonly Stack<SpriteRenderer> _free = new Stack<SpriteRenderer>();

        BakedLevel _level;
        ViewCuller _culler;
        float[] _baseX = Array.Empty<float>();
        float[] _baseY = Array.Empty<float>();
        float[] _radius = Array.Empty<float>();
        float[] _alpha = Array.Empty<float>();
        // Màu, thứ tự vẽ, tốc độ quay của từng object: theo loại, trang trí lấy từ tham số color / z / spin.
        Color[] _tint = Array.Empty<Color>();
        // Slot kênh màu của object trong Channels (-1 = không theo kênh nào, dùng _tint); màu kênh đè lên màu RGB của _tint, giữ alpha.
        int[] _chan = Array.Empty<int>();
        // Màu và trọng số nháy tạm của từng object (Pulse theo group), 0 = không nháy.
        Color[] _pulseC = Array.Empty<Color>();
        float[] _pulseW = Array.Empty<float>();
        int[] _order = Array.Empty<int>();
        float[] _spin = Array.Empty<float>();
        SpriteRenderer[] _active = Array.Empty<SpriteRenderer>();
        bool _showEditorOnly;
        bool _binding;
        int _activeCount;
        int _created;
        int _poolMisses;

        public LevelView(Transform parent, ObjectVisuals visuals, Material material)
        {
            _root = new GameObject("LevelObjects").transform;
            _root.SetParent(parent, false);
            _visuals = visuals;
            _material = material;
        }

        /// <summary>Số renderer đang dùng (object tĩnh trong vùng nhìn + object động đang hiện).</summary>
        public int ActiveCount => _activeCount;
        /// <summary>Số object tĩnh mà bộ cắt đang coi là hiện (kể cả loại bị ẩn hoặc không có hình).</summary>
        public int VisibleCount => _culler != null ? _culler.VisibleCount : 0;
        /// <summary>Tổng renderer đã tạo (đang dùng + còn rảnh).</summary>
        public int PoolSize => _created;
        /// <summary>Số lần phải tạo renderer mới lúc chơi vì pool tạo sẵn không đủ; mong đợi luôn bằng 0.</summary>
        public int PoolMisses => _poolMisses;

        /// <summary>Màu hiện tại của các kênh màu; <see cref="TriggerEffects"/> điều khiển, object có tham số channel đọc từ đây.</summary>
        public ColorChannelState Channels { get; } = new ColorChannelState();

        /// <summary>
        /// Gắn level mới và tạo sẵn renderer cho số object nhiều nhất có thể cùng nằm trong vùng nhìn
        /// <paramref name="viewWidth"/> × <paramref name="viewHeight"/> (không cấp phát lúc chơi).
        /// </summary>
        public void Bind(BakedLevel level, float viewWidth, float viewHeight)
        {
            ReleaseAll();
            _level = level;
            int n = level.Count;
            _active = new SpriteRenderer[n];
            _baseX = new float[n];
            _baseY = new float[n];
            _radius = new float[n];
            _alpha = new float[n];
            for (int i = 0; i < n; i++) _alpha[i] = 1f;
            _tint = new Color[n];
            _chan = new int[n];
            _pulseC = new Color[n];
            _pulseW = new float[n];
            Channels.Reset(level.Source);
            _order = new int[n];
            _spin = new float[n];
            var cx = new float[n];
            var cy = new float[n];
            var excluded = new bool[n];
            for (int i = 0; i < n; i++)
            {
                var type = level.Objects[i].Type;
                _chan[i] = -1;
                cx[i] = level.Objects[i].X;
                cy[i] = level.Objects[i].Y;
                // Object động tự xét vùng nhìn theo vị trí hiện tại; loại không có hình thì không cần renderer.
                excluded[i] = level.IsDynamic[i] || !_visuals.Has(type);
                if (!_visuals.Has(type)) continue;
                ref readonly var def = ref _visuals.Get(type);
                var src = level.Source.Objects[level.Objects[i].SourceIndex];
                _radius[i] = BoundRadius(def, src);
                _tint[i] = def.Color;
                _order[i] = def.Order;
                _spin[i] = def.SpinDegPerSec;
                if (ParamSchema.SupportsChannel(type) && ColorChannel.TryRead(src, out int channel))
                    _chan[i] = Channels.SlotOf(channel);
                if (!ObjectRegistry.IsDecoration(type)) continue;
                if (src.Params == null) continue;
                string hex = src.GetString("color", null);
                if (hex != null && LevelSerializer.TryParseColor(hex, out float r, out float g, out float b))
                    _tint[i] = new Color(r, g, b, def.Color.a);
                _order[i] = ObjectVisuals.DecoOrder(src.GetString("z", ObjectRegistry.DefaultDecoLayer));
                _spin[i] = src.GetFloat("spin", def.SpinDegPerSec);
            }
            _culler = new ViewCuller(cx, cy, _radius, excluded);

            int peak = _culler.EstimatePeak(viewWidth, viewHeight);
            foreach (var dyn in level.DynamicByCategory) peak += dyn.Length;
            _binding = true;
            for (int i = _free.Count; i < peak; i++)
            {
                var sr = Create();
                sr.gameObject.SetActive(false);
                _free.Push(sr);
            }
            _binding = false;
            _poolMisses = 0;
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

        public void UpdateWindow(in ViewRange view, GameSimulation sim, float time)
        {
            if (_level == null) return;
            _culler.Update(view);
            var exited = _culler.Exited;
            for (int k = 0; k < exited.Count; k++) Release(exited[k]);

            float pulse = 1f + 0.08f * Mathf.Sin(time * 6f);
            // Chỉ duyệt object đang hiện: chi phí theo số object trong màn hình, không theo cả level.
            var visible = _culler.Visible;
            int count = _culler.VisibleCount;
            for (int k = 0; k < count; k++)
            {
                int i = visible[k];
                if (sim != null && sim.IsHidden(i)) { Release(i); continue; }
                if (_active[i] == null) Acquire(i);
                AnimateOne(i, sim, time, pulse);
            }

            // Object bị trigger Move: vị trí thay đổi, nên xét vùng nhìn theo vị trí hiện tại (cùng lề vào/ra với bộ cắt).
            var enter = view.Expanded(_culler.EnterMargin);
            var keep = view.Expanded(Math.Max(_culler.EnterMargin, _culler.ExitMargin));
            for (int c = 0; c < _level.DynamicByCategory.Length; c++)
            {
                var dyn = _level.DynamicByCategory[c];
                for (int d = 0; d < dyn.Length; d++)
                {
                    int i = dyn[d];
                    float ox = sim != null ? sim.OffsetX(i) : 0f;
                    float oy = sim != null ? sim.OffsetY(i) : 0f;
                    ref readonly var obj = ref _level.Objects[i];
                    var rect = _active[i] != null ? keep : enter;
                    // Trigger Scale phóng hình vẽ tới 16 lần nên bán kính cắt cũng nở theo.
                    float radius = sim != null ? _radius[i] * Mathf.Max(1f, sim.ScaleOf(i)) : _radius[i];
                    bool visibleNow = rect.Overlaps(obj.X + ox, obj.Y + oy, radius) && !(sim != null && sim.IsHidden(i));
                    if (!visibleNow) { Release(i); continue; }
                    if (_active[i] == null) Acquire(i);
                    if (_active[i] == null) continue;
                    if (sim != null)
                        _active[i].transform.localPosition = new Vector3(_baseX[i] + ox, _baseY[i] + oy, 0f);
                    AnimateOne(i, sim, time, pulse);
                    if (sim != null) ApplyMotion(i, sim, time);
                }
            }
        }

        /// <summary>Độ trong suốt của object (trigger Alpha), 1 = bình thường.</summary>
        public void SetAlpha(int index, float alpha)
        {
            if (index >= 0 && index < _alpha.Length) _alpha[index] = Mathf.Clamp01(alpha);
        }

        public float GetAlpha(int index) => index >= 0 && index < _alpha.Length ? _alpha[index] : 1f;

        /// <summary>Nháy màu tạm lên object (Pulse theo group): pha <paramref name="color"/> vào màu gốc với trọng số 0..1.</summary>
        public void SetPulse(int index, Color color, float weight)
        {
            if (index < 0 || index >= _pulseW.Length) return;
            _pulseC[index] = color;
            _pulseW[index] = Mathf.Clamp01(weight);
        }

        public void ClearPulses() => Array.Clear(_pulseW, 0, _pulseW.Length);

        /// <summary>Màu của object: màu kênh hiện tại (nếu có) với alpha của loại, không thì màu cố định; rồi pha màu nháy.</summary>
        Color TintOf(int i)
        {
            int slot = _chan[i];
            Color t;
            if (slot < 0) t = _tint[i];
            else
            {
                var c = Channels.Get(slot);
                t = new Color(c.R, c.G, c.B, _tint[i].a);
            }
            float w = _pulseW[i];
            if (w <= 0f) return t;
            var p = _pulseC[i];
            return new Color(Mathf.Lerp(t.r, p.r, w), Mathf.Lerp(t.g, p.g, w), Mathf.Lerp(t.b, p.b, w), t.a);
        }

        void Release(int i)
        {
            var sr = _active[i];
            if (sr == null) return;
            sr.gameObject.SetActive(false);
            _free.Push(sr);
            _active[i] = null;
            _activeCount--;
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
            var tint = TintOf(i);
            sr.color = _alpha[i] >= 1f ? tint : tint.WithAlpha(tint.a * _alpha[i]);
            sr.sortingOrder = _order[i];

            Vector2 world = Pose(sr.transform, def, src);
            _baseX[i] = world.x;
            _baseY[i] = world.y;
            _active[i] = sr;
            _activeCount++;
        }

        /// <summary>Kích thước và lệch tâm cục bộ của sprite (trước scale/xoay); khối có hitbox ghi đè thì theo hitbox.</summary>
        static void Geometry(in VisualDef def, LevelObject src, out Vector2 size, out Vector2 offset)
        {
            size = def.Size;
            offset = def.Offset;
            // Khối có hitbox ghi đè (level nhập từ GD) vẽ đúng bằng hitbox: thanh mỏng, nửa khối...
            if (src.Type == ObjectType.Block && src.Params != null && src.HasParam(LevelBaker.HitboxWidthParam))
            {
                size = new Vector2(src.GetFloat(LevelBaker.HitboxWidthParam, 1f), src.GetFloat(LevelBaker.HitboxHeightParam, 1f));
                offset = new Vector2(src.GetFloat(LevelBaker.HitboxOffsetXParam, 0f), src.GetFloat(LevelBaker.HitboxOffsetYParam, 0f));
            }
        }

        /// <summary>
        /// Bán kính hình tròn tâm (X, Y) của object chứa trọn sprite ở mọi góc xoay: nửa đường chéo cộng lệch tâm,
        /// có dư cho nhịp đập của orb/pad. Dùng để cắt theo vùng nhìn.
        /// </summary>
        static float BoundRadius(in VisualDef def, LevelObject src)
        {
            Geometry(def, src, out var size, out var offset);
            float scale = src.Scale <= 0f ? 1f : src.Scale;
            float r = (0.5f * size.magnitude + offset.magnitude) * scale;
            // Orb/pad đập theo def.Size.x, không theo scale của object.
            if (def.Pulse) r = Mathf.Max(r, 0.5f * Mathf.Sqrt(2f) * def.Size.x * 1.08f);
            return r * RadiusSlack;
        }

        /// <summary>Đặt vị trí, góc, scale của sprite theo object (dùng chung với bản mờ của cọ trong editor).</summary>
        public static Vector2 Pose(Transform t, in VisualDef def, LevelObject src)
        {
            float scale = src.Scale <= 0f ? 1f : src.Scale;
            Geometry(def, src, out var size, out var offset);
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
            _created++;
            if (!_binding) _poolMisses++;
            return sr;
        }

        void AnimateOne(int i, GameSimulation sim, float time, float pulse)
        {
            var sr = _active[i];
            if (sr == null) return;
            var type = _level.Objects[i].Type;
            ref readonly var def = ref _visuals.Get(type);
            float a = _alpha[i];
            var tint = TintOf(i);
            if (!def.Pulse) sr.color = a >= 1f ? tint : tint.WithAlpha(tint.a * a);
            if (_spin[i] != 0f)
                sr.transform.localRotation = Quaternion.Euler(0f, 0f, _spin[i] * time - _level.Source.Objects[_level.Objects[i].SourceIndex].Rot);
            if (def.Pulse)
            {
                bool used = sim != null && sim.IsActivated(0, i) && !_level.Objects[i].Multi;
                float s = (used ? 0.7f : pulse) * def.Size.x;
                sr.transform.localScale = new Vector3(s, s, 1f);
                sr.color = tint.WithAlpha((used ? 0.3f : def.Color.a) * a);
            }
        }

        /// <summary>
        /// Áp xoay và phóng của trigger Rotate/Scale lên sprite (chạy sau <see cref="AnimateOne"/>).
        /// Xoay quanh tâm object (x, y), lệch tâm cục bộ của sprite xoay và nở theo; góc sim ngược chiều kim đồng hồ.
        /// </summary>
        void ApplyMotion(int i, GameSimulation sim, float time)
        {
            float rot = sim.RotationOf(i), sc = sim.ScaleOf(i);
            if (rot == 0f && sc == 1f) return;
            var sr = _active[i];
            if (sr == null) return;
            var src = _level.Source.Objects[_level.Objects[i].SourceIndex];
            var t = sr.transform;

            float c = Mathf.Cos(rot), s = Mathf.Sin(rot);
            float dx = _baseX[i] - src.X, dy = _baseY[i] - src.Y;
            t.localPosition = new Vector3(src.X + sim.OffsetX(i) + (dx * c - dy * s) * sc,
                                          src.Y + sim.OffsetY(i) + (dx * s + dy * c) * sc, 0f);

            if (rot != 0f)
                t.localRotation = Quaternion.Euler(0f, 0f, (_spin[i] != 0f ? _spin[i] * time : 0f) - src.Rot + rot * Mathf.Rad2Deg);

            if (sc == 1f) return;
            ref readonly var def = ref _visuals.Get(_level.Objects[i].Type);
            if (def.Pulse)
            {
                var cur = t.localScale;
                t.localScale = new Vector3(cur.x * sc, cur.y * sc, 1f);
                return;
            }
            Geometry(def, src, out var size, out _);
            float k = (src.Scale <= 0f ? 1f : src.Scale) * sc;
            t.localScale = new Vector3(size.x * k * (src.FlipX ? -1f : 1f), size.y * k * (src.FlipY ? -1f : 1f), 1f);
        }

        public void ReleaseAll()
        {
            for (int i = 0; i < _active.Length; i++) Release(i);
        }
    }
}
