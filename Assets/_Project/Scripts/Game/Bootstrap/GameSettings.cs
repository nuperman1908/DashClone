using UnityEngine;

namespace DashClone.Game
{
    /// <summary>Cài đặt người chơi, lưu bằng PlayerPrefs (GDD 9).</summary>
    public static class GameSettings
    {
        const string MusicKey = "dash.musicVolume";
        const string SfxKey = "dash.sfxVolume";
        const string OffsetKey = "dash.audioOffsetMs";
        const string HitboxKey = "dash.showHitboxes";

        public static float MusicVolume
        {
            get => PlayerPrefs.GetFloat(MusicKey, 0.7f);
            set => PlayerPrefs.SetFloat(MusicKey, Mathf.Clamp01(value));
        }

        public static float SfxVolume
        {
            get => PlayerPrefs.GetFloat(SfxKey, 0.8f);
            set => PlayerPrefs.SetFloat(SfxKey, Mathf.Clamp01(value));
        }

        /// <summary>Bù trễ âm thanh so với vật lý (ms). Dương = nhạc phát sớm hơn.</summary>
        public static int AudioOffsetMs
        {
            get => PlayerPrefs.GetInt(OffsetKey, 0);
            set => PlayerPrefs.SetInt(OffsetKey, Mathf.Clamp(value, -300, 300));
        }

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
