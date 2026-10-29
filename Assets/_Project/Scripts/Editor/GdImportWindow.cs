using System;
using System.IO;
using System.Text;
using DashClone.Core;
using UnityEditor;
using UnityEngine;

namespace DashClone.EditorTools
{
    /// <summary>
    /// Nhập level Geometry Dash (file .gmd) vào game: thành level phát hành trong Data/Levels (catalog tự cập nhật)
    /// hoặc vào kho "My Levels" của người chơi. Bộ đổi nằm ở <see cref="GdImporter"/> (Core).
    /// </summary>
    public sealed class GdImportWindow : EditorWindow
    {
        const string LevelsDir = "Assets/_Project/Data/Levels";

        enum Target { GameLevels, MyLevels }

        const string LastDirPref = "DashClone.GdImport.LastDir";

        string _path = "";
        string _typedPath = "";
        string _name = "";
        string _fileName = "";
        Target _target = Target.MyLevels;
        // Không để Unity serialize level khi biên dịch lại: serializer của Unity bỏ Params (Dictionary),
        // level lưu ra sẽ mất target/dx/dy của trigger và hitbox. Sau khi nạp lại, OnEnable đọc lại từ file.
        [NonSerialized] LevelData _level;
        [NonSerialized] GdImportReport _report;
        string _issues = "";
        string _error = "";
        Vector2 _scroll;
        bool _decoration = true;
        bool _keepOrphans = true;

        [MenuItem("DashClone/Import Geometry Dash Level...", priority = 23)]
        static void Open() => GetWindow<GdImportWindow>("Import GD Level").minSize = new Vector2(460, 420);

        void OnEnable()
        {
            if (_level != null || string.IsNullOrEmpty(_path) || !File.Exists(_path)) return;
            // Unity vừa biên dịch lại: nhập lại file đang chọn, giữ tên và tên file người dùng đã gõ.
            string name = _name, fileName = _fileName;
            Load(_path);
            if (_level == null) return;
            if (!string.IsNullOrEmpty(name)) _name = name;
            if (!string.IsNullOrEmpty(fileName)) _fileName = fileName;
        }

        void OnGUI()
        {
            EditorGUILayout.LabelField("Level Geometry Dash (.gmd)", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Xuất level từ GD bằng GDShare / mod Geode thành file .gmd. Khối, gai, cưa, dốc, portal, pad, orb (kể cả nhện và orb bật/tắt), xu, " +
                "Collision Block, Item và các trigger Move (kể cả khóa theo người chơi)/Rotate/Scale/Follow/Shake/Stop/Toggle/Spawn/Touch/Collision/" +
                "Count/On Death/Random/Alpha/Color/Pulse (kể cả theo group)/Camera (Zoom/Offset/Static/Follow)/End/Hide Player/Trail/Reverse/Teleport " +
                "và Move tới group đích (tính vị trí một lần lúc kích hoạt) " +
                "được đổi; trigger kích hoạt khi chạm (touch) giữ đúng chế độ chạm. Kênh màu gồm cả P1/P2/3DL/Lbg. " +
                "Trang trí đổi sang hình gần nhất (vuông, tròn, vòng, thanh, đốm sáng, bánh răng...) và giữ kênh màu người dùng; " +
                "trigger chưa hỗ trợ (Transition, Animate...) bị bỏ hoặc xấp xỉ (xem báo cáo).",
                MessageType.None);
            bool deco = EditorGUILayout.Toggle("Nhập cả trang trí", _decoration);
            bool keep = EditorGUILayout.Toggle(new GUIContent("Giữ trigger nhắm group chưa nhập được",
                "Trigger nhắm text, trang trí lạ... vẫn được giữ (chạy vô hại, validator cảnh báo group rỗng) thay vì bị bỏ."), _keepOrphans);
            if (deco != _decoration || keep != _keepOrphans)
            {
                _decoration = deco;
                _keepOrphans = keep;
                if (_path.Length > 0 && File.Exists(_path)) Load(_path);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                _typedPath = EditorGUILayout.TextField("File", _typedPath);
                if (GUILayout.Button("Mở", GUILayout.Width(40)) && _typedPath.Trim().Length > 0)
                    Load(_typedPath.Trim().Trim('"'));
                if (GUILayout.Button("Chọn file...", GUILayout.Width(90)))
                    PickFile();
            }
            EditorGUILayout.LabelField("Có thể kéo thả file .gmd vào cửa sổ này.", EditorStyles.miniLabel);
            HandleDragAndDrop();
            if (_error.Length > 0) EditorGUILayout.HelpBox(_error, MessageType.Error);
            if (_level == null) return;

            EditorGUILayout.Space();
            _name = EditorGUILayout.TextField("Tên level", _name);
            _target = (Target)EditorGUILayout.EnumPopup("Lưu vào", _target);
            if (_target == Target.GameLevels)
                _fileName = EditorGUILayout.TextField("File trong Data/Levels", _fileName);
            else
                EditorGUILayout.HelpBox($"Kho My Levels không giới hạn số object hay trigger; level dài tối đa {LevelData.MaxLength} block, file tối đa {UserLevelStore.MaxFileBytes / (1024 * 1024)} MB.",
                    MessageType.Info);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.TextArea(_report + "\n" + _issues, EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();

            if (GUILayout.Button(_target == Target.GameLevels ? "Nhập vào level của game" : "Nhập vào My Levels", GUILayout.Height(28)))
                Save();
        }

        void PickFile()
        {
            string p = EditorUtility.OpenFilePanelWithFilters("Chọn level Geometry Dash", StartFolder(),
                new[] { "Level Geometry Dash", "gmd,txt", "Tất cả file", "*" });
            if (!string.IsNullOrEmpty(p)) Load(p);
            // Hộp thoại hệ thống chặn giữa OnGUI làm lệch layout; thoát frame GUI này cho sạch.
            GUIUtility.ExitGUI();
        }

        /// <summary>Thư mục mở hộp thoại: thư mục file đang chọn, rồi thư mục lần trước, rồi Documents.</summary>
        string StartFolder()
        {
            foreach (string candidate in new[] { _path, EditorPrefs.GetString(LastDirPref, "") })
            {
                if (string.IsNullOrWhiteSpace(candidate)) continue;
                try
                {
                    string dir = Directory.Exists(candidate) ? candidate : Path.GetDirectoryName(candidate);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) return dir;
                }
                catch (ArgumentException) { }
            }
            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        void HandleDragAndDrop()
        {
            var e = Event.current;
            if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform) return;
            var paths = DragAndDrop.paths;
            if (paths == null || paths.Length == 0) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                // Kéo từ Project window cho đường dẫn tương đối "Assets/..."; Load đổi sang tuyệt đối.
                Load(paths[0]);
            }
            e.Use();
        }

