using DashClone.Core;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace DashClone.Game
{
    /// <summary>
    /// Đọc một nút duy nhất (chuột trái, Space, W, mũi tên lên, chạm màn hình — GDD 1) và chia
    /// thành input cho từng tick. Lần bấm trong frame được giao cho tick đầu tiên chạy sau đó;
    /// nếu frame không có tick nào thì giữ lại cho frame sau, không bị mất.
    /// </summary>
    public sealed class InputReader
    {
        bool _pendingPress;
        bool _held;
        bool _pointerHeld;

        /// <summary>Gọi một lần mỗi frame trước khi chạy tick.</summary>
        public void Poll()
        {
            bool pressed = false;
            bool held = false;

            var kb = Keyboard.current;
            if (kb != null)
            {
                pressed |= kb.spaceKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame;
                held |= kb.spaceKey.isPressed || kb.wKey.isPressed || kb.upArrowKey.isPressed;
            }

            // Chuột/chạm trên nút UI không tính là nhảy.
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.leftButton.wasPressedThisFrame && !overUi)
                {
                    pressed = true;
                    _pointerHeld = true;
                }
                if (!mouse.leftButton.isPressed)
                    _pointerHeld = false;
            }
            var touch = Touchscreen.current;
            if (touch != null)
            {
                var t = touch.primaryTouch;
                if (t.press.wasPressedThisFrame && !IsTouchOverUi(t.touchId.ReadValue()))
                {
                    pressed = true;
                    _pointerHeld = true;
                }
                if (t.press.isPressed && _pointerHeld)
                    held = true;
            }
            held |= _pointerHeld;

            if (pressed)
                _pendingPress = true;
            _held = held;
        }

        static bool IsTouchOverUi(int touchId)
            => EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(touchId);

        /// <summary>Input cho tick kế tiếp. Lần bấm chưa giao chỉ được giao một lần.</summary>
        public TickInput NextTick()
        {
            bool pressed = _pendingPress;
            _pendingPress = false;
            return new TickInput { Held = _held || pressed, Pressed = pressed };
        }

        /// <summary>Bỏ lần bấm đang chờ (ví dụ lúc bắt đầu lượt mới sau khi bấm nút menu).</summary>
        public void Clear()
        {
            _pendingPress = false;
            _pointerHeld = false;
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
