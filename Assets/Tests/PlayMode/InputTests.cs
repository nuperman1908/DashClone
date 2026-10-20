using DashClone.Core;
using DashClone.Game;
using NUnit.Framework;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace DashClone.Tests
{
    /// <summary>
    /// InputReader với thiết bị ảo của Input System: binding, timestamp và gán vào tick.
    /// (Không nạp scene: module UI dùng chung action mặc định với hệ input thật, xung đột với fixture.)
    /// </summary>
    public class InputTests : InputTestFixture
    {
        const double T = 1.0 / 240.0;
        Keyboard _keyboard;
        Mouse _mouse;
        InputReader _reader;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _reader = new InputReader();
        }

        public override void TearDown()
        {
            _reader.Dispose();
            base.TearDown();
        }

        TickInput[] Frame(int ticks, double now = double.NaN)
        {
            if (double.IsNaN(now)) _reader.BeginFrame(ticks, T, 0.0);
            else _reader.BeginFrame(ticks, T, 0.0, now);
            var result = new TickInput[ticks];
            for (int i = 0; i < ticks; i++) result[i] = _reader.NextTick();
            return result;
        }

        [Test]
        public void Space_Press_Reaches_A_Tick()
        {
            Press(_keyboard.spaceKey);
            var ticks = Frame(4);
            Assert.That(System.Array.Exists(ticks, t => t.Pressed), Is.True);
            Assert.That(ticks[3].Held, Is.True);
            Release(_keyboard.spaceKey);
            var after = Frame(4);
            Assert.That(after[3].Held, Is.False);
        }

        [TestCase("w")]
        [TestCase("upArrow")]
        public void Other_Keys_Are_Bound(string key)
        {
            Press((UnityEngine.InputSystem.Controls.KeyControl)_keyboard[key]);
            Assert.That(System.Array.Exists(Frame(4), t => t.Pressed), Is.True);
        }

        [Test]
        public void Mouse_Left_Button_Is_Bound()
        {
            Press(_mouse.leftButton);
            Assert.That(System.Array.Exists(Frame(4), t => t.Pressed), Is.True);
        }

        [Test]
        public void Press_Is_Placed_By_Timestamp_Within_The_Frame()
        {
            // Bấm ở thời điểm 2.5 tick trước "bây giờ": frame 4 tick kết thúc lúc now → thuộc tick index 1.
            const double now = 10.0;
            currentTime = now;
            Press(_keyboard.spaceKey, time: now - 2.5 * T, queueEventOnly: true);
            InputSystem.Update();
            var ticks = Frame(4, now);
            Assert.That(ticks[0].Pressed, Is.False);
            Assert.That(ticks[1].Pressed, Is.True);
            Assert.That(ticks[0].Held, Is.False, "Tick trước lần bấm không được tính là giữ");
        }

        [Test]
        public void Two_Taps_In_One_Frame_Are_Not_Merged()
        {
            const double now = 20.0;
            currentTime = now;
            Press(_keyboard.spaceKey, time: now - 3.5 * T, queueEventOnly: true);
            Release(_keyboard.spaceKey, time: now - 3.2 * T, queueEventOnly: true);
            Press(_keyboard.spaceKey, time: now - 1.5 * T, queueEventOnly: true);
            InputSystem.Update();
            int presses = 0;
            foreach (var t in Frame(4, now)) if (t.Pressed) presses++;
            Assert.That(presses, Is.EqualTo(2));
        }
    }

    /// <summary>Click lên nút UI không nhảy; click chỗ trống thì nhảy (raycast tại vị trí bấm).</summary>
    public class InputUiFilterTests : InputTestFixture
    {
        const double T = 1.0 / 240.0;
        Mouse _mouse;
        InputReader _reader;
        UnityEngine.GameObject _ui;

        public override void Setup()
        {
            base.Setup();
            _mouse = InputSystem.AddDevice<Mouse>();
            // Dọn UI do test trước để lại (scene Main có thể còn màn kết quả với nút che màn hình).
            foreach (var c in UnityEngine.Object.FindObjectsByType<UnityEngine.Canvas>())
                UnityEngine.Object.DestroyImmediate(c.transform.root.gameObject);
            foreach (var es in UnityEngine.Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>())
                UnityEngine.Object.DestroyImmediate(es.gameObject);
            _ui = new UnityEngine.GameObject("UI test");
            _ui.AddComponent<UnityEngine.EventSystems.EventSystem>();
            var canvasGo = new UnityEngine.GameObject("Canvas", typeof(UnityEngine.RectTransform));
            canvasGo.transform.SetParent(_ui.transform, false);
            var canvas = canvasGo.AddComponent<UnityEngine.Canvas>();
            canvas.renderMode = UnityEngine.RenderMode.ScreenSpaceOverlay;
            canvasGo.AddComponent<UnityEngine.UI.GraphicRaycaster>();
            var buttonGo = new UnityEngine.GameObject("Button", typeof(UnityEngine.RectTransform));
            buttonGo.transform.SetParent(canvasGo.transform, false);
            var rt = (UnityEngine.RectTransform)buttonGo.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = UnityEngine.Vector2.zero;
            rt.anchoredPosition = new UnityEngine.Vector2(10, 10);
            rt.sizeDelta = new UnityEngine.Vector2(100, 100);
            buttonGo.AddComponent<UnityEngine.UI.Image>();
            buttonGo.AddComponent<UnityEngine.UI.Button>();
            UnityEngine.Canvas.ForceUpdateCanvases();
            _reader = new InputReader();
        }

        public override void TearDown()
        {
            _reader.Dispose();
            UnityEngine.Object.DestroyImmediate(_ui);
            base.TearDown();
        }

        bool PressedAt(UnityEngine.Vector2 pos)
        {
            Set(_mouse.position, pos);
            Press(_mouse.leftButton);
            InputSystem.Update();
            _reader.BeginFrame(4, T, 0.0);
            bool pressed = false;
            for (int i = 0; i < 4; i++) pressed |= _reader.NextTick().Pressed;
            Release(_mouse.leftButton);
            InputSystem.Update();
            _reader.BeginFrame(4, T, 0.0);
            for (int i = 0; i < 4; i++) _reader.NextTick();
            return pressed;
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator Click_On_Button_Does_Not_Jump()
        {
            yield return null; // GraphicRaycaster bỏ qua Graphic chưa được render lần nào (depth = -1)
            yield return null;
            Assert.That(PressedAt(new UnityEngine.Vector2(50, 50)), Is.False);
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator Click_Away_From_Button_Jumps_Even_Right_After_Button_Click()
        {
            yield return null;
            yield return null;
            Assert.That(PressedAt(new UnityEngine.Vector2(50, 50)), Is.False);
            // Không di chuột theo kiểu "hover": ngay lần bấm kế tiếp ở chỗ trống phải được tính.
            Assert.That(PressedAt(new UnityEngine.Vector2(600, 400)), Is.True);
        }
    }

    /// <summary>
    /// Input đi qua đúng đường của game: GameApp tự tạo InputReader trong Awake. Đây là đường mà smoke test
    /// (chạy bằng replay) không phủ; thiếu test này nên lỗi "click không nhảy được" đã lọt qua.
    /// </summary>
    public class GameAppInputTests : InputTestFixture
    {
        Keyboard _keyboard;
        Mouse _mouse;
        GameApp _app;

        public override void Setup()
        {
            base.Setup();
            // Test trước có thể đã nạp scene Main (GameApp, EventSystem, màn Level của tôi còn sống): xóa đi để cú bấm
            // không rơi vào nút của GameApp cũ.
            foreach (var old in UnityEngine.Object.FindObjectsByType<GameApp>(UnityEngine.FindObjectsSortMode.None))
                UnityEngine.Object.DestroyImmediate(old.gameObject);
            foreach (var es in UnityEngine.Object.FindObjectsByType<UnityEngine.EventSystems.EventSystem>(UnityEngine.FindObjectsSortMode.None))
                UnityEngine.Object.DestroyImmediate(es.gameObject);
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            GameApp.CreateEventSystem = false;
            _app = new UnityEngine.GameObject("GameApp (test)").AddComponent<GameApp>();
            _app.ManualStepping = true;
            var level = new LevelData { Name = "input" };
            level.Objects.Add(new LevelObject(ObjectType.FinishLine, 500f, 0f));
            _app.StartCustomLevel(level, 0f, false);
            for (int i = 0; i < 5; i++) _app.AdvanceFrame(1f / 60f);
        }

        public override void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_app.gameObject);
            var cam = UnityEngine.Camera.main;
            if (cam != null) UnityEngine.Object.DestroyImmediate(cam.gameObject);
            GameApp.CreateEventSystem = true;
            base.TearDown();
        }

        float JumpHeightAfter(System.Action press, System.Action release)
        {
            Assert.That(_app.Input.Enabled, Is.True, "InputAction của game phải đang bật");
            press();
            float maxY = 0f;
            for (int i = 0; i < 20; i++)
            {
                _app.AdvanceFrame(1f / 60f);
                maxY = UnityEngine.Mathf.Max(maxY, _app.Simulation.Players[0].Y);
            }
            release();
            return maxY;
        }

        [Test]
        public void Space_Jumps_In_Game()
        {
            float y = JumpHeightAfter(() => Press(_keyboard.spaceKey), () => Release(_keyboard.spaceKey));
            Assert.That(y, Is.GreaterThan(1.5f), $"Còn {_app.Input.Pending} cạnh chưa giao cho tick");
        }

        [Test]
        public void Mouse_Click_Jumps_In_Game()
        {
            Set(_mouse.position, new UnityEngine.Vector2(400, 300));
            float y = JumpHeightAfter(() => Press(_mouse.leftButton), () => Release(_mouse.leftButton));
            Assert.That(y, Is.GreaterThan(1.5f), $"Còn {_app.Input.Pending} cạnh chưa giao cho tick");
        }

        [Test]
        public void Jumps_Again_After_Respawn()
        {
            // Chết rồi hồi sinh (Restart xóa hàng đợi input) vẫn nhảy được.
            _app.Simulation.Players[0].Y = 0.5f;
            _app.StartCustomLevel(new LevelData { Name = "again", Objects = { new LevelObject(ObjectType.Spike, 3.5f, 0.5f), new LevelObject(ObjectType.FinishLine, 500f, 0f) } }, 0f, false);
            // Chạy tới đúng lúc vừa hồi sinh (chết ở gai rồi hồi sinh), rồi bấm ngay.
            for (int i = 0; i < 300 && _app.Attempts < 2; i++) _app.AdvanceFrame(1f / 60f);
            Assert.That(_app.Attempts, Is.GreaterThanOrEqualTo(2));
            float y = JumpHeightAfter(() => Press(_keyboard.spaceKey), () => Release(_keyboard.spaceKey));
            Assert.That(y, Is.GreaterThan(1.5f));
        }
    }
}
