using System;
using System.Collections.Generic;
using DashClone.Core;
using UnityEngine;
using UnityEngine.UI;

namespace DashClone.Game
{
    public enum UIScreen
    {
        None,
        Menu,
        LevelSelect,
        MyLevels,
        Settings,
        Hud,
        Pause,
        Results,
        /// <summary>Editor trong game đang mở; GameUI ẩn hết, EditorUI vẽ giao diện riêng.</summary>
        Editor,
    }

    /// <summary>Thông tin một level trên màn chọn level.</summary>
    public struct LevelEntry
    {
        public string Id;
        public string Name;
        public int BestNormal;
        public int BestPractice;
    }

    /// <summary>Các màn hình UI (GDD 9). Không chứa luật chơi, chỉ phát sự kiện cho GameApp.</summary>
    public sealed class GameUI
    {
        public event Action PlayClicked;
        public event Action EditorClicked;
        public event Action SettingsClicked;
        public event Action QuitClicked;
        public event Action BackClicked;
        public event Action<int, bool> LevelChosen;
        public event Action<int> BundledLevelCopyClicked;
        public event Action MyLevelsClicked;
        public event Action NewUserLevelClicked;
        public event Action<string> UserLevelPlayClicked;
        public event Action<string> UserLevelEditClicked;
        public event Action<string> UserLevelDuplicateClicked;
        public event Action<string> UserLevelDeleteClicked;
        public event Action<string> UserLevelPracticeClicked;
        public event Action<string> UserLevelExportClicked;
        public event Action ImportClicked;
        /// <summary>Chơi thử từ editor: quay về editor (FDD 5.4).</summary>
        public event Action EditorReturnClicked;
        public event Action PauseClicked;
        public event Action ResumeClicked;
        public event Action RestartClicked;
        public event Action PracticeToggleClicked;
        public event Action ExitClicked;
        public event Action CheckpointClicked;
        public event Action RemoveCheckpointClicked;
        public event Action SettingsChanged;

        readonly UIFactory _f;
        readonly RectTransform _root;
        readonly Dictionary<UIScreen, RectTransform> _screens = new Dictionary<UIScreen, RectTransform>();

        RectTransform _levelList;
        RectTransform _myLevelList;
        Image _progressFill;
        Text _progressText;
        Text _attemptText;
        Text _practiceText;
        RectTransform _practiceButtons;
        Button _practiceToggle;
        Text _resultTitle;
        Text _resultBody;
        Text _toast;
        float _toastTime;
        Button _editorButton;
        Button _hudEditorButton, _pauseExitButton, _resultExitButton;
        RectTransform _dialog, _dialogButtons;
        Text _dialogText;
        bool _playtest;

        public bool DialogOpen => _dialog != null && _dialog.gameObject.activeSelf;

        public UIScreen Current { get; private set; }

        public GameUI(Transform parent, UIFactory factory, bool editorAvailable)
        {
            _f = factory;
            var canvasGo = new GameObject("UI", typeof(RectTransform));
            canvasGo.transform.SetParent(parent, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            _root = (RectTransform)canvasGo.transform;

            BuildMenu(editorAvailable);
            BuildLevelSelect();
            BuildMyLevels();
            BuildSettings();
            BuildHud();
            BuildPause();
            BuildResults();
            BuildDialog();
            BuildToast();
            Show(UIScreen.None);
        }

        void BuildDialog()
        {
            var dim = _f.Panel("Dialog", _root, new Color(0f, 0f, 0f, 0.65f));
            UIFactory.Stretch(dim.rectTransform);
            var box = _f.Panel("Box", dim.transform, new Color(0.06f, 0.08f, 0.14f, 0.98f));
            UIFactory.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100f, 560f));
            _dialogText = _f.Label(box.transform, "", 30, TextAnchor.UpperLeft);
            var tr = _dialogText.rectTransform;
            tr.anchorMin = new Vector2(0f, 0.25f);
            tr.anchorMax = new Vector2(1f, 1f);
            tr.offsetMin = new Vector2(36f, 0f);
            tr.offsetMax = new Vector2(-36f, -30f);
            _dialogButtons = UIFactory.Rect("Buttons", box.transform);
            _dialogButtons.anchorMin = new Vector2(0f, 0f);
            _dialogButtons.anchorMax = new Vector2(1f, 0.22f);
            _dialogButtons.offsetMin = new Vector2(36f, 28f);
            _dialogButtons.offsetMax = new Vector2(-36f, 0f);
            var h = _dialogButtons.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 20f;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = true;
            _dialog = (RectTransform)dim.transform;
            _dialog.gameObject.SetActive(false);
        }

