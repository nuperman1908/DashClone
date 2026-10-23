using UnityEngine;

namespace DashClone.Game
{
    /// <summary>Cài đặt người chơi, lưu bằng PlayerPrefs (GDD 9).</summary>
    public static class GameSettings
    {
        const string HitboxKey = "dash.showHitboxes";

        public static bool ShowHitboxes
        {
            get => PlayerPrefs.GetInt(HitboxKey, 0) == 1;
            set => PlayerPrefs.SetInt(HitboxKey, value ? 1 : 0);
        }

        public static int BestPercent(string level, bool practice)
            => PlayerPrefs.GetInt($"dash.best.{(practice ? "p" : "n")}.{level}", 0);

        public static void ReportPercent(string level, bool practice, int percent)
        {
            if (percent > BestPercent(level, practice))
                PlayerPrefs.SetInt($"dash.best.{(practice ? "p" : "n")}.{level}", percent);
        }

        public static void Save() => PlayerPrefs.Save();
    }
}
