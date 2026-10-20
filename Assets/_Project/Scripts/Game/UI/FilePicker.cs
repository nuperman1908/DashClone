using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UI;

namespace DashClone.Game
{
    /// <summary>
    /// Chọn / lưu file (FDD 9.2.1). Windows: hộp thoại gốc qua comdlg32 (thư viện có sẵn của hệ điều hành, không thêm plugin).
    /// Nền tảng khác (hoặc khi hộp thoại gốc lỗi): trình duyệt file đơn giản trong game, chỉ duyệt
    /// <c>persistentDataPath/Imports</c> và <c>Exports</c>, kèm nút "Mở thư mục".
    /// </summary>
    public sealed class FilePicker
    {
        public static string ImportsDir => Ensure(Path.Combine(Application.persistentDataPath, "Imports"));
        public static string ExportsDir => Ensure(Path.Combine(Application.persistentDataPath, "Exports"));
        /// <summary>Tắt để test không bật hộp thoại chặn luồng.</summary>
        public static bool AllowNative = true;

        static string Ensure(string dir)
        {
            Directory.CreateDirectory(dir);
            return dir;
        }

        readonly FileBrowserUI _browser;

        public FilePicker(Transform parent, UIFactory f) { _browser = new FileBrowserUI(parent, f); }

        public bool BrowserOpen => _browser.Visible;
        public FileBrowserUI Browser => _browser;

        public static bool NativeAvailable =>
            AllowNative && (Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.WindowsEditor);

        /// <summary>Chọn file để mở. <paramref name="extensions"/> không có dấu chấm ("zip", "ogg").</summary>
        public void Open(string title, string[] extensions, Action<string> picked)
        {
            if (NativeAvailable)
            {
                try
                {
                    string path = NativeDialog.Open(title, extensions, ImportsDir);
                    if (path != null) picked(path);
                    return;
                }
                catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is MarshalDirectiveException)
                {
                    Debug.LogWarning("Hộp thoại gốc không dùng được, chuyển sang trình duyệt trong game: " + e.Message);
                }
            }
            _browser.Show(title, ImportsDir, extensions, picked);
        }