        void Load(string path)
        {
            if (Event.current != null) GUI.FocusControl(null); // OnEnable gọi ngoài OnGUI
            try { path = Path.GetFullPath(path); }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                _error = "Đường dẫn không hợp lệ: " + path;
                _level = null;
                return;
            }
            _path = path;
            _typedPath = path;
            if (!File.Exists(path))
            {
                _error = "Không thấy file: " + path;
                _level = null;
                return;
            }
            EditorPrefs.SetString(LastDirPref, Path.GetDirectoryName(path));
            _error = "";
            _level = null;
            try
            {
                _level = GdImporter.ImportGmd(File.ReadAllText(path), out _report, _decoration, _keepOrphans);
                _name = _level.Name;
                _fileName = NextFileName(_level.Name);
                var issues = LevelValidator.Check(_level);
                int errors = LevelValidator.CountErrors(issues);
                var sb = new StringBuilder();
                sb.Append("Kiểm tra: ").Append(errors).Append(" lỗi, ").Append(issues.Count - errors).AppendLine(" cảnh báo");
                foreach (var i in issues)
                    if (i.Severity == IssueSeverity.Error) sb.Append("  LỖI: ").AppendLine(i.Message);
                _issues = sb.ToString();
            }
            catch (Exception e) when (e is FormatException || e is IOException || e is InvalidDataException || e is UnauthorizedAccessException)
            {
                _error = "Không đọc được file: " + e.Message;
            }
        }

        static string NextFileName(string name)
        {
            int n = 1;
            while (File.Exists($"{LevelsDir}/level_{n:00}.json") || Directory.GetFiles(LevelsDir, $"level_{n:00}_*.json").Length > 0) n++;
            var slug = new StringBuilder();
            foreach (char c in name.ToLowerInvariant())
            {
                if (c >= 'a' && c <= 'z' || c >= '0' && c <= '9') slug.Append(c);
                else if (slug.Length > 0 && slug[slug.Length - 1] != '_') slug.Append('_');
            }
            string s = slug.ToString().Trim('_');
            return $"level_{n:00}" + (s.Length > 0 ? "_" + s : "") + ".json";
        }

        void Save()
        {
            _level.Name = _name;
            if (_target == Target.GameLevels)
            {
                string file = _fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? _fileName : _fileName + ".json";
                string path = $"{LevelsDir}/{Path.GetFileName(file)}";
                if (File.Exists(path) && !EditorUtility.DisplayDialog("Ghi đè?", $"{path} đã có. Ghi đè?", "Ghi đè", "Hủy"))
                    return;
                File.WriteAllText(path, LevelSerializer.ToJson(_level));
                // LevelImportValidator kiểm tra file và cập nhật LevelCatalog khi Unity import.
                AssetDatabase.ImportAsset(path);
                EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<TextAsset>(path));
                Debug.Log($"[GD Import] Đã ghi {path} ({_level.Objects.Count} object).\n{_report}");
            }
            else
            {
                var store = new UserLevelStore(Path.Combine(Application.persistentDataPath, "UserLevels"));
                var copy = _level.Clone();
                copy.Id = "";
                store.Save(copy);
                Debug.Log($"[GD Import] Đã lưu vào My Levels: {copy.Name} (id {copy.Id}, {copy.Objects.Count} object).\n{_report}");
            }
            _fileName = NextFileName(_name);
        }
    }
}
