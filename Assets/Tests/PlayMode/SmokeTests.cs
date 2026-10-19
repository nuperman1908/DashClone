using System.Collections;
using DashClone.Core;
using DashClone.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DashClone.Tests
{
    /// <summary>
    /// Smoke test PlayMode (TECH_PLAN 8.2): nạp scene Main, tự chơi level bằng replay đã ghi và đạt cột kết thúc.
    /// Bất kỳ lỗi console nào trong lúc chạy cũng làm test thất bại (mặc định của Unity Test Framework).
    /// Frame chạy bằng <see cref="GameApp.AdvanceFrame"/> nên không phụ thuộc tốc độ máy hay focus cửa sổ.
    /// </summary>
    public class SmokeTests
    {
        const float Frame = 1f / 60f;

        static IEnumerator LoadMain()
        {
            SceneManager.LoadScene("Main");
            yield return null;
            yield return null;
            Assert.That(GameApp.Instance, Is.Not.Null, "Scene Main phải có GameApp");
            GameApp.Instance.ManualStepping = true;
        }

        [UnityTest]
        public IEnumerator Menu_Shows_On_Start()
        {
            yield return LoadMain();
            Assert.That(GameApp.Instance.CurrentScreen, Is.EqualTo(UIScreen.Menu));
        }

        [UnityTest]
        public IEnumerator Level_Autoplay_Reaches_Finish([Values(0, 1, 2, 3)] int level)
        {
            yield return LoadMain();
            var app = GameApp.Instance;
            var replay = Replay.FromJson(app.Catalog.ReplayFor(level).text);
            app.StartLevel(level, false, replay);

            int maxFrames = Mathf.CeilToInt(replay.Length / (float)PhysicsConfig.TickRate / Frame) + 180;
            for (int f = 0; f < maxFrames && app.CurrentScreen != UIScreen.Results; f++)
            {
                app.AdvanceFrame(Frame);
                if (f % 120 == 0) yield return null; // cho Unity render/xử lý sự kiện thỉnh thoảng
            }
            Assert.That(app.LastRunCompleted, Is.True, $"Dừng ở x = {app.Simulation?.Players[0].X:0.0}");
            Assert.That(app.CurrentScreen, Is.EqualTo(UIScreen.Results));
            Assert.That(app.Attempts, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator User_Level_Plays_And_Bad_Id_Does_Not_Throw()
        {
            yield return LoadMain();
            var app = GameApp.Instance;
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dashclone_ui_" + System.Guid.NewGuid().ToString("N"));
            var store = new UserLevelStore(dir);
            app.UseUserStore(store);
            try
            {
                var level = store.Create("test");
                level.Objects.Add(new LevelObject(ObjectType.Spike, 12.5f, 0.5f));
                store.Save(level);

                app.StartUserLevel(level.Id, false);
                Assert.That(app.CurrentScreen, Is.EqualTo(UIScreen.Hud));
                for (int f = 0; f < 60 * 3 && app.Attempts < 2; f++) app.AdvanceFrame(Frame);
                Assert.That(app.Attempts, Is.GreaterThanOrEqualTo(2), "Chết ở gai rồi hồi sinh");

                LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Không nạp được level"));
                app.StartUserLevel("khong-hop-le", false);
                Assert.That(app.CurrentScreen, Is.EqualTo(UIScreen.Hud), "Level lỗi không đổi màn hình");
            }
            finally
            {
                app.UseUserStore(null);
                if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true);
            }
        }

        [UnityTest]
        public IEnumerator Death_Respawns_And_Counts_Attempt()
        {
            yield return LoadMain();
            var app = GameApp.Instance;
            app.StartLevel(0, false);
            // Không bấm gì: chết ở gai đầu tiên (x ≈ 16) rồi hồi sinh.
            for (int f = 0; f < 60 * 4 && app.Attempts < 2; f++)
                app.AdvanceFrame(Frame);
            Assert.That(app.Attempts, Is.EqualTo(2));
            Assert.That(app.Simulation.Status, Is.EqualTo(SimStatus.Running));
            Assert.That(app.Simulation.Players[0].X, Is.LessThan(5f), "Hồi sinh từ đầu level");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Practice_Respawns_At_Checkpoint()
        {
            yield return LoadMain();
            var app = GameApp.Instance;
            var replay = Replay.FromJson(app.Catalog.ReplayFor(0).text);
            app.StartLevel(0, true, replay);
            for (int f = 0; f < 60 * 5; f++) app.AdvanceFrame(Frame);
            float cpX = app.Simulation.Players[0].X;
            app.PlaceCheckpoint();
            app.StopAutoplay(); // từ đây không bấm gì → chết
            for (int f = 0; f < 60 * 8 && app.Attempts < 2; f++) app.AdvanceFrame(Frame);
            Assert.That(app.Attempts, Is.EqualTo(2));
            Assert.That(app.Simulation.Players[0].X, Is.EqualTo(cpX).Within(0.5f), "Hồi sinh tại checkpoint");
            yield return null;
        }
    }
}