        /// <summary>Chọn nơi lưu; không có hộp thoại gốc thì lưu thẳng vào thư mục Exports.</summary>
        public void Save(string title, string defaultName, string extension, Action<string> picked)
        {
            if (NativeAvailable)
            {
                try
                {
                    string path = NativeDialog.Save(title, defaultName, extension, ExportsDir);
                    if (path != null) picked(path);
                    return;
                }
                catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException || e is MarshalDirectiveException)
                {
                    Debug.LogWarning("Hộp thoại gốc không dùng được: " + e.Message);
                }
            }
            picked(UniquePath(ExportsDir, defaultName));
        }

        public static string UniquePath(string dir, string fileName)
        {
            string path = Path.Combine(dir, fileName);
            string stem = Path.GetFileNameWithoutExtension(fileName), ext = Path.GetExtension(fileName);
            for (int i = 2; File.Exists(path) && i < 1000; i++) path = Path.Combine(dir, $"{stem} ({i}){ext}");
            return path;
        }

        public void Tick() => _browser.Tick();

        // ------------------------------------------------------------ comdlg32

        static class NativeDialog
        {
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            struct OpenFileName
            {
                public int lStructSize;
                public IntPtr hwndOwner;
                public IntPtr hInstance;
                public string lpstrFilter;
                public string lpstrCustomFilter;
                public int nMaxCustFilter;
                public int nFilterIndex;
                public IntPtr lpstrFile;
                public int nMaxFile;
                public string lpstrFileTitle;
                public int nMaxFileTitle;
                public string lpstrInitialDir;
                public string lpstrTitle;
                public int Flags;
                public short nFileOffset;
                public short nFileExtension;
                public string lpstrDefExt;
                public IntPtr lCustData;
                public IntPtr lpfnHook;
                public string lpTemplateName;
                public IntPtr pvReserved;
                public int dwReserved;
                public int FlagsEx;
            }

            [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            static extern bool GetOpenFileNameW(ref OpenFileName ofn);

            [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            static extern bool GetSaveFileNameW(ref OpenFileName ofn);

            [DllImport("user32.dll")]
            static extern IntPtr GetActiveWindow();

            const int OFN_FILEMUSTEXIST = 0x1000, OFN_PATHMUSTEXIST = 0x800, OFN_NOCHANGEDIR = 0x8, OFN_OVERWRITEPROMPT = 0x2, OFN_EXPLORER = 0x80000;
            const int MaxPath = 4096;

            static string Filter(string[] exts)
            {
                var pattern = string.Join(";", Array.ConvertAll(exts, e => "*." + e));
                return $"{string.Join(", ", exts)} ({pattern})\0{pattern}\0\0";
            }

            static string Run(bool save, string title, string[] exts, string initialDir, string defaultName)
            {
                IntPtr buf = Marshal.AllocHGlobal(MaxPath * 2);
                try
                {
                    var initial = (defaultName ?? "") + "\0";
                    var chars = initial.ToCharArray();
                    Marshal.Copy(chars, 0, buf, Math.Min(chars.Length, MaxPath - 1));
                    Marshal.WriteInt16(buf, Math.Min(chars.Length, MaxPath - 1) * 2, 0);
                    var ofn = new OpenFileName
                    {
                        lStructSize = Marshal.SizeOf(typeof(OpenFileName)),
                        hwndOwner = GetActiveWindow(),
                        lpstrFilter = Filter(exts),
                        nFilterIndex = 1,
                        lpstrFile = buf,
                        nMaxFile = MaxPath,
                        lpstrInitialDir = initialDir,
                        lpstrTitle = title,
                        lpstrDefExt = exts.Length > 0 ? exts[0] : null,
                        Flags = OFN_EXPLORER | OFN_NOCHANGEDIR | OFN_PATHMUSTEXIST | (save ? OFN_OVERWRITEPROMPT : OFN_FILEMUSTEXIST),
                    };
                    bool ok = save ? GetSaveFileNameW(ref ofn) : GetOpenFileNameW(ref ofn);
                    return ok ? Marshal.PtrToStringUni(buf) : null;
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }

            public static string Open(string title, string[] exts, string dir) => Run(false, title, exts, dir, null);
            public static string Save(string title, string name, string ext, string dir) => Run(true, title, new[] { ext }, dir, name);
        }
    }

    /// <summary>Trình duyệt file trong game (dự phòng của <see cref="FilePicker"/>): danh sách file theo đuôi trong một thư mục.</summary>
    public sealed class FileBrowserUI
    {
        readonly UIFactory _f;
        readonly RectTransform _root, _list;
        readonly Text _title, _dir;
        string _folder;
        string[] _exts;
        Action<string> _picked;

        public bool Visible => _root.gameObject.activeSelf;

        public FileBrowserUI(Transform parent, UIFactory f)
        {
            _f = f;
            var canvasGo = new GameObject("FileBrowser", typeof(RectTransform));
            canvasGo.transform.SetParent(parent, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            var dim = f.Panel("Dim", canvasGo.transform, new Color(0, 0, 0, 0.6f));
            UIFactory.Stretch(dim.rectTransform);
            var box = f.Panel("Box", dim.transform, new Color(0.06f, 0.08f, 0.14f, 0.98f));
            UIFactory.Place(box.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1100f, 780f));
            _title = f.Label(box.transform, "", 32, TextAnchor.MiddleLeft, UIFactory.Accent);
            Anchor(_title.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -60), new Vector2(-24, -10));
            _dir = f.Label(box.transform, "", 18, TextAnchor.MiddleLeft, new Color(1, 1, 1, 0.6f));
            Anchor(_dir.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -100), new Vector2(-24, -60));
            var host = UIFactory.Rect("ListHost", box.transform);
            Anchor(host, Vector2.zero, Vector2.one, new Vector2(20, 110), new Vector2(-20, -110));
            _list = f.ScrollArea(host, 8f);
            var row = UIFactory.Rect("Buttons", box.transform);
            Anchor(row, new Vector2(0, 0), new Vector2(1, 0), new Vector2(20, 20), new Vector2(-20, 96));
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 16;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = true;
            f.Button(row, "Mở thư mục", () => Application.OpenURL(new Uri(_folder).AbsoluteUri), 26);
            f.Button(row, "Làm mới", Refresh, 26);
            f.Button(row, "Hủy", Hide, 26);
            _root = (RectTransform)canvasGo.transform;
            _root.gameObject.SetActive(false);
        }

        static void Anchor(RectTransform rt, Vector2 min, Vector2 max, Vector2 offMin, Vector2 offMax)
        {
            rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = offMin; rt.offsetMax = offMax;
        }

        public void Show(string title, string folder, string[] exts, Action<string> picked)
        {
            _folder = folder;
            _exts = exts;
            _picked = picked;
            _title.text = title;
            _dir.text = "Chép file vào: " + folder;
            _root.gameObject.SetActive(true);
            Refresh();
        }

        public void Hide() => _root.gameObject.SetActive(false);

        public void Tick()
        {
            if (Visible && UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame) Hide();
        }

        /// <summary>Đường dẫn các file đang liệt kê (test).</summary>
        public readonly List<string> Files = new List<string>();

        public void Pick(string path)
        {
            Hide();
            _picked?.Invoke(path);
        }

        void Refresh()
        {
            for (int i = _list.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(_list.GetChild(i).gameObject);
            Files.Clear();
            try
            {
                foreach (var file in Directory.GetFiles(_folder))
                {
                    string ext = Path.GetExtension(file).TrimStart('.').ToLowerInvariant();
                    if (Array.IndexOf(_exts, ext) >= 0) Files.Add(file);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            Files.Sort(StringComparer.OrdinalIgnoreCase);
            if (Files.Count == 0)
            {
                var t = _f.Label(_list, $"Chưa có file .{string.Join(" / .", _exts)} nào. Chép file vào thư mục trên rồi bấm Làm mới.", 26, TextAnchor.MiddleCenter, new Color(1, 1, 1, 0.7f));
                t.gameObject.AddComponent<LayoutElement>().preferredHeight = 120f;
                return;
            }
            foreach (var file in Files)
            {
                string p = file;
                long kb = new FileInfo(file).Length / 1024;
                var b = _f.Button(_list, $"{Path.GetFileName(file)}   ({kb} KB)", () => Pick(p), 24, 64f);
                b.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
            }
        }
    }
}
