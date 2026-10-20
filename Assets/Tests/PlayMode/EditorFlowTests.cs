using System.Collections;
using System.IO;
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
    /// Luồng E4–E11 của editor trong game (FDD 10.1): inspector với mọi loại object, chơi thử rồi về editor, xác minh,
    /// tự lưu, bộ giải chia lát, nhạc người chơi (wav sinh bằng code), xuất / nhập zip, không rò AudioClip.
    /// Frame chạy bằng AdvanceFrame; UnityWebRequest (nạp nhạc) cần thêm vài frame thật nên test yield giữa các bước.
    /// </summary>
    public class EditorFlowTests
    {
        const float Frame = 1f / 60f;
        string _dir;
        UserLevelStore _store;

        IEnumerator Setup()
        {
            SceneManager.LoadScene("Main");
            yield return null;
            yield return null;
            Assert.That(GameApp.Instance, Is.Not.Null);
            GameApp.Instance.ManualStepping = true;
            FilePicker.AllowNative = false;
            _dir = Path.Combine(Path.GetTempPath(), "dashclone_flow_" + System.Guid.NewGuid().ToString("N"));
            _store = new UserLevelStore(_dir);
            GameApp.Instance.UseUserStore(_store);
        }

        [TearDown]
        public void TearDown()
        {
            var app = GameApp.Instance;
            if (app != null)
            {
                if (app.InPlaytest) app.ReturnToEditor();
                if (app.Editor != null && app.Editor.IsOpen) app.Editor.Close();
                app.UseUserStore(null);
                app.SimSpeedMultiplier = 1f;
            }
            FilePicker.AllowNative = true;
            if (_dir != null && Directory.Exists(_dir)) Directory.Delete(_dir, true);
            _dir = null;
        }

        static void Step(GameApp app, int frames)
        {
            for (int i = 0; i < frames; i++) app.AdvanceFrame(Frame);
        }

        /// <summary>Chờ tới khi điều kiện đúng, vừa chạy frame giả vừa nhường frame thật (UnityWebRequest).</summary>
        static IEnumerator Until(GameApp app, System.Func<bool> cond, int maxFrames = 600)
        {
            for (int i = 0; i < maxFrames && !cond(); i++)
            {
                Step(app, 1);
                yield return null;
            }
            Assert.That(cond(), Is.True, "hết thời gian chờ");
        }

        LevelData FlatLevel(float finishX = 12f)
        {
            var level = _store.Create("test");
            level.Objects.Clear();
            level.Objects.Add(new LevelObject(ObjectType.FinishLine, finishX, 0f));
            _store.Save(level);
            return level;
        }

        /// <summary>WAV PCM 16-bit mono 1 giây (sóng sin) để test chèn nhạc mà không cần file ngoài.</summary>
        static string WriteWav(string dir, float seconds = 1f)
        {
            int rate = 22050, n = (int)(rate * seconds);
            var path = Path.Combine(dir, "test_song.wav");
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + n * 2);
                w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                w.Write(n * 2);
                for (int i = 0; i < n; i++) w.Write((short)(Mathf.Sin(i * 0.05f) * 8000f));
            }
            return path;
        }

        // ------------------------------------------------------------ E4

        [UnityTest]
        public IEnumerator Inspector_Builds_For_Every_Object_Type_And_Level_Info()
        {
            yield return Setup();
            var app = GameApp.Instance;
            var level = FlatLevel(200f);
            app.OpenInGameEditor(level.Id);
            var tools = app.Editor.Tools;
            float x = 2.5f;
            foreach (var t in EditorPalette.All)
            {
                if (t == ObjectType.FinishLine) continue;
                tools.SetBrush(t);
                tools.PointerMove(x, 2.5f);
                tools.PointerDown(EditorButton.Left, x, 2.5f);
                tools.PointerUp(EditorButton.Left, x, 2.5f);
                x += 2f;
            }
            Step(app, 2);
            foreach (var o in app.Editor.Model.Level.Objects.ToList())
            {
                app.Editor.Model.Select(new[] { o });
                Step(app, 2); // dựng inspector cho đúng loại này
            }
            app.Editor.Model.SelectAll();
            Step(app, 2);
            app.Editor.Model.SelectNone();
            Step(app, 2);
            Assert.That(app.Editor.Canvas.BakeFailures, Is.EqualTo(0));
            Assert.That(app.Editor.Issues, Is.Not.Null);

            // Lớp hiển thị bật hết, vẽ vài frame không lỗi.
            EditorSettings.ShowHitboxes = EditorSettings.ShowGroupColors = EditorSettings.GridOnTop = EditorSettings.DarkBackground = true;
            EditorSettings.ShowTriggers = EditorSettings.ShowHiddenBlocks = false;
            app.Editor.Canvas.Invalidate();
            Step(app, 3);
            EditorSettings.ShowHitboxes = EditorSettings.ShowGroupColors = EditorSettings.GridOnTop = EditorSettings.DarkBackground = false;
            EditorSettings.ShowTriggers = EditorSettings.ShowHiddenBlocks = true;
            Step(app, 1);
        }

        [UnityTest]
        public IEnumerator Bookmarks_Save_And_Recall_Camera()
        {
            yield return Setup();
            var app = GameApp.Instance;
            app.OpenInGameEditor(FlatLevel().Id);
            var v = app.Editor.Camera.View;
            v.CenterX = 40f;
            app.Editor.SaveBookmark(2);
            v.CenterX = 5f;
            app.Editor.RecallBookmark(2);
            Assert.That(v.CenterX, Is.EqualTo(40f).Within(1e-3f));
            Assert.That(app.Editor.Model.Dirty, Is.True, "vị trí camera lưu cùng level");
            Step(app, 1);
        }

        // ------------------------------------------------------------ E5, E6

        [UnityTest]
        public IEnumerator Playtest_Returns_To_Editor_With_Camera_Selection_And_Trace()
        {
            yield return Setup();
            var app = GameApp.Instance;
            var level = FlatLevel(400f);
            level.Objects.Add(new LevelObject(ObjectType.Spike, 8.5f, 0.5f));
            _store.Save(level);
            app.OpenInGameEditor(level.Id);
            var spike = app.Editor.Model.Level.Objects.First(o => o.Type == ObjectType.Spike);
            app.Editor.Model.Select(new[] { spike });
            app.Editor.Camera.View.CenterX = 33f;
            Step(app, 2);

            app.Editor.Playtest(false);
            Assert.That(app.InPlaytest, Is.True);
            Assert.That(app.Editor.IsPlaytesting, Is.True);
            Assert.That(app.Input.Enabled, Is.True, "chơi thử thì bật input của lúc chơi");
            Assert.That(app.Editor.UI.Visible, Is.False);
            Assert.That(app.Simulation, Is.Not.Null);
            yield return Until(app, () => app.Editor.Trace.HasDeath, 300);

            app.ReturnToEditor();
            Assert.That(app.InPlaytest, Is.False);
            Assert.That(app.Editor.IsPlaytesting, Is.False);
            Assert.That(app.CurrentScreen, Is.EqualTo(UIScreen.Editor));
            Assert.That(app.Input.Enabled, Is.False);
            Assert.That(app.Editor.Camera.View.CenterX, Is.EqualTo(33f).Within(1e-3f));
            Assert.That(app.Editor.Model.Selection, Is.EquivalentTo(new[] { spike }));
            Assert.That(app.Editor.Trace.Death.x, Is.EqualTo(8.5f).Within(1.5f), "cờ điểm chết ở gai");
            Assert.That(app.Editor.Trace.Path.Count, Is.GreaterThan(0));
            Step(app, 2);
        }

        [UnityTest]
        public IEnumerator Winning_Playtest_From_Start_Verifies_But_Invincible_Does_Not()
        {
            yield return Setup();
            var app = GameApp.Instance;
            app.SimSpeedMultiplier = 4f;
            var level = FlatLevel(12f);
            level.Objects.Add(new LevelObject(ObjectType.Spike, 6.5f, 0.5f));
            _store.Save(level);
            app.OpenInGameEditor(level.Id);

            EditorSettings.PlaytestInvincible = true;
            app.Editor.Playtest(false);
            yield return Until(app, () => app.LastRunCompleted, 600);
            app.ReturnToEditor();
            Assert.That(app.Editor.PendingVerification, Is.Null, "bất tử không xác minh được");
            Assert.That(_store.Find(level.Id).Verified, Is.False);
            EditorSettings.PlaytestInvincible = false;

            // Gỡ gai rồi thắng thật: level chưa lưu nên chờ lưu.
            app.Editor.Model.Select(app.Editor.Model.Level.Objects.Where(o => o.Type == ObjectType.Spike));
            app.Editor.Model.DeleteSelection();
            app.Editor.Playtest(false);
            yield return Until(app, () => app.LastRunCompleted, 600);
            app.ReturnToEditor();
            Assert.That(app.Editor.PendingVerification, Is.Not.Null);
            Assert.That(app.Editor.Save(), Is.True);
            Assert.That(_store.Find(level.Id).Verified, Is.True, "lưu thì đánh dấu Đã xác minh");
            Assert.That(LevelVerifier.Verify(_store.Load(level.Id), _store.LoadVerification(level.Id), new PhysicsConfig()), Is.True,
                "replay xác minh chạy lại được trên Core");

            // Sửa một object: mất xác minh.
            var model = app.Editor.Model;
            model.Place(ObjectType.Block, 3.5f, 4.5f);
            app.Editor.Save();
            Assert.That(_store.Find(level.Id).Verified, Is.False);
        }

        [UnityTest]
        public IEnumerator Autosave_Is_Offered_After_Unclean_Exit()
        {
            yield return Setup();
            var app = GameApp.Instance;
            var level = FlatLevel();
            app.OpenInGameEditor(level.Id);
            app.Editor.Model.Place(ObjectType.Block, 4.5f, 0.5f);
            app.Editor.AutosaveNow();
            // "Thoát đột ngột": đóng không hỏi, không lưu, không xóa bản tự lưu.
            app.Editor.Close();
            Assert.That(_store.HasNewerAutosave(level.Id), Is.True);
            app.OpenInGameEditor(level.Id);
            Assert.That(app.Editor.UI.DialogOpen, Is.True, "hỏi khôi phục bản tự lưu");
            Step(app, 1);
        }

        // ------------------------------------------------------------ E7

        [UnityTest]
        public IEnumerator Solver_Runs_In_Slices_And_Finds_A_Path()
        {
            yield return Setup();
            var app = GameApp.Instance;
            var level = FlatLevel(40f);
            foreach (float x in new[] { 10.5f, 20.5f, 30.5f }) level.Objects.Add(new LevelObject(ObjectType.Spike, x, 0.5f));
            _store.Save(level);
            app.OpenInGameEditor(level.Id);
            app.Editor.ToggleSolver();
            Assert.That(app.Editor.Solver.State, Is.EqualTo(SolverState.Running));
            int frames = 0;
            while (app.Editor.Solver.State == SolverState.Running && frames < 2000)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Step(app, 1);
                frames++;
            }
            Assert.That(app.Editor.Solver.State, Is.EqualTo(SolverState.Solved));
            Assert.That(app.Editor.UI.DialogOpen, Is.True, "báo có đường thắng");
        }

        // ------------------------------------------------------------ E9

        [UnityTest]
        public IEnumerator User_Music_Insert_Save_Play_And_Missing_File_Fallback()
        {
            yield return Setup();
            var app = GameApp.Instance;
            var level = FlatLevel(400f);
            app.OpenInGameEditor(level.Id);
            string wav = WriteWav(_dir);
            app.Editor.StageMusicFile(wav);
            yield return Until(app, () => app.Editor.Model.Level.HasUserSong, 600);
            Assert.That(app.MusicLoader.Clip, Is.Not.Null);
            Assert.That(app.Editor.Model.Level.MusicName, Is.EqualTo("test_song.wav"));
            Assert.That(app.Editor.Save(), Is.True);
            Assert.That(_store.FindMusic(level.Id), Does.EndWith(".music.wav"));

            // Undo gỡ nhạc vừa chèn (lệnh thông tin level).
            Assert.That(app.Editor.Model.Undo(), Is.True);
            Assert.That(app.Editor.Model.Level.HasUserSong, Is.False);
            app.Editor.Model.Redo();
            app.Editor.Close();
            Assert.That(app.MusicLoader.Clip, Is.Null, "rời editor thì giải phóng clip");

            app.StartUserLevel(level.Id, false);
            yield return Until(app, () => app.Simulation != null, 600);
            Assert.That(app.MusicLoader.Clip, Is.Not.Null, "nạp nhạc trước khi vào level");
            Step(app, 30);

            // Xóa file nhạc: vẫn chơi được với nhạc tự sinh.
            app.UI.Toast("");
            File.Delete(_store.FindMusic(level.Id));
            app.StartUserLevel(level.Id, false);
            yield return Until(app, () => app.Simulation != null, 60);
            Step(app, 10);
        }

        [UnityTest]
        public IEnumerator Fake_Music_File_Is_Rejected()
        {
            yield return Setup();
            var app = GameApp.Instance;
            var level = FlatLevel();
            app.OpenInGameEditor(level.Id);
            string fake = Path.Combine(_dir, "fake.ogg");
            File.WriteAllBytes(fake, new byte[] { (byte)'M', (byte)'Z', 0, 0, 1, 2, 3, 4 });
            app.Editor.StageMusicFile(fake);
            Step(app, 5);
            Assert.That(app.Editor.Model.Level.HasUserSong, Is.False);
            Assert.That(Directory.GetFiles(_dir, "*.music*"), Is.Empty);
        }

        [UnityTest]
        public IEnumerator Entering_Music_Level_Repeatedly_Does_Not_Leak_Clips()
        {
            yield return Setup();
            var app = GameApp.Instance;
            var level = FlatLevel(400f);
            level.Song = LevelData.UserSong;
            level.MusicHash = _store.StageMusic(level.Id, File.ReadAllBytes(WriteWav(_dir, 0.5f)), "wav");
            _store.Save(level);
            int baseline = UserMusicLoader.LiveClips;
            for (int i = 0; i < 20; i++)
            {
                app.StartUserLevel(level.Id, false);
                yield return Until(app, () => app.Simulation != null && !app.MusicLoader.Busy, 600);
                Step(app, 2);
                app.UI.HideDialog();
                // Thoát về menu: giải phóng clip.
                typeof(GameApp).GetMethod("ShowMenu", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(app, null);
            }
            Assert.That(UserMusicLoader.LiveClips, Is.LessThanOrEqualTo(baseline));
        }

        // ------------------------------------------------------------ E10

        [UnityTest]
        public IEnumerator Export_Then_Import_Into_Empty_Store_Keeps_Level_Music_And_Verification()
        {
            yield return Setup();
            var app = GameApp.Instance;
            var level = FlatLevel(14f);
            level.Name = "Xuất thử";
            level.Song = LevelData.UserSong;
            level.MusicName = "test_song.wav";
            level.MusicHash = _store.StageMusic(level.Id, File.ReadAllBytes(WriteWav(_dir, 0.5f)), "wav");
            _store.Save(level);
            var replay = new LevelSolver().Solve(new GameSimulation(LevelBaker.Bake(_store.Load(level.Id), new PhysicsConfig()), new PhysicsConfig()));
            replay.LevelHash = LevelHash.Compute(_store.Load(level.Id));
            Assert.That(_store.SaveVerification(level.Id, replay), Is.True);

            string zip = Path.Combine(_dir, "out.zip");
            Assert.That(app.ExportTo(zip, _store.Load(level.Id), _store.FindMusic(level.Id), _store.LoadVerification(level.Id)), Is.Null);
            Assert.That(Directory.GetFiles(_dir, "*.tmp"), Is.Empty);

            // Kho mới (máy khác).
            var otherDir = _dir + "_other";
            var other = new UserLevelStore(otherDir);
            app.UseUserStore(other);
            try
            {
                var p = LevelPackage.Open(File.ReadAllBytes(zip), new PhysicsConfig());
                Assert.That(p.ReplayVerified, Is.True);
                Assert.That(app.ImportContents(p, null, out var imported), Is.Null);
                var e = other.Find(imported.Id);
                Assert.That(e.Verified, Is.True);
                Assert.That(e.Imported, Is.True);
                Assert.That(LevelHash.Compute(other.Load(imported.Id)), Is.EqualTo(LevelHash.Compute(_store.Load(level.Id))));
                CollectionAssert.AreEqual(File.ReadAllBytes(_store.FindMusic(level.Id)), File.ReadAllBytes(other.FindMusic(imported.Id)));
                Assert.That(other.FindByOrigin(level.Id).Count, Is.EqualTo(1), "Id gốc giữ để phát hiện trùng");
            }
            finally
            {
                app.UseUserStore(_store);
                Directory.Delete(otherDir, true);
            }
            yield return null;
        }
    }
}
