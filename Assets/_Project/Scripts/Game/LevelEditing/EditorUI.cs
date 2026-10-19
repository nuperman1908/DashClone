using System;
using System.Collections.Generic;
using DashClone.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DashClone.Game
{
    /// <summary>
    /// Giao diện tối thiểu của editor trong game ở E3 (FDD 6.1): thanh trên (thoát, tên, hoàn tác, công cụ, cọ, snap, lưu),
    /// thanh trạng thái dưới và hộp thoại "Lưu / Bỏ / Hủy". Palette, inspector, lớp phủ đầy đủ thuộc E4.
    /// Dựng bằng <see cref="UIFactory"/> như <see cref="GameUI"/>; không chứa logic, chỉ phát sự kiện.
    /// </summary>
    public sealed class EditorUI
    {
        public event Action ExitClicked;
        public event Action SaveClicked;
        public event Action UndoClicked;
        public event Action RedoClicked;
        public event Action<EditorTool> ToolClicked;
        public event Action<int> BrushStepClicked;
        public event Action SnapClicked;
        public event Action ConfirmSave;
        public event Action ConfirmDiscard;

        const float BarHeight = 96f;
        const float StatusHeight = 52f;
        static readonly Color ActiveTool = new Color(0.2f, 0.45f, 0.15f, 0.95f);

        readonly UIFactory _f;
        readonly RectTransform _root;
        readonly RectTransform _dialog;
        readonly Dictionary<EditorTool, Image> _toolImages = new Dictionary<EditorTool, Image>();
        readonly List<RaycastResult> _hits = new List<RaycastResult>();
        PointerEventData _pointer;
        EventSystem _pointerOwner;
        Text _name, _brush, _snap, _status, _hint;
        Button _undo, _redo;
        string _lastStatus;

        public bool Visible => _root.gameObject.activeSelf;
        public bool DialogOpen => _dialog.gameObject.activeSelf;

        public EditorUI(Transform parent, UIFactory factory)
        {
            _f = factory;
            var canvasGo = new GameObject("EditorUI", typeof(RectTransform));
            canvasGo.transform.SetParent(parent, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 90; // dưới GameUI (100) để thông báo của GameUI vẫn hiện trên cùng
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)canvasGo.transform;

            BuildTopBar();
            BuildStatusBar();
            _dialog = BuildDialog();
            _dialog.gameObject.SetActive(false);
            _root.gameObject.SetActive(false);
        }

        public void SetVisible(bool on)
        {
            if (!on) _dialog.gameObject.SetActive(false);
            _root.gameObject.SetActive(on);
            _lastStatus = null;
        }

        // ------------------------------------------------------------ Dựng

        RectTransform Bar(string name, bool top, float height)
        {
            var img = _f.Panel(name, _root, new Color(0.04f, 0.05f, 0.09f, 0.9f));
            var rt = img.rectTransform;
            rt.anchorMin = new Vector2(0f, top ? 1f : 0f);
            rt.anchorMax = new Vector2(1f, top ? 1f : 0f);
            rt.pivot = new Vector2(0.5f, top ? 1f : 0f);
            rt.offsetMin = new Vector2(0f, top ? -height : 0f);
            rt.offsetMax = new Vector2(0f, top ? 0f : height);
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 10f;
            h.padding = new RectOffset(12, 12, 8, 8);
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = true;
            return rt;
        }

        Button Btn(RectTransform bar, string label, float width, Action onClick, int size = 28)
        {
            var b = _f.Button(bar, label, () => onClick(), size, BarHeight - 16f);
            var le = b.GetComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;
            return b;
        }

        Text BarLabel(RectTransform bar, string text, float width, int size, TextAnchor align, bool flexible = false)
        {
            var t = _f.Label(bar, text, size, align);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 16;
            t.resizeTextMaxSize = size;
            var le = t.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = flexible ? 80f : width;
            if (flexible) le.flexibleWidth = 1f;
            return t;
        }

        void Gap(RectTransform bar, float width)
        {
            var g = UIFactory.Rect("Gap", bar);
            var le = g.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;
        }

        void BuildTopBar()
        {
            var bar = Bar("TopBar", true, BarHeight);
            Btn(bar, "Thoát", 130f, () => ExitClicked?.Invoke());
            _name = BarLabel(bar, "", 300f, 32, TextAnchor.MiddleLeft, true);
            _undo = Btn(bar, "Hoàn tác", 140f, () => UndoClicked?.Invoke(), 26);
            _redo = Btn(bar, "Làm lại", 130f, () => RedoClicked?.Invoke(), 26);
            Gap(bar, 12f);
            AddTool(bar, EditorTool.Place, "Đặt");
            AddTool(bar, EditorTool.Erase, "Xóa");
            AddTool(bar, EditorTool.Select, "Chọn");
            Gap(bar, 12f);
            Btn(bar, "<", 60f, () => BrushStepClicked?.Invoke(-1));
            _brush = BarLabel(bar, "", 250f, 26, TextAnchor.MiddleCenter);
            Btn(bar, ">", 60f, () => BrushStepClicked?.Invoke(1));
            var snap = Btn(bar, "Snap 1", 130f, () => SnapClicked?.Invoke(), 26);
            _snap = snap.GetComponentInChildren<Text>();
            Btn(bar, "Lưu", 120f, () => SaveClicked?.Invoke());
        }

        void AddTool(RectTransform bar, EditorTool tool, string label)
        {
            var b = Btn(bar, label, 100f, () => ToolClicked?.Invoke(tool), 26);
            _toolImages[tool] = (Image)b.targetGraphic;
        }

        void BuildStatusBar()
        {
            var bar = Bar("StatusBar", false, StatusHeight);
            _status = BarLabel(bar, "", 900f, 22, TextAnchor.MiddleLeft, true);
            _status.color = new Color(1f, 1f, 1f, 0.85f);
            _hint = BarLabel(bar, "Chuột trái: đặt/chọn · Chuột phải: xóa · Giữa/Space+kéo: di chuyển · Lăn: zoom · R/F/G: xoay, lật · Q/E: đổi cọ · 1/2/3: công cụ · Ctrl+S: lưu",
                980f, 18, TextAnchor.MiddleRight);
            _hint.color = new Color(1f, 1f, 1f, 0.55f);
        }

        RectTransform BuildDialog()
        {
            var dim = _f.Panel("Confirm", _root, new Color(0f, 0f, 0f, 0.6f));
            UIFactory.Stretch(dim.rectTransform);
            var box = _f.Panel("Box", dim.transform, new Color(0.06f, 0.08f, 0.14f, 0.97f));
            UIFactory.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820f, 300f));
            var msg = _f.Label(box.transform, "Level có thay đổi chưa lưu. Lưu trước khi thoát?", 34);
            msg.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            msg.rectTransform.anchorMax = new Vector2(1f, 1f);
            msg.rectTransform.offsetMin = new Vector2(30f, 0f);
            msg.rectTransform.offsetMax = new Vector2(-30f, -20f);
            var row = UIFactory.Rect("Buttons", box.transform);
            row.anchorMin = new Vector2(0f, 0f);
            row.anchorMax = new Vector2(1f, 0.5f);
            row.offsetMin = new Vector2(30f, 30f);
            row.offsetMax = new Vector2(-30f, -20f);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 20f;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = true;
            h.childForceExpandHeight = true;
            _f.Button(row, "Lưu", () => { HideDialog(); ConfirmSave?.Invoke(); });
            _f.Button(row, "Bỏ thay đổi", () => { HideDialog(); ConfirmDiscard?.Invoke(); });
            _f.Button(row, "Hủy", HideDialog);
            return (RectTransform)dim.transform;
        }

        public void ShowDialog() => _dialog.gameObject.SetActive(true);
        public void HideDialog() => _dialog.gameObject.SetActive(false);

        // ------------------------------------------------------------ Cập nhật

        /// <summary>Cập nhật chữ và trạng thái nút; chỉ đổi Text khi nội dung khác để không dựng lại mesh mỗi frame.</summary>
        public void Refresh(EditorToolController tools, EditorViewport view, bool pointerOnCanvas)
        {
            var model = tools.Model;
            string name = (model.Dirty ? "* " : "") + model.Level.Name;
            if (_name.text != name) _name.text = name;
            string brush = BrushName(tools.Brush);
            if (_brush.text != brush) _brush.text = brush;
            string snap = "Snap " + tools.Snap.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            if (_snap.text != snap) _snap.text = snap;
            if (_undo.interactable != model.History.CanUndo) _undo.interactable = model.History.CanUndo;
            if (_redo.interactable != model.History.CanRedo) _redo.interactable = model.History.CanRedo;
            foreach (var kv in _toolImages)
            {
                var c = kv.Key == tools.Tool ? ActiveTool : UIFactory.ButtonColor;
                if (kv.Value.color != c) kv.Value.color = c;
            }

            string cursor = pointerOnCanvas
                ? $"x = {tools.GhostX:0.##}   y = {tools.GhostY:0.##}"
                : "x = –   y = –";
            string status = $"{cursor}   ·   {model.Level.Objects.Count} object   ·   chọn {model.Selection.Count}   ·   zoom {view.Width:0} block"
                + (tools.BrushRot != 0f || tools.BrushFlipX || tools.BrushFlipY ? $"   ·   cọ xoay {tools.BrushRot:0}°{(tools.BrushFlipX ? " lật X" : "")}{(tools.BrushFlipY ? " lật Y" : "")}" : "");
            if (status != _lastStatus)
            {
                _lastStatus = status;
                _status.text = status;
            }
        }

        public static string BrushName(ObjectType t)
        {
            switch (t)
            {
                case ObjectType.Block: return "Khối";
                case ObjectType.Slab: return "Tấm mỏng";
                case ObjectType.Slope: return "Dốc 1×1";
                case ObjectType.SlopeWide: return "Dốc 2×1";
                case ObjectType.Spike: return "Gai";
                case ObjectType.SpikeSmall: return "Gai nhỏ";
                case ObjectType.Saw: return "Cưa";
                case ObjectType.FinishLine: return "Cột kết thúc";
                default: return t.ToString();
            }
        }

        /// <summary>Có phần tử nào của editor UI tại điểm màn hình không (raycast trực tiếp, không dùng IsPointerOverGameObject).</summary>
        public bool IsOverUi(Vector2 screen)
        {
            if (!Visible) return false;
            var es = EventSystem.current;
            if (es == null) return false;
            if (_pointer == null || _pointerOwner != es)
            {
                _pointer = new PointerEventData(es);
                _pointerOwner = es;
            }
            _pointer.Reset();
            _pointer.position = screen;
            _hits.Clear();
            es.RaycastAll(_pointer, _hits);
            for (int i = 0; i < _hits.Count; i++)
            {
                var go = _hits[i].gameObject;
                if (go != null && go.transform.IsChildOf(_root)) return true;
            }
            return false;
        }
    }
}
