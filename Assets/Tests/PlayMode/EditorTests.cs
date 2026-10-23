using System.Collections;
using System.Linq;
using DashClone.Core;
using DashClone.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace DashClone.Tests
{
    /// <summary>
    /// Editor trong game (FDD E3, mục 10.1): mở, đặt object, lưu, thoát, mở lại; input của lúc chơi bị tắt khi sửa.
    /// Thao tác đi qua <see cref="EditorToolController"/> (lớp mà EditorInput gọi) vì InputTestFixture không dùng chung
    /// được với EventSystem của scene (xem ghi chú môi trường). Frame chạy bằng AdvanceFrame.
    /// </summary>
    public class EditorTests
    {
        const float Frame = 1f / 60f;
        string _dir;
        UserLevelStore _store;

        static IEnumerator LoadMain()
        {
            SceneManager.LoadScene("Main");
            yield return null;
            yield return null;
            Assert.That(GameApp.Instance, Is.Not.Null);
            GameApp.Instance.ManualStepping = true;
        }

        IEnumerator Setup()
        {
            yield return LoadMain();
            _dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dashclone_editor_" + System.Guid.NewGuid().ToString("N"));
            _store = new UserLevelStore(_dir);
            GameApp.Instance.UseUserStore(_store);
        }

        [TearDown]
        public void TearDown()
        {
            if (GameApp.Instance != null)
            {
                if (GameApp.Instance.Editor != null && GameApp.Instance.Editor.IsOpen) GameApp.Instance.Editor.Close();
                GameApp.Instance.UseUserStore(null);
            }
            if (_dir != null && System.IO.Directory.Exists(_dir)) System.IO.Directory.Delete(_dir, true);
            _dir = null;
        }

        static void Step(GameApp app, int frames)
        {
            for (int i = 0; i < frames; i++) app.AdvanceFrame(Frame);
        }

        [UnityTest]
        public IEnumerator Place_Save_Exit_Reopen_Keeps_Objects_And_Disables_Jump_Input()
        {
            yield return Setup();
            var app = GameApp.Instance;
            var level = _store.Create("test");

            app.OpenInGameEditor(level.Id);
            Assert.That(app.Editor.IsOpen, Is.True);
            Assert.That(app.CurrentScreen, Is.EqualTo(UIScreen.Editor));
            Assert.That(app.Input.Enabled, Is.False, "InputReader phải tắt khi đang sửa (click đặt block không được nhảy)");
            Step(app, 3);

            var tools = app.Editor.Tools;
            tools.PointerMove(5.2f, 0.7f);
            tools.PointerDown(EditorButton.Left, 5.2f, 0.7f);
            tools.PointerMove(8.2f, 0.7f);
            tools.PointerUp(EditorButton.Left, 8.2f, 0.7f);
            Step(app, 3);
            Assert.That(app.Editor.Model.Level.Objects.Count(o => o.Type == ObjectType.Block), Is.EqualTo(4));
            Assert.That(app.Editor.Model.Dirty, Is.True);
            Assert.That(app.Editor.Canvas.BakeFailures, Is.EqualTo(0));

            Assert.That(app.Editor.Save(), Is.True);
            Assert.That(app.Editor.Model.Dirty, Is.False);
            app.Editor.RequestExit();
            Assert.That(app.Editor.IsOpen, Is.False);
            Assert.That(app.CurrentScreen, Is.EqualTo(UIScreen.MyLevels));
            Assert.That(app.Input.Enabled, Is.True, "Rời editor thì bật lại input");

            Assert.That(_store.Load(level.Id).Objects.Count(o => o.Type == ObjectType.Block), Is.EqualTo(4));
            app.OpenInGameEditor(level.Id);
            Assert.That(app.Editor.Model.Level.Objects.Count(o => o.Type == ObjectType.Block), Is.EqualTo(4));
            Step(app, 2);
        }

        [UnityTest]
        public IEnumerator Exit_With_Unsaved_Changes_Asks_First()
        {
            yield return Setup();
            var app = GameApp.Instance;
            var level = _store.Create("test");
            app.OpenInGameEditor(level.Id);
            var tools = app.Editor.Tools;
            tools.PointerDown(EditorButton.Left, 3.5f, 0.5f);
            tools.PointerUp(EditorButton.Left, 3.5f, 0.5f);

            app.Editor.RequestExit();
            Assert.That(app.Editor.IsOpen, Is.True, "Còn thay đổi chưa lưu thì không thoát ngay");
            Assert.That(app.Editor.UI.DialogOpen, Is.True);
            Step(app, 2);
            app.Editor.Close(); // "Bỏ thay đổi"
            Assert.That(app.CurrentScreen, Is.EqualTo(UIScreen.MyLevels));
            Assert.That(_store.Load(level.Id).Objects.Any(o => o.Type == ObjectType.Block), Is.False);
        }

        [UnityTest]
        public IEnumerator Camera_Zoom_And_Pan_Stay_In_Bounds_While_Rendering()
        {
            yield return Setup();
            var app = GameApp.Instance;
            var level = _store.Create("test");
            app.OpenInGameEditor(level.Id);
            var cam = app.Editor.Camera;
            cam.ZoomAtScreen(-30f, new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
            Step(app, 1);
            Assert.That(cam.View.Width, Is.EqualTo(EditorViewport.MaxWidth).Within(1e-3f));
            cam.PanPixels(new Vector2(1e6f, 1e6f));
            Step(app, 1);
            Assert.That(cam.View.BottomY, Is.GreaterThanOrEqualTo(-EditorViewport.BelowGround - 1e-3f));
            Assert.That(Camera.main.orthographicSize, Is.EqualTo(cam.View.Height * 0.5f).Within(1e-3f));
        }

        [UnityTest]
        public IEnumerator Bad_Id_Shows_Error_And_Stays_On_My_Levels()
        {
            yield return Setup();
            var app = GameApp.Instance;
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Không mở được level"));
            app.OpenInGameEditor("khong-hop-le");
            Assert.That(app.Editor.IsOpen, Is.False);
            Assert.That(app.CurrentScreen, Is.EqualTo(UIScreen.MyLevels));
        }
    }
}