        /// <summary>Hộp thoại chọn (xuất/nhập zip, mẫu level...). Nút có hành động null chỉ đóng hộp thoại.</summary>
        public void ShowChoice(string message, params (string label, Action action)[] buttons)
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
            _toast.transform.SetAsLastSibling();
        }

        public void HideDialog() => _dialog.gameObject.SetActive(false);

        /// <summary>Chơi thử từ editor: HUD có nút "Về editor", nút thoát của tạm dừng và kết quả đổi thành về editor.</summary>
        public void SetPlaytestMode(bool on)
        {
            _playtest = on;
            _hudEditorButton.gameObject.SetActive(on);
            UIFactory.SetButtonLabel(_pauseExitButton, on ? "Về editor" : "Thoát");
            UIFactory.SetButtonLabel(_resultExitButton, on ? "Về editor" : "Menu");
        }

        RectTransform NewScreen(UIScreen s, bool dim)
        {
            var rt = UIFactory.Rect(s.ToString(), _root);
            UIFactory.Stretch(rt);
            if (dim)
            {
                var bg = _f.Panel("Dim", rt, UIFactory.PanelColor);
                UIFactory.Stretch(bg.rectTransform);
            }
            _screens[s] = rt;
            return rt;
        }

        RectTransform CenterColumn(RectTransform parent, float width, float y = 0f)
        {
            var col = UIFactory.Rect("Column", parent);
            UIFactory.Place(col, new Vector2(0.5f, 0.5f), new Vector2(0f, y), new Vector2(width, 0f));
            col.pivot = new Vector2(0.5f, 0.5f);
            _f.Column(col, 18f);
            var fitter = col.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return col;
        }

        Text Title(RectTransform parent, string text, int size)
        {
            var t = _f.Label(parent, text, size);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.gameObject.AddComponent<LayoutElement>().preferredHeight = size * 1.6f;
            return t;
        }

        void BuildMenu(bool editorAvailable)
        {
            var s = NewScreen(UIScreen.Menu, true);
            var col = CenterColumn(s, 560f);
            var title = Title(col, "DASHCLONE", 110);
            title.color = UIFactory.Accent;
            Title(col, "platformer nhịp điệu một nút", 30).color = new Color(1, 1, 1, 0.7f);
            _f.Button(col, "Chơi", () => PlayClicked?.Invoke());
            _f.Button(col, "Level của tôi", () => MyLevelsClicked?.Invoke());
            // FDD 9.1: nút Level Editor mở màn Level của tôi (editor chạy trong game, không cần Unity Editor).
            _editorButton = _f.Button(col, "Level Editor", () => EditorClicked?.Invoke());
            _ = editorAvailable;
            _f.Button(col, "Cài đặt", () => SettingsClicked?.Invoke());
            _f.Button(col, "Thoát", () => QuitClicked?.Invoke());
            var hint = _f.Label(s, "Space / W / ↑ / chuột trái / chạm: nhảy   ·   Esc: tạm dừng   ·   Practice: Z đặt, X xóa checkpoint", 24, TextAnchor.LowerCenter, new Color(1, 1, 1, 0.55f));
            UIFactory.Place(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 30f), new Vector2(1800f, 60f));
        }

        void BuildLevelSelect()
        {
            var s = NewScreen(UIScreen.LevelSelect, true);
            var col = CenterColumn(s, 1100f);
            Title(col, "Chọn level", 64);
            _levelList = UIFactory.Rect("Levels", col);
            _f.Column(_levelList, 14f);
            _levelList.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _f.Button(col, "Quay lại", () => BackClicked?.Invoke());
        }

        public void SetLevels(IReadOnlyList<LevelEntry> levels)
        {
            for (int i = _levelList.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_levelList.GetChild(i).gameObject);
            for (int i = 0; i < levels.Count; i++)
            {
                int index = i;
                var e = levels[i];
                var row = _f.Panel("Level " + e.Name, _levelList, UIFactory.ButtonColor);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 120f;
                var name = _f.Label(row.transform, $"{i + 1}. {e.Name}", 40, TextAnchor.MiddleLeft);
                name.rectTransform.anchorMin = new Vector2(0f, 0.45f);
                name.rectTransform.anchorMax = new Vector2(0.46f, 1f);
                name.rectTransform.offsetMin = new Vector2(24f, 0f);
                name.rectTransform.offsetMax = Vector2.zero;
                var best = _f.Label(row.transform, $"Thường: {e.BestNormal}%   ·   Practice: {e.BestPractice}%", 26, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.7f));
                best.rectTransform.anchorMin = new Vector2(0f, 0f);
                best.rectTransform.anchorMax = new Vector2(0.46f, 0.45f);
                best.rectTransform.offsetMin = new Vector2(24f, 0f);
                best.rectTransform.offsetMax = Vector2.zero;

                var play = _f.Button(row.transform, "Chơi", () => LevelChosen?.Invoke(index, false), 30);
                UIFactory.Place((RectTransform)play.transform, new Vector2(1f, 0.5f), new Vector2(-360f, 0f), new Vector2(160f, 84f));
                var practice = _f.Button(row.transform, "Practice", () => LevelChosen?.Invoke(index, true), 30);
                UIFactory.Place((RectTransform)practice.transform, new Vector2(1f, 0.5f), new Vector2(-180f, 0f), new Vector2(170f, 84f));
                var copy = _f.Button(row.transform, "Sao chép", () => BundledLevelCopyClicked?.Invoke(index), 26);
                UIFactory.Place((RectTransform)copy.transform, new Vector2(1f, 0.5f), new Vector2(-20f, 0f), new Vector2(150f, 84f));
            }
        }

        void BuildMyLevels()
        {
            var s = NewScreen(UIScreen.MyLevels, true);
            var col = CenterColumn(s, 1100f);
            Title(col, "Level của tôi", 64);
            var top = UIFactory.Rect("Top", col);
            top.gameObject.AddComponent<LayoutElement>().preferredHeight = 84f;
            var th = top.gameObject.AddComponent<HorizontalLayoutGroup>();
            th.spacing = 20f;
            th.childControlWidth = th.childControlHeight = true;
            th.childForceExpandWidth = th.childForceExpandHeight = true;
            _f.Button(top, "+ Level mới", () => NewUserLevelClicked?.Invoke(), 34);
            _f.Button(top, "Nhập zip…", () => ImportClicked?.Invoke(), 34);
            _myLevelList = _f.ScrollList(col, 560f, 14f);
            _f.Button(col, "Quay lại", () => BackClicked?.Invoke());
        }

        public void SetUserLevels(IReadOnlyList<UserLevelEntry> levels)
        {
            for (int i = _myLevelList.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(_myLevelList.GetChild(i).gameObject);
            if (levels.Count == 0)
            {
                var empty = _f.Label(_myLevelList, "Chưa có level nào. Bấm \"Level mới\", hoặc \"Sao chép\" một level có sẵn ở màn Chơi.", 30, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.7f));
                empty.gameObject.AddComponent<LayoutElement>().preferredHeight = 120f;
                return;
            }
            foreach (var e in levels)
            {
                string id = e.Id;
                var row = _f.Panel("Level " + e.Name, _myLevelList, UIFactory.ButtonColor);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 120f;
                var name = _f.Label(row.transform, e.Name, 34, TextAnchor.MiddleLeft);
                name.rectTransform.anchorMin = new Vector2(0f, 0.45f);
                name.rectTransform.anchorMax = new Vector2(0.36f, 1f);
                name.rectTransform.offsetMin = new Vector2(20f, 0f);
                name.rectTransform.offsetMax = Vector2.zero;
                name.resizeTextForBestFit = true;
                name.resizeTextMinSize = 20;
                name.resizeTextMaxSize = 34;
                string status = (e.Verified ? "Đã xác minh" : "Chưa xác minh") + (e.Imported ? " · nhập từ ngoài" : "");
                var info = _f.Label(row.transform, $"{status} · {e.ObjectCount} object · {e.BestPercent}%", 20, TextAnchor.MiddleLeft,
                    e.Verified ? UIFactory.Accent : new Color(1, 1, 1, 0.55f));
                info.rectTransform.anchorMin = new Vector2(0f, 0f);
                info.rectTransform.anchorMax = new Vector2(0.36f, 0.45f);
                info.rectTransform.offsetMin = new Vector2(20f, 0f);
                info.rectTransform.offsetMax = Vector2.zero;

                Button del = null;
                bool armed = false;
                del = _f.Button(row.transform, "Xóa", () =>
                {
                    if (!armed)
                    {
                        armed = true;
                        UIFactory.SetButtonLabel(del, "Chắc?");
                        return;
                    }
                    UserLevelDeleteClicked?.Invoke(id);
                }, 26);
                float x = -12f;
                void Place(Button b, float w)
                {
                    UIFactory.Place((RectTransform)b.transform, new Vector2(1f, 0.5f), new Vector2(x, 0f), new Vector2(w, 84f));
                    x -= w + 8f;
                }
                Place(del, 90f);
                Place(_f.Button(row.transform, "Nhân bản", () => UserLevelDuplicateClicked?.Invoke(id), 22), 118f);
                Place(_f.Button(row.transform, "Xuất", () => UserLevelExportClicked?.Invoke(id), 22), 86f);
                Place(_f.Button(row.transform, "Sửa", () => UserLevelEditClicked?.Invoke(id), 22), 82f);
                Place(_f.Button(row.transform, "Practice", () => UserLevelPracticeClicked?.Invoke(id), 22), 110f);
                Place(_f.Button(row.transform, "Chơi", () => UserLevelPlayClicked?.Invoke(id), 22), 86f);
            }
        }

        void BuildSettings()
        {
            var s = NewScreen(UIScreen.Settings, true);
            var col = CenterColumn(s, 900f);
            Title(col, "Cài đặt", 64);
            _f.Slider(col, "Âm lượng nhạc", 0f, 1f, GameSettings.MusicVolume, (v, t) =>
            {
                GameSettings.MusicVolume = v;
                t.text = Mathf.RoundToInt(v * 100) + "%";
                SettingsChanged?.Invoke();
            });
            _f.Slider(col, "Âm lượng hiệu ứng", 0f, 1f, GameSettings.SfxVolume, (v, t) =>
            {
                GameSettings.SfxVolume = v;
                t.text = Mathf.RoundToInt(v * 100) + "%";
                SettingsChanged?.Invoke();
            });
            _f.Slider(col, "Bù trễ âm thanh (ms)", -30f, 30f, GameSettings.AudioOffsetMs / 10f, (v, t) =>
            {
                GameSettings.AudioOffsetMs = Mathf.RoundToInt(v) * 10;
                t.text = GameSettings.AudioOffsetMs + " ms";
                SettingsChanged?.Invoke();
            }, whole: true);
            Button hitbox = null;
            hitbox = _f.Button(col, HitboxLabel(), () =>
            {
                GameSettings.ShowHitboxes = !GameSettings.ShowHitboxes;
                UIFactory.SetButtonLabel(hitbox, HitboxLabel());
                SettingsChanged?.Invoke();
            });
            _f.Button(col, "Quay lại", () => BackClicked?.Invoke());
        }

        static string HitboxLabel() => "Hiện hitbox (debug): " + (GameSettings.ShowHitboxes ? "Bật" : "Tắt");

        void BuildHud()
        {
            var s = NewScreen(UIScreen.Hud, false);
            var bar = _f.Panel("ProgressBg", s, new Color(1, 1, 1, 0.18f));
            UIFactory.Place(bar.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(760f, 22f));
            _progressFill = _f.Panel("ProgressFill", bar.transform, UIFactory.Accent);
            var fr = _progressFill.rectTransform;
            fr.anchorMin = Vector2.zero;
            fr.anchorMax = new Vector2(0f, 1f);
            fr.offsetMin = fr.offsetMax = Vector2.zero;
            _progressText = _f.Label(s, "0%", 30);
            UIFactory.Place(_progressText.rectTransform, new Vector2(0.5f, 1f), new Vector2(430f, -18f), new Vector2(120f, 40f));

            _attemptText = _f.Label(s, "", 30, TextAnchor.UpperLeft);
            UIFactory.Place(_attemptText.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -20f), new Vector2(500f, 50f));
            _practiceText = _f.Label(s, "PRACTICE", 26, TextAnchor.UpperLeft, UIFactory.Accent);
            UIFactory.Place(_practiceText.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -60f), new Vector2(500f, 40f));

            var pause = _f.Button(s, "II", () => PauseClicked?.Invoke(), 36);
            UIFactory.Place((RectTransform)pause.transform, new Vector2(1f, 1f), new Vector2(-24f, -16f), new Vector2(90f, 76f));
            _hudEditorButton = _f.Button(s, "Về editor (Esc)", () => EditorReturnClicked?.Invoke(), 24);
            UIFactory.Place((RectTransform)_hudEditorButton.transform, new Vector2(1f, 1f), new Vector2(-130f, -16f), new Vector2(220f, 76f));
            _hudEditorButton.gameObject.SetActive(false);

            _practiceButtons = UIFactory.Rect("PracticeButtons", s);
            UIFactory.Place(_practiceButtons, new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(620f, 84f));
            var h = _practiceButtons.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 20f;
            h.childForceExpandWidth = true;
            h.childControlWidth = true;
            h.childControlHeight = true;
            _f.Button(_practiceButtons, "Đặt checkpoint (Z)", () => CheckpointClicked?.Invoke(), 28);
            _f.Button(_practiceButtons, "Xóa (X)", () => RemoveCheckpointClicked?.Invoke(), 28);
        }

        void BuildPause()
        {
            var s = NewScreen(UIScreen.Pause, true);
            var col = CenterColumn(s, 560f);
            Title(col, "Tạm dừng", 72);
            _f.Button(col, "Tiếp tục", () => ResumeClicked?.Invoke());
            _f.Button(col, "Chơi lại", () => RestartClicked?.Invoke());
            _practiceToggle = _f.Button(col, "Practice: Tắt", () => PracticeToggleClicked?.Invoke());
            _pauseExitButton = _f.Button(col, "Thoát", () => ExitClicked?.Invoke());
        }

        void BuildResults()
        {
            var s = NewScreen(UIScreen.Results, true);
            var col = CenterColumn(s, 700f);
            _resultTitle = Title(col, "Hoàn thành!", 90);
            _resultTitle.color = UIFactory.Accent;
            _resultBody = _f.Label(col, "", 40);
            _resultBody.gameObject.AddComponent<LayoutElement>().preferredHeight = 200f;
            _f.Button(col, "Chơi lại", () => RestartClicked?.Invoke());
            _resultExitButton = _f.Button(col, "Menu", () => ExitClicked?.Invoke());
        }

        void BuildToast()
        {
            _toast = _f.Label(_root, "", 34, TextAnchor.MiddleCenter, Color.white);
            UIFactory.Place(_toast.rectTransform, new Vector2(0.5f, 0.75f), Vector2.zero, new Vector2(1400f, 60f));
        }

        public void Show(UIScreen screen)
        {
            Current = screen;
            foreach (var kv in _screens)
            {
                // HUD vẫn hiện phía sau màn tạm dừng.
                bool on = kv.Key == screen || (kv.Key == UIScreen.Hud && (screen == UIScreen.Pause));
                if (kv.Value.gameObject.activeSelf != on)
                    kv.Value.gameObject.SetActive(on);
            }
        }

        public void SetProgress(float progress01, int attempt, bool practice)
        {
            int pct = Mathf.FloorToInt(progress01 * 100f);
            var fr = _progressFill.rectTransform;
            fr.anchorMax = new Vector2(Mathf.Clamp01(progress01), 1f);
            _progressText.text = PercentText(pct);
            _attemptText.text = AttemptText(attempt);
            if (_practiceText.gameObject.activeSelf != practice) _practiceText.gameObject.SetActive(practice);
            if (_practiceButtons.gameObject.activeSelf != practice) _practiceButtons.gameObject.SetActive(practice);
        }

        // Chuỗi số dùng lại để HUD không cấp phát mỗi frame.
        static readonly string[] PercentCache = BuildCache(101, i => i + "%");
        static readonly Dictionary<int, string> AttemptCache = new Dictionary<int, string>();

        static string[] BuildCache(int n, Func<int, string> f)
        {
            var a = new string[n];
            for (int i = 0; i < n; i++) a[i] = f(i);
            return a;
        }

        static string PercentText(int pct) => PercentCache[Mathf.Clamp(pct, 0, 100)];

        static string AttemptText(int attempt)
        {
            if (!AttemptCache.TryGetValue(attempt, out var s))
            {
                s = "Lần thử " + attempt;
                AttemptCache[attempt] = s;
            }
            return s;
        }

        public void SetPracticeLabel(bool practice) => UIFactory.SetButtonLabel(_practiceToggle, "Practice: " + (practice ? "Bật" : "Tắt"));

        public void ShowResults(string levelName, int percent, float seconds, int attempts, bool practice)
        {
            _resultTitle.text = percent >= 100 ? "Hoàn thành!" : percent + "%";
            int m = (int)(seconds / 60f);
            float sec = seconds - m * 60;
            _resultBody.text = $"{levelName}{(practice ? " (practice)" : "")}\n{percent}%  ·  {m}:{sec:00.00}  ·  {attempts} lần thử";
            Show(UIScreen.Results);
        }

        public void Toast(string message, float seconds = 2f)
        {
            _toast.text = message;
            _toastTime = seconds;
            _toast.color = Color.white;
        }

        public void Tick(float dt)
        {
            if (_toastTime <= 0f) return;
            _toastTime -= dt;
            _toast.color = new Color(1, 1, 1, Mathf.Clamp01(_toastTime * 2f));
            if (_toastTime <= 0f) _toast.text = "";
        }
    }
}
