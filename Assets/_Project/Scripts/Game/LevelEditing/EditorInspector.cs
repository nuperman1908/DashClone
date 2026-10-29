using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DashClone.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DashClone.Game
{
    /// <summary>
    /// Bảng bên phải của editor: có vùng chọn thì hiện Bảng Chỉnh (F19), thông tin object, group (F10) và tham số có kiểu
    /// (F9); không có vùng chọn thì hiện Thông tin level (F8). Sửa đi thẳng vào <see cref="LevelEditModel"/>
    /// (mỗi thao tác là một bước hoàn tác). Dựng lại khi vùng chọn hoặc nội dung đổi, trừ lúc đang gõ.
    /// </summary>
    public sealed class EditorInspector
    {
        const float RowH = 52f;
        const int Font = 21;
        const float RebuildInterval = 0.15f;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly Color Warn = new Color(1f, 0.75f, 0.3f, 1f);
        static readonly Color On = new Color(0.2f, 0.45f, 0.15f, 0.95f);
        static readonly string[] ColorPresets = { "#287DFF", "#0047C2", "#FF3366", "#7CFF4F", "#FFB300", "#B45CFF", "#151515", "#FFFFFF" };
        static readonly string[] SpeedNames = { "0.5×", "1×", "2×", "3×", "4×" };

        public event Action<IReadOnlyList<LevelObject>> FocusRequested;
        public Action<string> Toast;
        /// <summary>Tâm camera theo x (đặt điểm xuất phát tại camera).</summary>
        public Func<float> CameraX;
        /// <summary>Phần nhạc của Thông tin level (E9) do EditorController dựng.</summary>
        public Action<EditorInspector, RectTransform> BuildMusicSection;

        readonly UIFactory _f;
        readonly RectTransform _content;
        readonly List<InputField> _fields = new List<InputField>();
        readonly List<RepeatButton> _repeats = new List<RepeatButton>();
        EditorToolController _tools;
        int _shownContent = -1, _shownSelection = -1, _shownTool = -1;
        float _nudgeShown = -1f;
        float _sinceBuild;
        bool _force;
        int _infoChannel = 1; // kênh màu đang xem màu gốc trong Thông tin level
        readonly SelectFilter _filter = new SelectFilter(); // bộ lọc chọn (F21)
        int _filterPalette = -1; // nhóm palette đang làm bộ lọc loại, -1 nếu không
        int _gotoGroup = 1;

        public EditorInspector(RectTransform panel, UIFactory f)
        {
            _f = f;
            var host = UIFactory.Rect("InspectorHost", panel);
            UIFactory.Stretch(host, 8f);
            _content = f.ScrollArea(host, 8f, 4);
        }

        public UIFactory Factory => _f;
        LevelEditModel Model => _tools.Model;

        public bool Typing
        {
            get
            {
                foreach (var f in _fields) if (f != null && f.isFocused) return true;
                return false;
            }
        }

        public void Bind(EditorToolController tools)
        {
            _tools = tools;
            _force = true;
        }

        /// <summary>Buộc dựng lại ở lần Refresh tới (ví dụ sau khi nạp nhạc).</summary>
        public void Invalidate() => _force = true;

        public void Refresh(float dt)
        {
            if (_tools == null) return;
            foreach (var r in _repeats) if (r != null) r.Tick(dt);
            _sinceBuild += dt;
            int sel = SelectionKey();
            bool changed = _force || sel != _shownSelection || Model.ContentRevision != _shownContent
                           || (int)_tools.Tool != _shownTool || _tools.NudgeStep != _nudgeShown;
            if (!changed || Typing || _tools.Busy || AnyRepeatHeld()) return;
            if (!_force && sel == _shownSelection && _sinceBuild < RebuildInterval) return;
            Rebuild();
        }

        bool AnyRepeatHeld()
        {
            foreach (var r in _repeats) if (r != null && r.Held) return true;
            return false;
        }

        int SelectionKey()
        {
            unchecked
            {
                int h = Model.Selection.Count;
                foreach (var o in Model.Selection) h = h * 31 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
                return h;
            }
        }

        void Rebuild()
        {
            _force = false;
            _sinceBuild = 0f;
            _shownSelection = SelectionKey();
            _shownContent = Model.ContentRevision;
            _shownTool = (int)_tools.Tool;
            _nudgeShown = _tools.NudgeStep;
            _fields.Clear();
            _repeats.Clear();
            for (int i = _content.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(_content.GetChild(i).gameObject);

            var sel = Model.Selection;
            if (sel.Count == 0) BuildLevelInfo();
            else BuildSelection(sel);
        }

        // ------------------------------------------------------------ Phần tử dùng chung

        public Text Heading(string text)
        {
            var t = _f.Label(_content, text, 25, TextAnchor.MiddleLeft, UIFactory.Accent);
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;
            return t;
        }

        public Text Note(string text, Color? color = null, RectTransform parent = null)
        {
            var t = _f.Label(parent ?? _content, text, 18, TextAnchor.UpperLeft, color ?? new Color(1, 1, 1, 0.6f));
            var le = t.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = Mathf.Max(26f, 24f * Mathf.Ceil(text.Length / 30f) + 4f);
            return t;
        }

        /// <summary>Hàng nhiều nút không đủ chỗ cho nhãn bên trái: nhãn đứng riêng một dòng, các nút ở hàng ngay dưới.</summary>
        public RectTransform StackedRow(string label)
        {
            var l = _f.Label(_content, label, Font, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.8f));
            l.gameObject.AddComponent<LayoutElement>().preferredHeight = 30f;
            return Row(null);
        }

        public RectTransform Row(string label, float labelWidth = 150f)
        {
            var row = _f.Row(_content, RowH, 6f, false);
            if (label != null)
            {
                var l = _f.Label(row, label, Font, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.8f));
                UIFactory.Width(l, labelWidth);
            }
            return row;
        }

        public Button Btn(RectTransform row, string label, Action onClick, float width = 0f, bool active = false)
        {
            var b = _f.Button(row, label, () => onClick(), 19, RowH);
            if (width > 0f) UIFactory.Width(b, width);
            else UIFactory.Width(b, 60f, 1f);
            if (active) ((Image)b.targetGraphic).color = On;
            return b;
        }

        public RepeatButton Repeat(RectTransform row, string label, Action fire)
        {
            var b = Btn(row, label, () => { });
            var r = b.gameObject.AddComponent<RepeatButton>();
            r.Began += () => Model.BeginStroke("Nhích");
            r.Fired += fire;
            r.Ended += () => Model.EndStroke();
            _repeats.Add(r);
            return r;
        }

        public InputField Field(RectTransform row, string value, Action<string> commit, InputField.ContentType type = InputField.ContentType.Standard, float width = 0f)
        {
            var f = _f.Input(row, value, s => commit(s), type, Font, RowH);
            if (width > 0f) UIFactory.Width(f, width);
            else UIFactory.Width(f, 80f, 1f);
            _fields.Add(f);
            return f;
        }

        public InputField NumberField(RectTransform row, float value, Action<float> commit, float width = 0f)
            => Field(row, Fmt(value), s =>
            {
                if (TryNumber(s, out float v)) commit(v);
                else { Toast?.Invoke("Không phải số: " + s); _force = true; }
            }, InputField.ContentType.Standard, width);

        public static string Fmt(float v) => v.ToString("0.###", Inv);

        public static bool TryNumber(string s, out float v)
        {
            v = 0f;
            if (string.IsNullOrWhiteSpace(s)) return false;
            if (!float.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, Inv, out v)) return false;
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }

        static List<int> ParseGroups(string s)
        {
            var list = new List<int>();
            foreach (var part in s.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(part, NumberStyles.Integer, Inv, out int g)) list.Add(g);
            return list;
        }

        void ColorRow(string label, string value, Action<string> commit)
        {
            var row = Row(label);
            var swatch = _f.Panel("Swatch", row, Palette.Hex(value));
            UIFactory.Width(swatch, 40f);
            Field(row, value, s =>
            {
                string hex = s.Trim().ToUpperInvariant();
                if (!hex.StartsWith("#")) hex = "#" + hex;
                if (LevelSerializer.TryParseColor(hex, out _, out _, out _)) commit(hex);
                else { Toast?.Invoke("Màu phải có dạng #RRGGBB"); _force = true; }
            });
            var presets = _f.Row(_content, 36f, 4f);
            foreach (var hex in ColorPresets)
            {
                string h = hex;
                var b = _f.Button(presets, "", () => commit(h), 12, 36f);
                ((Image)b.targetGraphic).color = Palette.Hex(h);
                var colors = b.colors;
                colors.colorMultiplier = 1f;
                b.colors = colors;
            }
        }

        // ------------------------------------------------------------ Vùng chọn

        void BuildSelection(IReadOnlyList<LevelObject> sel)
        {
            var types = new HashSet<ObjectType>(sel.Select(o => o.Type));
            var type = sel[0].Type;
            Heading(sel.Count == 1 ? EditorPalette.DisplayName(type) : $"{sel.Count} object" + (types.Count > 1 ? $" ({types.Count} loại)" : " · " + EditorPalette.DisplayName(type)));

            BuildTransformPanel(sel);

            if (sel.Count == 1)
            {
                var o = sel[0];
                var pos = Row("Vị trí x / y");
                NumberField(pos, o.X, v => Model.SetPosition(o, v, o.Y));
                NumberField(pos, o.Y, v => Model.SetPosition(o, o.X, v));
            }
            var layer = Row("Lớp");
            int layerValue = sel[0].Layer;
            bool sameLayer = sel.All(o => o.Layer == layerValue);
            NumberField(layer, sameLayer ? layerValue : 0, v => Model.SetLayer(Mathf.RoundToInt(v)), 100f);
            if (!sameLayer) _f.Label(layer, "(khác nhau)", 17, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.5f));

            BuildGroups(sel);
            if (types.Count == 1) BuildParams(sel, type);
            Note(ParamSchema.Help(type));
            BuildSelectFilter();
        }

        void BuildTransformPanel(IReadOnlyList<LevelObject> sel)
        {
            var steps = Row("Bước nhích", 130f);
            foreach (float s in EditorToolController.NudgeSteps)
            {
                float step = s;
                Btn(steps, Fmt(s), () => _tools.NudgeStep = step, 0f, Mathf.Approximately(_tools.NudgeStep, s));
            }
            var arrows = Row(null);
            Repeat(arrows, "←", () => _tools.Nudge(-1, 0));
            Repeat(arrows, "↑", () => _tools.Nudge(0, 1));
            Repeat(arrows, "↓", () => _tools.Nudge(0, -1));
            Repeat(arrows, "→", () => _tools.Nudge(1, 0));

            var rot = Row(null);
            Btn(rot, "-90°", () => Model.RotateSelection(-90f));
            Btn(rot, "+90°", () => Model.RotateSelection(90f));
            Btn(rot, "-45°", () => Model.RotateSelection(-45f));
            Btn(rot, "+45°", () => Model.RotateSelection(45f));

            var angle = Row("Góc / lật", 130f);
            float r0 = sel[0].Rot;
            NumberField(angle, sel.All(o => Mathf.Approximately(o.Rot, r0)) ? r0 : 0f, v => Model.SetRotation(v), 90f);
            Btn(angle, "Lật X", Model.FlipSelectionX);
            Btn(angle, "Lật Y", Model.FlipSelectionY);

            if (sel.Any(o => ParamSchema.SupportsScale(o.Type)))
            {
                var scale = Row("Scale", 130f);
                var first = sel.First(o => ParamSchema.SupportsScale(o.Type));
                NumberField(scale, first.Scale, v => Model.SetScale(v), 90f);
                Btn(scale, "−", () => Model.ScaleSelection(0.8f));
                Btn(scale, "+", () => Model.ScaleSelection(1.25f));
                Btn(scale, "1", () => Model.SetScale(1f));
            }

            var ops = Row(null);
            Btn(ops, "Nhân đôi", () => Model.Duplicate());
            Btn(ops, "Sao chép", () => { Model.Copy(); Toast?.Invoke("Đã sao chép " + Model.Clipboard.Count + " object"); });
            Btn(ops, "Xóa", Model.DeleteSelection);
        }

        void BuildGroups(IReadOnlyList<LevelObject> sel)
        {
            var common = new HashSet<int>(sel[0].GroupIds);
            foreach (var o in sel) common.IntersectWith(o.GroupIds);
            bool same = sel.All(o => o.GroupIds.Length == common.Count);
            var row = Row("Group");
            Field(row, string.Join(", ", common.OrderBy(g => g)), s => Model.SetGroups(ParseGroups(s)));
            if (!same) Note("Các object có group khác nhau; ô trên chỉ hiện group chung, sửa sẽ thay toàn bộ.", Warn);
            var ops = Row(null);
            Btn(ops, "+ Group trống", () =>
            {
                int g = Model.AssignNextFreeGroup();
                Toast?.Invoke(g > 0 ? "Thêm group " + g : "Không thêm được group trống (hết ID hoặc object đã đủ " + EditorQueries.MaxGroupsPerObject + " group)");
            });
            if (common.Count > 0)
            {
                int g = common.Min();
                Btn(ops, "Chọn group " + g, () => SelectGroup(g));
            }
            BuildGoToGroup();
        }

        /// <summary>Đến group (F21): nhập ID, chọn mọi object của group và căn camera tới chúng.</summary>
        void BuildGoToGroup()
        {
            var row = Row("Đến group", 150f);
            NumberField(row, _gotoGroup, v => _gotoGroup = Mathf.Clamp(Mathf.RoundToInt(v), 1, ParamSchema.MaxGroupId), 90f);
            Btn(row, "Đến", () => SelectGroup(_gotoGroup));
            Btn(row, "Group trống", () =>
            {
                int g = Model.NextFreeGroup();
                if (g > 0) { _gotoGroup = g; _force = true; }
            });
        }

        void SelectGroup(int g)
        {
            var members = Model.SelectGroup(g);
            if (members.Count == 0) Toast?.Invoke($"Group {g} chưa có object nào");
            else FocusRequested?.Invoke(members);
        }

        /// <summary>Lọc chọn (F21): theo nhóm loại, layer, group; kết hợp với vùng chọn hiện tại bằng bốn chế độ.</summary>
        void BuildSelectFilter()
        {
            Heading("Lọc chọn");
            var kinds = StackedRow("Loại");
            for (int i = 0; i < EditorPalette.Groups.Length; i++)
            {
                int idx = i;
                string name = EditorPalette.Groups[i].Name.Split('(')[0].Trim();
                Btn(kinds, name, () =>
                {
                    _filter.Types.Clear();
                    _filterPalette = _filterPalette == idx ? -1 : idx;
                    if (_filterPalette >= 0) foreach (var t in EditorPalette.Groups[idx].Types) _filter.Types.Add(t);
                    _force = true;
                }, 0f, _filterPalette == i);
            }
            var cur = Row(null);
            if (Model.Selection.Count > 0)
                Btn(cur, "Loại đang chọn", () =>
                {
                    _filter.Types.Clear();
                    foreach (var o in Model.Selection) _filter.Types.Add(o.Type);
                    _filterPalette = -1;
                    _force = true;
                });
            if (_filter.Types.Count > 0)
                Btn(cur, "Mọi loại", () => { _filter.Types.Clear(); _filterPalette = -1; _force = true; });

            var layer = Row("Lớp (-1 = mọi)", 200f);
            NumberField(layer, _filter.Layer, v => { _filter.Layer = Mathf.Clamp(Mathf.RoundToInt(v), -1, LevelSerializer.MaxLayer); _force = true; }, 90f);
            var group = Row("Group (0 = mọi)", 200f);
            NumberField(group, _filter.Group, v => { _filter.Group = Mathf.Clamp(Mathf.RoundToInt(v), 0, ParamSchema.MaxGroupId); _force = true; }, 90f);

            var go = Row(null);
            Btn(go, "Chọn", () => ApplyFilter(SelectMode.Replace));
            Btn(go, "Thêm", () => ApplyFilter(SelectMode.Add));
            Btn(go, "Bớt", () => ApplyFilter(SelectMode.Subtract));
            Btn(go, "Thu hẹp", () => ApplyFilter(SelectMode.Within));
            if (!_filter.IsEmpty)
                Btn(go, "Xóa lọc", () =>
                {
                    _filter.Types.Clear(); _filter.Layer = -1; _filter.Group = 0; _filterPalette = -1;
                    _force = true;
                });
            Note("Chỉ tác động object sửa được (lớp không ẩn/khóa). Thu hẹp giữ lại trong vùng chọn chỉ object khớp lọc.");
        }

        void ApplyFilter(SelectMode mode)
        {
            if (_filter.IsEmpty && mode != SelectMode.Replace) { Toast?.Invoke("Chưa đặt tiêu chí lọc"); return; }
            int n = Model.SelectWhere(_filter, mode);
            Toast?.Invoke($"Đang chọn {n} object");
        }

        void BuildParams(IReadOnlyList<LevelObject> sel, ObjectType type)
        {
            var defs = ParamSchema.For(type);
            if (defs.Count == 0) return;
            Heading("Tham số");
            var o = sel[0];
            foreach (var def in defs)
            {
                var d = def;
                bool has = o.HasParam(d.Key);
                object value = has ? o.Params[d.Key] : d.Default;
                bool mixed = sel.Any(x => !Equals(x.HasParam(d.Key) ? x.Params[d.Key] : d.Default, value));
                string label = d.Label + (mixed ? " *" : "");
                switch (d.Kind)
                {
                    case ParamKind.Bool:
                    {
                        bool on = value is bool b && b;
                        var row = Row(label, 220f);
                        Btn(row, on ? "Bật" : "Tắt", () => Commit(d, !on), 0f, on);
                        if (!d.Required && has) Btn(row, "Mặc định", () => Model.ClearParam(d.Key), 120f);
                        break;
                    }
                    case ParamKind.Choice:
                    {
                        var row = d.Options.Length > 2 ? StackedRow(label) : Row(label, 150f);
                        string cur = value as string;
                        foreach (var opt in d.Options)
                        {
                            string op = opt;
                            Btn(row, op, () => Commit(d, op), 0f, op == cur);
                        }
                        break;
                    }
                    case ParamKind.Color:
                        ColorRow(label, value as string ?? "#FFFFFF", hex => Commit(d, hex));
                        break;
                    case ParamKind.Channel:
                    {
                        var row = StackedRow(label);
                        ColorChannel.TryParse(value, out int ch);
                        NumberField(row, ColorChannel.IsSpecial(ch) ? 0f : ch, v => Commit(d, (double)Mathf.RoundToInt(v)), 56f);
                        foreach (var nm in d.Options)
                        {
                            string name = nm;
                            Btn(row, name, () => Commit(d, name), 0f, ColorChannel.NameOf(ch) == name);
                        }
                        if (!d.Required && has) Btn(row, "Mặc định", () => Model.ClearParam(d.Key), 120f);
                        break;
                    }
                    case ParamKind.Group:
                    {
                        var row = Row(label, 150f);
                        int g = value is double gd ? (int)gd : 0;
                        NumberField(row, g, v => Commit(d, (double)Mathf.RoundToInt(v)), 100f);
                        Btn(row, "Chọn đích", () => SelectGroup(g));
                        if (g > 0 && EditorQueries.InGroup(Model.Level, g).Count == 0)
                            Note($"Group {g} chưa có object nào. Chọn object rồi gán group {g} cho chúng.", Warn);
                        break;
                    }
                    case ParamKind.Int:
                    {
                        var row = Row(label, 220f);
                        float n = value is double nd ? (float)nd : 0f;
                        NumberField(row, n, v => Commit(d, (double)Mathf.RoundToInt(v)));
                        if (!d.Required && has) Btn(row, "Mặc định", () => Model.ClearParam(d.Key), 120f);
                        break;
                    }
                    default:
                    {
                        var row = Row(label, 220f);
                        float f = value is double fd ? (float)fd : 0f;
                        NumberField(row, f, v => Commit(d, (double)v));
                        if (!d.Required && has) Btn(row, "Mặc định", () => Model.ClearParam(d.Key), 120f);
                        break;
                    }
                }
            }
        }

        void Commit(ParamDef d, object value)
        {
            string err = ParamSchema.Validate(d, value);
            if (err != null)
            {
                Toast?.Invoke(err);
                _force = true;
                return;
            }
            Model.SetParam(d.Key, value);
        }

        // ------------------------------------------------------------ Thông tin level (F8)

        void BuildLevelInfo()
        {
            var l = Model.Level;
            Heading("Thông tin level");
            var name = Row("Tên");
            Field(name, l.Name, s => Model.SetMeta("name", d => d.Name = UserLevelStore.Sanitize(s)));
            var author = Row("Tác giả");
            Field(author, l.Author, s => Model.SetMeta("author", d => d.Author = UserLevelStore.Sanitize(s, "")));
            ColorRow("Màu nền", l.BackgroundColor, hex => Model.SetMeta("bg", d => d.BackgroundColor = hex));
            ColorRow("Màu sàn", l.GroundColor, hex => Model.SetMeta("ground", d => d.GroundColor = hex));

            // Màu gốc của kênh màu: số 1..999 cho kênh người dùng, hoặc line/object. Object và trigger trỏ tới kênh qua tham số channel.
            var chRow = StackedRow("Kênh màu");
            NumberField(chRow, ColorChannel.IsSpecial(_infoChannel) ? 0f : _infoChannel, v =>
            {
                _infoChannel = Mathf.Clamp(Mathf.RoundToInt(v), 1, ColorChannel.MaxUser);
                _force = true;
            }, 56f);
            for (int i = 2; i < ColorChannel.SpecialIds.Length; i++)
            {
                int id = ColorChannel.SpecialIds[i];
                Btn(chRow, ColorChannel.SpecialNames[i], () => { _infoChannel = id; _force = true; }, 0f, _infoChannel == id);
            }
            int infoCh = _infoChannel;
            ColorRow("Màu kênh " + ColorChannel.NameOf(infoCh), l.BaseColorOf(infoCh), hex => Model.SetMeta("channel" + infoCh, d => d.SetBaseColor(infoCh, hex)));

            var speed = StackedRow("Tốc độ đầu");
            for (int i = 0; i < SpeedNames.Length; i++)
            {
                int s = i;
                Btn(speed, SpeedNames[i], () => Model.SetMeta("speed", d => d.StartSpeed = s), 0f, l.StartSpeed == i);
            }
            var forms = (FormKind[])Enum.GetValues(typeof(FormKind));
            for (int start = 0; start < forms.Length; start += 4)
            {
                var row = start == 0 ? StackedRow("Form đầu") : Row(null);
                for (int i = start; i < Mathf.Min(forms.Length, start + 4); i++)
                {
                    var f = forms[i];
                    Btn(row, f.ToString(), () => Model.SetMeta("form", d => d.StartForm = f), 0f, l.StartForm == f);
                }
            }
            var flags = Row("Bắt đầu", 150f);
            Btn(flags, "Mini", () => Model.SetMeta("mini", d => d.StartMini = !d.StartMini), 0f, l.StartMini);
            Btn(flags, "Trọng lực đảo", () => Model.SetMeta("gravity", d => d.StartGravityFlipped = !d.StartGravityFlipped), 0f, l.StartGravityFlipped);

            var bpm = Row("BPM");
            NumberField(bpm, l.Bpm, v => Model.SetMeta("bpm", d => d.Bpm = Mathf.Clamp(v, 40f, 300f)));

            BuildMusicSection?.Invoke(this, _content);

            Heading("Chơi thử");
            var sp = Row("Điểm xuất phát", 180f);
            if (l.Editor.HasStartPos)
            {
                _f.Label(sp, "x = " + Fmt(l.Editor.StartPosX), Font, TextAnchor.MiddleLeft);
                Btn(sp, "Bỏ", () => Model.SetMeta("startPos", d => d.Editor.HasStartPos = false), 80f);
            }
            else _f.Label(sp, "đầu level", Font, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.6f));
            var spSet = Row(null);
            Btn(spSet, "Đặt tại camera", () =>
            {
                float x = Mathf.Clamp(Mathf.Round((CameraX?.Invoke() ?? 0f) * 2f) / 2f, 0f, EditorToolController.MaxUserLength);
                Model.SetMeta("startPos", d => { d.Editor.HasStartPos = true; d.Editor.StartPosX = x; });
            });
            Note("Chơi thử bắt đầu từ điểm này (form, tốc độ, trọng lực lấy theo portal phía trước). Không dùng để xác minh.");

            Heading("Group");
            BuildGoToGroup();
            BuildSelectFilter();
            BuildLayers();
        }

        void BuildLayers()
        {
            Heading("Lớp chỉnh sửa");
            int cur = Model.CurrentLayer;
            var row = Row("Đang sửa", 150f);
            Btn(row, "−", () => Model.SetCurrentLayer(Mathf.Max(-1, cur - 1)), 60f);
            _f.Label(row, cur < 0 ? "Tất cả" : "Lớp " + cur, Font, TextAnchor.MiddleCenter);
            Btn(row, "+", () => Model.SetCurrentLayer(cur + 1), 60f);
            if (cur >= 0) Btn(row, "Tất cả", () => Model.SetCurrentLayer(-1), 100f);
            var layers = new SortedSet<int>(Model.Level.Objects.Select(o => o.Layer));
            if (cur >= 0) layers.Add(cur);
            foreach (int ly in Model.HiddenLayers) layers.Add(ly);
            foreach (int ly in Model.LockedLayers) layers.Add(ly);
            if (layers.Count > 1)
            {
                foreach (int ly in layers.Take(8))
                {
                    int lay = ly;
                    int count = Model.Level.Objects.Count(o => o.Layer == lay);
                    var r = Row($"Lớp {lay} ({count})", 180f);
                    bool hid = Model.IsLayerHidden(lay), locked = Model.IsLayerLocked(lay);
                    Btn(r, hid ? "Hiện" : "Ẩn", () => Model.SetLayerHidden(lay, !hid), 0f, hid);
                    Btn(r, locked ? "Mở khóa" : "Khóa", () => Model.SetLayerLocked(lay, !locked), 0f, locked);
                }
            }
            Note("Object mới nhận lớp đang sửa. Chọn và xóa chỉ tác động lớp đang sửa; lớp bị ẩn hoặc khóa thì bỏ qua. Lớp chỉ là dữ liệu editor.");
        }
    }
}
