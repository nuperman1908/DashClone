using System;
using System.Collections.Generic;
using DashClone.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DashClone.Game
{
    /// <summary>
    /// Palette của editor (FDD F3, 6.1): ô tìm kiếm, tab theo nhóm của <see cref="EditorPalette"/>, lưới ô có sprite thật
    /// từ <see cref="ObjectVisuals"/>. Chỉ phát sự kiện chọn cọ.
    /// </summary>
    public sealed class EditorPaletteView
    {
        const int TabColumns = 4;
        const float TabHeight = 44f;
        const float TabSpacing = 4f;
        static readonly Color Selected = new Color(0.2f, 0.45f, 0.15f, 0.95f);
        static readonly Color TabOn = new Color(0.16f, 0.3f, 0.55f, 0.95f);

        public event Action<ObjectType> BrushChosen;
        /// <summary>Con trỏ đang ở trên ô nào (để thanh dưới hiện tên); None nếu không.</summary>
        public ObjectType Hovered { get; private set; }

        readonly UIFactory _f;
        readonly ObjectVisuals _visuals;
        readonly RectTransform _grid;
        readonly List<Image> _tabs = new List<Image>();
        readonly Dictionary<ObjectType, Image> _tiles = new Dictionary<ObjectType, Image>();
        readonly InputField _search;
        int _tab;
        ObjectType _brush = ObjectType.None;

        public EditorPaletteView(RectTransform panel, UIFactory f, ObjectVisuals visuals)
        {
            _f = f;
            _visuals = visuals;
            var col = UIFactory.Rect("PaletteColumn", panel);
            UIFactory.Stretch(col, 8f);
            var v = f.Column(col, 8f);
            v.childForceExpandHeight = false;

            var title = f.Label(col, "Palette", 26, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.8f));
            title.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;
            _search = f.Input(col, "", null, InputField.ContentType.Standard, 22, 50f, "Tìm object…");
            _search.onValueChanged.AddListener(_ => Rebuild());

            var tabs = UIFactory.Rect("Tabs", col);
            var tg = tabs.gameObject.AddComponent<GridLayoutGroup>();
            tg.cellSize = new Vector2(84f, TabHeight);
            tg.spacing = new Vector2(TabSpacing, TabSpacing);
            tg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            tg.constraintCount = TabColumns;
            // Tab "Tất cả" + một tab mỗi nhóm của EditorPalette.Groups (nhãn lấy từ Group.Tab nên không lệch với dữ liệu).
            int tabCount = EditorPalette.Groups.Length + 1;
            int rows = (tabCount + TabColumns - 1) / TabColumns;
            tabs.gameObject.AddComponent<LayoutElement>().preferredHeight = rows * TabHeight + (rows - 1) * TabSpacing;
            for (int i = 0; i < tabCount; i++)
            {
                int tab = i;
                string name = i == 0 ? "Tất cả" : EditorPalette.Groups[i - 1].Tab;
                var b = f.Button(tabs, name, () => { _tab = tab; Rebuild(); }, 17, TabHeight);
                _tabs.Add((Image)b.targetGraphic);
            }

            var scrollHost = UIFactory.Rect("TilesHost", col);
            var le = scrollHost.gameObject.AddComponent<LayoutElement>();
            le.flexibleHeight = 1f;
            le.minHeight = 200f;
            var content = f.ScrollArea(scrollHost, 0f);
            // ScrollArea dựng cột; lưới ô nằm trong một hàng của cột đó.
            _grid = UIFactory.Rect("Grid", content);
            var gg = _grid.gameObject.AddComponent<GridLayoutGroup>();
            gg.cellSize = new Vector2(108f, 118f);
            gg.spacing = new Vector2(6f, 6f);
            gg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gg.constraintCount = 3;
            Rebuild();
        }

        public bool SearchFocused => _search.isFocused;

        void Rebuild()
        {
            for (int i = _grid.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(_grid.GetChild(i).gameObject);
            _tiles.Clear();
            Hovered = ObjectType.None;
            bool searching = !string.IsNullOrWhiteSpace(_search.text);
            IEnumerable<ObjectType> types = searching ? EditorPalette.Search(_search.text)
                : _tab == 0 ? EditorPalette.All : EditorPalette.Groups[_tab - 1].Types;
            foreach (var t in types) AddTile(t);
            for (int i = 0; i < _tabs.Count; i++) _tabs[i].color = !searching && i == _tab ? TabOn : UIFactory.ButtonColor;
            var b = _brush;
            _brush = ObjectType.None;
            Refresh(b);
        }

        void AddTile(ObjectType t)
        {
            var tile = _f.Panel("Tile " + t, _grid, UIFactory.ButtonColor);
            var btn = tile.gameObject.AddComponent<Button>();
            btn.targetGraphic = tile;
            btn.onClick.AddListener(() => BrushChosen?.Invoke(t));
            var hover = tile.gameObject.AddComponent<HoverReporter>();
            hover.Enter = () => Hovered = t;
            hover.Exit = () => { if (Hovered == t) Hovered = ObjectType.None; };

            if (_visuals.Has(t))
            {
                ref readonly var def = ref _visuals.Get(t);
                var icon = _f.Panel("Icon", tile.transform, def.Color.a < 0.5f ? def.Color.WithAlpha(0.8f) : def.Color);
                icon.sprite = def.Sprite;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                var rt = icon.rectTransform;
                rt.anchorMin = new Vector2(0.15f, 0.34f);
                rt.anchorMax = new Vector2(0.85f, 0.94f);
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                // Sprite rất mảnh (cột kết thúc) vẫn thấy được.
                if (t == ObjectType.FinishLine) { icon.preserveAspect = false; rt.anchorMin = new Vector2(0.45f, 0.34f); rt.anchorMax = new Vector2(0.55f, 0.94f); }
                if (EditorQueries.IsSlope(t) || t == ObjectType.Slab || t == ObjectType.SpikeSmall) icon.preserveAspect = false;
            }
            var label = _f.Label(tile.transform, EditorPalette.DisplayName(t), 15, TextAnchor.LowerCenter, new Color(1, 1, 1, 0.85f));
            label.rectTransform.anchorMin = new Vector2(0f, 0f);
            label.rectTransform.anchorMax = new Vector2(1f, 0.34f);
            label.rectTransform.offsetMin = new Vector2(2f, 2f);
            label.rectTransform.offsetMax = new Vector2(-2f, 0f);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 10;
            label.resizeTextMaxSize = 15;
            _tiles[t] = tile;
        }

        /// <summary>Tô ô của cọ hiện tại; chỉ đổi màu khi cọ đổi.</summary>
        public void Refresh(ObjectType brush)
        {
            if (brush == _brush) return;
            if (_tiles.TryGetValue(_brush, out var old)) old.color = UIFactory.ButtonColor;
            _brush = brush;
            if (_tiles.TryGetValue(brush, out var cur)) cur.color = Selected;
        }
    }

    /// <summary>Báo con trỏ vào/ra một phần tử UI (gợi ý tên ô palette).</summary>
    public sealed class HoverReporter : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        public Action Enter, Exit;
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) => Enter?.Invoke();
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) => Exit?.Invoke();
    }
}
