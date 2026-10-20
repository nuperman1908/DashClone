using System;
using System.Collections.Generic;
using System.Globalization;
using DashClone.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DashClone.Game
{
    /// <summary>
    /// Giao diện editor trong game (FDD 6.1): thanh trên, hàng điều hướng (thanh trượt, zoom), palette trái, inspector phải,
    /// thanh trạng thái dưới, danh sách lỗi (F12), bảng Hiển thị & cài đặt (F11, F23, F26), bảng phím (F26) và hộp thoại xác nhận.
    /// Dựng bằng <see cref="UIFactory"/> như <see cref="GameUI"/>; logic nằm ở <see cref="EditorController"/>, lớp này chỉ phát sự kiện.
    /// </summary>
    public sealed class EditorUI
    {
        public event Action ExitClicked;
        public event Action SaveClicked;
        public event Action UndoClicked;
        public event Action RedoClicked;
        public event Action<EditorTool> ToolClicked;
        public event Action PickClicked;
        public event Action<int> BrushStepClicked;
        public event Action SnapClicked;
        public event Action PlaytestClicked;
        public event Action PlaytestHereClicked;
        public event Action<int> ZoomClicked;
        public event Action JumpStartClicked;
        public event Action JumpEndClicked;
        public event Action<float> ScrollChanged;
        public event Action<LevelIssue> IssueClicked;
        public event Action SettingsChanged;
        public event Action SolveClicked;
        public event Action ConfirmSave;
        public event Action ConfirmDiscard;

        public const float BarHeight = 88f;
        public const float NavHeight = 46f;
        public const float StatusHeight = 50f;
        public const float PaletteWidth = 372f;
        public const float InspectorWidth = 440f;
        static readonly Color ActiveTool = new Color(0.2f, 0.45f, 0.15f, 0.95f);
        static readonly Color BarColor = new Color(0.04f, 0.05f, 0.09f, 0.92f);
        static readonly Color ErrorColor = new Color(1f, 0.4f, 0.35f, 1f);
        static readonly Color WarnColor = new Color(1f, 0.8f, 0.35f, 1f);

        readonly UIFactory _f;
        readonly RectTransform _root, _safe;
        readonly Dictionary<EditorTool, Image> _toolImages = new Dictionary<EditorTool, Image>();
        readonly List<RaycastResult> _hits = new List<RaycastResult>();
        readonly List<GameObject> _popups = new List<GameObject>();
        PointerEventData _pointer;
        EventSystem _pointerOwner;
        RectTransform _topBar, _nav, _status, _palettePanel, _inspectorPanel;
        RectTransform _dialog, _dialogButtons, _issuesPanel, _issuesList, _settingsPanel, _keymapPanel;
        Text _name, _snap, _statusText, _issuesLabel, _dialogText, _pickLabel, _progress;
        Button _undo, _redo, _issuesButton, _cancelSolve;
        Image _pickImage, _swipeImage;
        Button _swipe;
        Slider _scroll;
        bool _settingSlider;
        string _lastStatus;
        Rect _lastSafe;
        List<LevelIssue> _issues = new List<LevelIssue>();
        bool _paletteOpen = true, _inspectorOpen = true;

        public EditorPaletteView Palette { get; }
        public EditorInspector Inspector { get; }
        public bool Visible => _root.gameObject.activeSelf;
        public bool DialogOpen => _dialog.gameObject.activeSelf;
        /// <summary>Có bảng nổi nào đang mở (hộp thoại, cài đặt, phím, lỗi).</summary>
        public bool PopupOpen
        {
            get
            {
                foreach (var p in _popups) if (p.activeSelf) return true;
                return false;
            }
        }
        public bool Typing => Inspector.Typing || Palette.SearchFocused;
        public bool PaletteOpen => _paletteOpen;
        public bool InspectorOpen => _inspectorOpen;

        public EditorUI(Transform parent, UIFactory factory, ObjectVisuals visuals)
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
            // Vùng an toàn (tai thỏ, thanh điều hướng) — FDD 6.1.
            _safe = UIFactory.Rect("Safe", _root);
            UIFactory.Stretch(_safe);

            BuildTopBar();
            BuildNav();
            BuildStatusBar();
            _palettePanel = SidePanel("Palette", true, PaletteWidth);
            Palette = new EditorPaletteView(_palettePanel, _f, visuals);
            _inspectorPanel = SidePanel("Inspector", false, InspectorWidth);
            Inspector = new EditorInspector(_inspectorPanel, _f);
            BuildIssues();
            BuildSettings();
            BuildKeymap();
            BuildDialog();
            Layout();
            _root.gameObject.SetActive(false);
        }

        public void SetVisible(bool on)
        {
            if (!on) HidePopups();
            _root.gameObject.SetActive(on);
            _lastStatus = null;
        }

        // ------------------------------------------------------------ Dựng

        RectTransform Bar(string name, Transform parent, Color color)
        {
            var img = _f.Panel(name, parent, color);
            var rt = img.rectTransform;
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 8f;
            h.padding = new RectOffset(10, 10, 6, 6);
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = true;
            return rt;
        }

        static void Anchor(RectTransform rt, Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = offMin;
            rt.offsetMax = offMax;
        }

        Button Btn(RectTransform bar, string label, float width, Action onClick, int size = 24, float height = BarHeight - 12f)
        {
            var b = _f.Button(bar, label, () => onClick(), size, height);
            UIFactory.Width(b, width);
            return b;
        }

        Text BarLabel(RectTransform bar, string text, float width, int size, TextAnchor align, bool flexible = false)
        {
            var t = _f.Label(bar, text, size, align);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 14;
            t.resizeTextMaxSize = size;
            UIFactory.Width(t, flexible ? 80f : width, flexible ? 1f : 0f);
            return t;
        }

        void Gap(RectTransform bar, float width) => UIFactory.Width(UIFactory.Rect("Gap", bar).gameObject.AddComponent<LayoutElement>(), width);

        void BuildTopBar()
        {
            _topBar = Bar("TopBar", _safe, BarColor);
            Btn(_topBar, "Thoát", 100f, () => ExitClicked?.Invoke());
            Btn(_topBar, "Palette", 104f, () => { _paletteOpen = !_paletteOpen; Layout(); }, 20);
            _name = BarLabel(_topBar, "", 260f, 28, TextAnchor.MiddleLeft, true);
            _undo = Btn(_topBar, "Hoàn tác", 116f, () => UndoClicked?.Invoke(), 21);
            _redo = Btn(_topBar, "Làm lại", 104f, () => RedoClicked?.Invoke(), 21);
            Gap(_topBar, 6f);
            AddTool(EditorTool.Place, "Đặt");
            AddTool(EditorTool.Erase, "Xóa");
            AddTool(EditorTool.Select, "Chọn");
            // F27: công tắc Swipe cạnh công cụ, chỉ hiện khi có màn cảm ứng.
            _swipe = Btn(_topBar, "Swipe", 96f, () => { EditorSettings.Swipe = !EditorSettings.Swipe; SettingsChanged?.Invoke(); }, 20);
            _swipeImage = (Image)_swipe.targetGraphic;
            _swipe.gameObject.SetActive(UnityEngine.InputSystem.Touchscreen.current != null);
            var pick = Btn(_topBar, "Lấy mẫu", 110f, () => PickClicked?.Invoke(), 21);
            _pickImage = (Image)pick.targetGraphic;
            _pickLabel = pick.GetComponentInChildren<Text>();
            var snap = Btn(_topBar, "Snap 1", 104f, () => SnapClicked?.Invoke(), 21);
            _snap = snap.GetComponentInChildren<Text>();
            Gap(_topBar, 6f);
            Btn(_topBar, "► Thử", 110f, () => PlaytestClicked?.Invoke(), 24);
            Btn(_topBar, "Thử từ đây", 124f, () => PlaytestHereClicked?.Invoke(), 20);
            Btn(_topBar, "Lưu", 86f, () => SaveClicked?.Invoke());
            Btn(_topBar, "Hiển thị", 110f, () => Toggle(_settingsPanel), 21);
            Btn(_topBar, "?", 56f, () => Toggle(_keymapPanel), 28);
            Btn(_topBar, "Bảng", 86f, () => { _inspectorOpen = !_inspectorOpen; Layout(); }, 20);
        }

        void AddTool(EditorTool tool, string label)
        {
            var b = Btn(_topBar, label, 88f, () => ToolClicked?.Invoke(tool), 22);
            _toolImages[tool] = (Image)b.targetGraphic;
        }

        void BuildNav()
        {
            _nav = Bar("Nav", _safe, new Color(0.04f, 0.05f, 0.09f, 0.7f));
            var h = _nav.GetComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(8, 8, 4, 4);
            Btn(_nav, "Đầu", 74f, () => JumpStartClicked?.Invoke(), 18, NavHeight - 8f);
            Btn(_nav, "−", 54f, () => ZoomClicked?.Invoke(-1), 26, NavHeight - 8f);
            Btn(_nav, "+", 54f, () => ZoomClicked?.Invoke(1), 26, NavHeight - 8f);
            var host = UIFactory.Rect("ScrollHost", _nav);
            UIFactory.Width(host.gameObject.AddComponent<LayoutElement>(), 200f, 1f);
            _scroll = _f.Slider(host, "", 0f, 1f, 0f, (v, t) => { if (!_settingSlider) ScrollChanged?.Invoke(v); });
            // Slider của UIFactory dành cho màn cài đặt: bỏ nhãn, kéo thanh ra hết hàng.
            var sliderRow = (RectTransform)_scroll.transform.parent;
            UIFactory.Stretch(sliderRow);
            var track = (RectTransform)_scroll.transform;
            Anchor(track, new Vector2(0f, 0.3f), new Vector2(1f, 0.7f), Vector2.zero, Vector2.zero);
            foreach (var t in sliderRow.GetComponentsInChildren<Text>()) t.gameObject.SetActive(false);
            Btn(_nav, "Cuối", 74f, () => JumpEndClicked?.Invoke(), 18, NavHeight - 8f);
        }

        void BuildStatusBar()
        {
            _status = Bar("StatusBar", _safe, BarColor);
            _statusText = BarLabel(_status, "", 900f, 20, TextAnchor.MiddleLeft, true);
            _statusText.color = new Color(1f, 1f, 1f, 0.85f);
            _progress = BarLabel(_status, "", 300f, 20, TextAnchor.MiddleRight);
            _progress.color = UIFactory.Accent;
            _cancelSolve = Btn(_status, "Hủy", 90f, () => SolveClicked?.Invoke(), 18, StatusHeight - 10f);
            _cancelSolve.gameObject.SetActive(false);
            Btn(_status, "Giải tự động", 170f, () => SolveClicked?.Invoke(), 18, StatusHeight - 10f);
            _issuesButton = Btn(_status, "Không có lỗi", 240f, () => Toggle(_issuesPanel), 18, StatusHeight - 10f);
            _issuesLabel = _issuesButton.GetComponentInChildren<Text>();
        }

        RectTransform SidePanel(string name, bool left, float width)
        {
            var img = _f.Panel(name, _safe, new Color(0.05f, 0.06f, 0.11f, 0.9f));
            var rt = img.rectTransform;
            rt.pivot = new Vector2(left ? 0f : 1f, 0.5f);
            return rt;
        }

        RectTransform Popup(string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var img = _f.Panel(name, _safe, new Color(0.06f, 0.08f, 0.14f, 0.97f));
            UIFactory.Place(img.rectTransform, anchor, pos, size);
            img.gameObject.SetActive(false);
            _popups.Add(img.gameObject);
            return img.rectTransform;
        }

        void BuildIssues()
        {
            _issuesPanel = Popup("Issues", new Vector2(1f, 0f), new Vector2(-InspectorWidth - 10f, StatusHeight + 10f), new Vector2(760f, 520f));
            var title = _f.Label(_issuesPanel, "Kiểm tra level (bấm một dòng để nhảy tới object)", 24, TextAnchor.MiddleLeft, UIFactory.Accent);
            Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -50f), new Vector2(-70f, -6f));
            var close = _f.Button(_issuesPanel, "×", () => _issuesPanel.gameObject.SetActive(false), 30, 44f);
            UIFactory.Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(-8f, -6f), new Vector2(50f, 44f));
            var host = UIFactory.Rect("ListHost", _issuesPanel);
            Anchor(host, Vector2.zero, Vector2.one, new Vector2(10f, 10f), new Vector2(-10f, -56f));
            _issuesList = _f.ScrollArea(host, 6f);
        }

        void BuildSettings()
        {
            _settingsPanel = Popup("Settings", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1040f, 760f));
            var title = _f.Label(_settingsPanel, "Hiển thị và cài đặt editor", 30, TextAnchor.MiddleLeft, UIFactory.Accent);
            Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -56f), new Vector2(-70f, -8f));
            var close = _f.Button(_settingsPanel, "×", () => _settingsPanel.gameObject.SetActive(false), 30, 44f);
            UIFactory.Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(50f, 44f));

            var left = UIFactory.Rect("Left", _settingsPanel);
            Anchor(left, new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(20f, 20f), new Vector2(-10f, -66f));
            _f.Column(left, 8f).childForceExpandHeight = false;
            var right = UIFactory.Rect("Right", _settingsPanel);
            Anchor(right, new Vector2(0.5f, 0f), new Vector2(1f, 1f), new Vector2(10f, 20f), new Vector2(-20f, -66f));
            _f.Column(right, 8f).childForceExpandHeight = false;

            Section(left, "Lớp hiển thị");
            Setting(left, "Lưới", () => EditorSettings.ShowGrid, v => EditorSettings.ShowGrid = v);
            Setting(left, "Lưới nằm trên object", () => EditorSettings.GridOnTop, v => EditorSettings.GridOnTop = v);
            Setting(left, "Hitbox", () => EditorSettings.ShowHitboxes, v => EditorSettings.ShowHitboxes = v);
            Setting(left, "Khối ẩn (D/J/S/H/F)", () => EditorSettings.ShowHiddenBlocks, v => EditorSettings.ShowHiddenBlocks = v);
            Setting(left, "Trigger", () => EditorSettings.ShowTriggers, v => EditorSettings.ShowTriggers = v);
            Setting(left, "Vạch x của trigger", () => EditorSettings.ShowTriggerLines, v => EditorSettings.ShowTriggerLines = v);
            Setting(left, "Nối trigger → group đích", () => EditorSettings.ShowGroupLinks, v => EditorSettings.ShowGroupLinks = v);
            Setting(left, "Tô viền theo group", () => EditorSettings.ShowGroupColors, v => EditorSettings.ShowGroupColors = v);
            Setting(left, "Nền đen", () => EditorSettings.DarkBackground, v => EditorSettings.DarkBackground = v);
            Setting(left, "Thông tin object dưới con trỏ", () => EditorSettings.ShowObjectInfo, v => EditorSettings.ShowObjectInfo = v);

            Section(right, "Chơi thử");
            Setting(right, "Phát nhạc", () => EditorSettings.PlaytestMusic, v => EditorSettings.PlaytestMusic = v);
            Setting(right, "Bất tử (không xác minh được)", () => EditorSettings.PlaytestInvincible, v => EditorSettings.PlaytestInvincible = v);
            Setting(right, "Hiện điểm bấm", () => EditorSettings.PlaytestShowClicks, v => EditorSettings.PlaytestShowClicks = v);
            Setting(right, "Hiện đường đi lượt trước", () => EditorSettings.ShowPath, v => EditorSettings.ShowPath = v);
            Setting(right, "Ẩn HUD khi chơi thử", () => EditorSettings.PlaytestHideUi, v => EditorSettings.PlaytestHideUi = v);
            Section(right, "Editor");
            Setting(right, "Snap vào vạch nhịp", () => EditorSettings.SnapToGuides, v => EditorSettings.SnapToGuides = v);
            Setting(right, "Swipe: kéo một ngón là vẽ", () => EditorSettings.Swipe, v => EditorSettings.Swipe = v);
            var undo = _f.Slider(right, "Giới hạn hoàn tác", EditHistory.MinLimit / 50f, EditHistory.MaxLimit / 50f, EditorSettings.UndoLimit / 50f, (v, t) =>
            {
                EditorSettings.UndoLimit = Mathf.RoundToInt(v) * 50;
                t.text = EditorSettings.UndoLimit.ToString(CultureInfo.InvariantCulture);
                SettingsChanged?.Invoke();
            }, whole: true);
            undo.transform.parent.GetComponent<LayoutElement>().preferredHeight = 56f;
        }

        void Section(RectTransform col, string text)
        {
            var t = _f.Label(col, text, 24, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.7f));
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = 38f;
        }

        void Setting(RectTransform col, string label, Func<bool> get, Action<bool> set)
        {
            Button b = null;
            Text text = null;
            b = _f.Button(col, "", () =>
            {
                set(!get());
                Label();
                SettingsChanged?.Invoke();
            }, 21, 48f);
            text = b.GetComponentInChildren<Text>();
            text.alignment = TextAnchor.MiddleLeft;
            void Label()
            {
                bool on = get();
                text.text = (on ? "[x]  " : "[  ]  ") + label;
                ((Image)b.targetGraphic).color = on ? new Color(0.14f, 0.3f, 0.12f, 0.9f) : UIFactory.ButtonColor;
            }
            Label();
        }

        void BuildKeymap()
        {
            _keymapPanel = Popup("Keymap", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1500f, 860f));
            var title = _f.Label(_keymapPanel, "Phím tắt (F1)", 30, TextAnchor.MiddleLeft, UIFactory.Accent);
            Anchor(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -56f), new Vector2(-70f, -8f));
            var close = _f.Button(_keymapPanel, "×", () => _keymapPanel.gameObject.SetActive(false), 30, 44f);
            UIFactory.Place((RectTransform)close.transform, new Vector2(1f, 1f), new Vector2(-8f, -8f), new Vector2(50f, 44f));
            string left =
                "Chuột trái — đặt / chọn / kéo (theo công cụ)\n" +
                "Chuột phải, Shift + trái — xóa\n" +
                "Chuột giữa, Space + kéo — di chuyển camera\n" +
                "Lăn chuột — zoom quanh con trỏ\n" +
                "Mũi tên — di chuyển camera (Shift: nhanh)\n" +
                "1 / 2 / 3 — Đặt / Xóa / Chọn\n" +
                "Q / E hoặc [ / ] — cọ trước / sau\n" +
                "I — lấy mẫu cọ từ object dưới con trỏ\n" +
                "R / Shift+R — xoay 90° / −90°\n" +
                "T / Shift+T — xoay 45° / −45°\n" +
                "F / G — lật X / lật Y\n" +
                "N — đổi bước snap · M — đổi bước nhích\n" +
                "Alt + mũi tên — nhích vùng chọn\n" +
                "Home / End — về đầu / cuối level";
            string right =
                "Ctrl+Z / Ctrl+Y, Ctrl+Shift+Z — hoàn tác / làm lại\n" +
                "Ctrl+C / X / V — sao chép / cắt / dán (dán đổi group sang ID trống)\n" +
                "Ctrl+D — nhân đôi vùng chọn\n" +
                "Ctrl+A — chọn hết · Ctrl+Shift+A — chọn cùng loại\n" +
                "Ctrl+Shift+← / → — chọn hết bên trái / phải con trỏ\n" +
                "Delete, Backspace — xóa vùng chọn\n" +
                "Ctrl+0…9 — lưu vị trí camera · Alt+0…9 — gọi lại\n" +
                "Enter — chơi thử · Shift+Enter — chơi thử từ camera\n" +
                "Ctrl+Enter — phát nhạc theo camera\n" +
                "B (khi đang phát nhạc) — gõ vạch nhịp\n" +
                "Ctrl+S — lưu · Esc — hủy / bỏ chọn / thoát\n" +
                "F1 — bảng này";
            Column(left, new Vector2(0f, 0f), new Vector2(0.5f, 1f));
            Column(right, new Vector2(0.5f, 0f), new Vector2(1f, 1f));

            void Column(string text, Vector2 min, Vector2 max)
            {
                var t = _f.Label(_keymapPanel, text, 23, TextAnchor.UpperLeft);
                t.lineSpacing = 1.25f;
                Anchor(t.rectTransform, min, max, new Vector2(24f, 20f), new Vector2(-24f, -76f));
            }
        }

        void BuildDialog()
        {
            var dim = _f.Panel("Confirm", _safe, new Color(0f, 0f, 0f, 0.6f));
            UIFactory.Stretch(dim.rectTransform);
            _popups.Add(dim.gameObject);
            var box = _f.Panel("Box", dim.transform, new Color(0.06f, 0.08f, 0.14f, 0.97f));
            UIFactory.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 320f));
            _dialogText = _f.Label(box.transform, "", 32);
            Anchor(_dialogText.rectTransform, new Vector2(0f, 0.45f), new Vector2(1f, 1f), new Vector2(30f, 0f), new Vector2(-30f, -20f));
            _dialogButtons = UIFactory.Rect("Buttons", box.transform);
            Anchor(_dialogButtons, new Vector2(0f, 0f), new Vector2(1f, 0.45f), new Vector2(30f, 30f), new Vector2(-30f, -10f));
            var h = _dialogButtons.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 20f;
            h.childControlWidth = true;
            h.childControlHeight = true;
            h.childForceExpandWidth = true;
            h.childForceExpandHeight = true;
            _dialog = (RectTransform)dim.transform;
            _dialog.gameObject.SetActive(false);
        }

        /// <summary>Hộp thoại "còn thay đổi chưa lưu": Lưu / Bỏ / Hủy (FDD 4.3).</summary>
        public void ShowDialog() => ShowConfirm("Level có thay đổi chưa lưu. Lưu trước khi thoát?",
            ("Lưu", () => ConfirmSave?.Invoke()), ("Bỏ thay đổi", () => ConfirmDiscard?.Invoke()), ("Hủy", null));

        /// <summary>Hộp thoại chung; nút có hành động null chỉ đóng hộp thoại.</summary>
        public void ShowConfirm(string message, params (string label, Action action)[] buttons)
        {
            _dialogText.text = message;
            for (int i = _dialogButtons.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(_dialogButtons.GetChild(i).gameObject);
            foreach (var (label, action) in buttons)
            {
                var a = action;
                _f.Button(_dialogButtons, label, () => { HideDialog(); a?.Invoke(); }, 28);
            }
            _dialog.gameObject.SetActive(true);
            _dialog.SetAsLastSibling();
        }

        public void HideDialog() => _dialog.gameObject.SetActive(false);

        public void HidePopups()
        {
            foreach (var p in _popups) p.SetActive(false);
        }

        void Toggle(RectTransform panel)
        {
            bool on = !panel.gameObject.activeSelf;
            foreach (var p in _popups) if (p != _dialog.gameObject) p.SetActive(false);
            panel.gameObject.SetActive(on);
            if (on) panel.SetAsLastSibling();
        }

        public void ToggleKeymap() => Toggle(_keymapPanel);

        /// <summary>Đặt vị trí các vùng theo trạng thái thu gọn của palette / inspector và vùng an toàn.</summary>
        void Layout()
        {
            var safe = Screen.safeArea;
            _lastSafe = safe;
            if (Screen.width > 0 && Screen.height > 0)
            {
                _safe.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
                _safe.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
                _safe.offsetMin = _safe.offsetMax = Vector2.zero;
            }
            Anchor(_topBar, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -BarHeight), Vector2.zero);
            Anchor(_status, new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, StatusHeight));
            float left = _paletteOpen ? PaletteWidth : 0f, right = _inspectorOpen ? InspectorWidth : 0f;
            Anchor(_palettePanel, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, StatusHeight), new Vector2(PaletteWidth, -BarHeight));
            Anchor(_inspectorPanel, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-InspectorWidth, StatusHeight), new Vector2(0f, -BarHeight));
            _palettePanel.gameObject.SetActive(_paletteOpen);
            _inspectorPanel.gameObject.SetActive(_inspectorOpen);
            Anchor(_nav, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(left, -BarHeight - NavHeight), new Vector2(-right, -BarHeight));
        }

        /// <summary>Màn hẹp hoặc dọc: thu palette và inspector thành ngăn kéo (FDD 6.1, E8).</summary>
        public void SetPanels(bool palette, bool inspector)
        {
            _paletteOpen = palette;
            _inspectorOpen = inspector;
            Layout();
        }

        // ------------------------------------------------------------ Cập nhật

        public void SetIssues(List<LevelIssue> issues, LevelData level)
        {
            _issues = issues;
            int errors = LevelValidator.CountErrors(issues), warnings = issues.Count - errors;
            _issuesLabel.text = issues.Count == 0 ? "Không có lỗi" : $"{errors} lỗi · {warnings} cảnh báo";
            _issuesLabel.color = errors > 0 ? ErrorColor : warnings > 0 ? WarnColor : Color.white;

            for (int i = _issuesList.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(_issuesList.GetChild(i).gameObject);
            if (issues.Count == 0)
            {
                var ok = _f.Label(_issuesList, "Level hợp lệ, chơi được.", 22, TextAnchor.MiddleLeft, UIFactory.Accent);
                ok.gameObject.AddComponent<LayoutElement>().preferredHeight = 44f;
                return;
            }
            int shown = 0;
            foreach (var issue in issues)
            {
                if (++shown > 200) break; // danh sách dài chỉ hiện 200 dòng đầu
                var it = issue;
                var b = _f.Button(_issuesList, (it.Severity == IssueSeverity.Error ? "LỖI  " : "Cảnh báo  ") + it.Message, () => IssueClicked?.Invoke(it), 18, 52f);
                var t = b.GetComponentInChildren<Text>();
                t.alignment = TextAnchor.MiddleLeft;
                t.color = it.Severity == IssueSeverity.Error ? ErrorColor : WarnColor;
                t.resizeTextForBestFit = true;
                t.resizeTextMinSize = 12;
                t.resizeTextMaxSize = 18;
            }
        }

        public void SetSolveProgress(string text, bool running)
        {
            if (_progress.text != text) _progress.text = text ?? "";
            if (_cancelSolve.gameObject.activeSelf != running) _cancelSolve.gameObject.SetActive(running);
        }

        /// <summary>Cập nhật chữ và trạng thái nút; chỉ đổi Text khi nội dung khác để không dựng lại mesh mỗi frame.</summary>
        public void Refresh(EditorToolController tools, EditorViewport view, bool pointerOnCanvas, float maxScrollX, string extraStatus, float dt)
        {
            if (Screen.safeArea != _lastSafe) Layout();
            var model = tools.Model;
            string name = (model.Dirty ? "* " : "") + model.Level.Name;
            if (_name.text != name) _name.text = name;
            string snap = "Snap " + tools.Snap.ToString("0.##", CultureInfo.InvariantCulture);
            if (_snap.text != snap) _snap.text = snap;
            if (_undo.interactable != model.History.CanUndo) _undo.interactable = model.History.CanUndo;
            if (_redo.interactable != model.History.CanRedo) _redo.interactable = model.History.CanRedo;
            foreach (var kv in _toolImages)
            {
                var c = kv.Key == tools.Tool && !tools.PickArmed ? ActiveTool : UIFactory.ButtonColor;
                if (kv.Value.color != c) kv.Value.color = c;
            }
            var pc = tools.PickArmed ? ActiveTool : UIFactory.ButtonColor;
            if (_pickImage.color != pc) _pickImage.color = pc;
            bool touch = UnityEngine.InputSystem.Touchscreen.current != null;
            if (_swipe.gameObject.activeSelf != touch) _swipe.gameObject.SetActive(touch);
            var sc = EditorSettings.Swipe ? ActiveTool : UIFactory.ButtonColor;
            if (touch && _swipeImage.color != sc) _swipeImage.color = sc;

            _settingSlider = true;
            _scroll.SetValueWithoutNotify(Mathf.Clamp01(view.CenterX / Mathf.Max(1f, maxScrollX)));
            _settingSlider = false;

            Palette.Refresh(tools.Brush);
            Inspector.Refresh(dt);

            string cursor = pointerOnCanvas
                ? $"x = {tools.GhostX:0.##}   y = {tools.GhostY:0.##}"
                : "x = –   y = –";
            string brush = Palette.Hovered != ObjectType.None ? EditorPalette.DisplayName(Palette.Hovered) : EditorPalette.DisplayName(tools.Brush);
            string status = $"{cursor}   ·   cọ: {brush}   ·   {model.Level.Objects.Count} object   ·   chọn {model.Selection.Count}   ·   zoom {view.Width:0} block"
                + (tools.BrushRot != 0f || tools.BrushFlipX || tools.BrushFlipY || tools.BrushScale != 1f
                    ? $"   ·   cọ {tools.BrushRot:0}°{(tools.BrushFlipX ? " lật X" : "")}{(tools.BrushFlipY ? " lật Y" : "")}{(tools.BrushScale != 1f ? $" ×{tools.BrushScale:0.##}" : "")}" : "")
                + (model.CurrentLayer >= 0 ? $"   ·   lớp {model.CurrentLayer}" : "")
                + (string.IsNullOrEmpty(extraStatus) ? "" : "   ·   " + extraStatus);
            if (status != _lastStatus)
            {
                _lastStatus = status;
                _statusText.text = status;
            }
        }

        public static string BrushName(ObjectType t) => EditorPalette.DisplayName(t);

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
