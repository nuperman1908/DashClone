using System;
using DashClone.Core;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace DashClone.Game
{
    /// <summary>
    /// Đọc một nút duy nhất (chuột trái, Space, W, mũi tên lên, chạm màn hình — GDD 1) qua InputAction.
    /// Mỗi lần bấm/thả mang timestamp của Input System và được gán vào tick có thời điểm kết thúc
    /// sau timestamp đó (GDD 12: xử lý trong tick vật lý kế tiếp), thay vì gom theo frame.
    /// Ở 60 FPS một frame có 4 tick, nên độ chính xác tăng từ ≈16.7 ms lên ≈4.2 ms.
    /// </summary>
    public sealed class InputReader : IDisposable
    {
        readonly InputAction _jump;
        readonly InputTimeline _timeline = new InputTimeline();
        bool _ignoreRelease;

        public InputReader()
        {
            _jump = new InputAction("Jump", InputActionType.Button);
            _jump.AddBinding("<Keyboard>/space");
            _jump.AddBinding("<Keyboard>/w");
            _jump.AddBinding("<Keyboard>/upArrow");
            _jump.AddBinding("<Mouse>/leftButton");
            _jump.AddBinding("<Touchscreen>/primaryTouch/press");
            _jump.started += OnPress;
            _jump.canceled += OnRelease;
            _jump.Enable();
        }

        public void Dispose()
        {
            _jump.started -= OnPress;
            _jump.canceled -= OnRelease;
            _jump.Disable();
            _jump.Dispose();
        }

        void OnPress(InputAction.CallbackContext ctx)
        {
            // Bấm chuột/chạm lên nút UI không tính là nhảy (và lần thả tương ứng cũng bỏ qua).
            var device = ctx.control?.device;
            if ((device is Mouse || device is Touchscreen) && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            {
                _ignoreRelease = true;
                return;
            }
            _timeline.Push(ctx.time, true);
        }

        void OnRelease(InputAction.CallbackContext ctx)
        {
            if (_ignoreRelease)
            {
                _ignoreRelease = false;
                return;
            }
            _timeline.Push(ctx.time, false);
        }

        /// <summary>
        /// Gọi mỗi frame trước khi chạy tick: <paramref name="ticks"/> tick sẽ chạy, mỗi tick dài
        /// <paramref name="tickRealSeconds"/> giây thật, còn dư <paramref name="leftoverRealSeconds"/> chưa thành tick.
        /// </summary>
        public void BeginFrame(int ticks, double tickRealSeconds, double leftoverRealSeconds)
            => _timeline.BeginFrame(InputState.currentTime, ticks, tickRealSeconds, leftoverRealSeconds);

        /// <summary>Như trên nhưng với thời điểm "bây giờ" cho trước (test).</summary>
        public void BeginFrame(int ticks, double tickRealSeconds, double leftoverRealSeconds, double now)
            => _timeline.BeginFrame(now, ticks, tickRealSeconds, leftoverRealSeconds);

        /// <summary>Input cho tick kế tiếp trong frame: nhận mọi cạnh có timestamp ≤ thời điểm kết thúc tick.</summary>
        public TickInput NextTick() => _timeline.NextTick();

        /// <summary>Bỏ mọi cạnh đang chờ (bắt đầu lượt mới, tiếp tục sau tạm dừng).</summary>
        public void Clear()
        {
            _timeline.Clear(_jump.IsPressed());
            _ignoreRelease = false;
        }

        public static bool PausePressed()
        {
            var kb = Keyboard.current;
            return kb != null && (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame);
        }

        public static bool KeyPressed(Key key)
        {
            var kb = Keyboard.current;
            return kb != null && kb[key].wasPressedThisFrame;
        }
    }
}
