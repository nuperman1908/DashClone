using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Cài đặt của editor trong game (FDD F11, F23, F26, F27), lưu bằng PlayerPrefs như <see cref="GameSettings"/>.
    /// Không thuộc level: đổi máy thì về mặc định.
    /// </summary>
    public static class EditorSettings
    {
        static bool B(string k, bool def) => PlayerPrefs.GetInt("dash.editor." + k, def ? 1 : 0) == 1;
        static void Set(string k, bool v) => PlayerPrefs.SetInt("dash.editor." + k, v ? 1 : 0);

        // ---- Lớp hiển thị (F11)
        public static bool ShowGrid { get => B("grid", true); set => Set("grid", value); }
        /// <summary>Lưới vẽ đè lên object (bật) hay nằm dưới (tắt).</summary>
        public static bool GridOnTop { get => B("gridTop", false); set => Set("gridTop", value); }
        public static bool DarkBackground { get => B("dark", false); set => Set("dark", value); }
        public static bool ShowHitboxes { get => B("hitbox", false); set => Set("hitbox", value); }
        /// <summary>Hiện khối đặc biệt D/J/S/H/F (ẩn khi chơi).</summary>
        public static bool ShowHiddenBlocks { get => B("hiddenBlocks", true); set => Set("hiddenBlocks", value); }
        public static bool ShowTriggers { get => B("triggers", true); set => Set("triggers", value); }
        public static bool ShowTriggerLines { get => B("triggerLines", true); set => Set("triggerLines", value); }
        public static bool ShowGroupLinks { get => B("groupLinks", true); set => Set("groupLinks", value); }
        public static bool ShowGroupColors { get => B("groupColors", false); set => Set("groupColors", value); }
        /// <summary>Thanh dưới hiện thông tin object dưới con trỏ.</summary>
        public static bool ShowObjectInfo { get => B("objectInfo", true); set => Set("objectInfo", value); }

        public static int UndoLimit
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt("dash.editor.undoLimit", EditHistory.MaxCommands), EditHistory.MinLimit, EditHistory.MaxLimit);
            set => PlayerPrefs.SetInt("dash.editor.undoLimit", Mathf.Clamp(value, EditHistory.MinLimit, EditHistory.MaxLimit));
        }

        // ---- Chơi thử (F23)
        public static bool PlaytestMusic { get => B("ptMusic", true); set => Set("ptMusic", value); }
        /// <summary>Bất tử: không chết, lượt này không xác minh được.</summary>
        public static bool PlaytestInvincible { get => B("ptGod", false); set => Set("ptGod", value); }
        public static bool PlaytestShowClicks { get => B("ptClicks", false); set => Set("ptClicks", value); }
        /// <summary>Vẽ đường đi của lượt thử gần nhất trong editor.</summary>
        public static bool ShowPath { get => B("ptPath", true); set => Set("ptPath", value); }
        /// <summary>Ẩn HUD khi chơi thử.</summary>
        public static bool PlaytestHideUi { get => B("ptHideUi", false); set => Set("ptHideUi", value); }

        // ---- Nhạc (F24), cảm ứng (F27)
        public static bool SnapToGuides { get => B("snapGuides", false); set => Set("snapGuides", value); }
        public static bool Swipe { get => B("swipe", false); set => Set("swipe", value); }
        /// <summary>Đã xác nhận một lần câu "Bạn chịu trách nhiệm về quyền sử dụng bản nhạc này" (9.3).</summary>
        public static bool MusicConsent { get => B("musicConsent", false); set => Set("musicConsent", value); }

        public static void Save() => PlayerPrefs.Save();
    }
}
