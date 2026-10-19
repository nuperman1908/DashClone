using System;
using System.Collections.Generic;
using DashClone.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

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
        readonly List<RaycastResult> _hits = new List<RaycastResult>();
        PointerEventData _pointerData;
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

        public bool Enabled => _jump.enabled;

        public void SetEnabled(bool on)
        {
            if (on && !_jump.enabled) _jump.Enable();
            else if (!on && _jump.enabled) _jump.Disable();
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
            // Bấm chuột/chạm lên nút UI (tạm dừng, practice...) không tính là nhảy,
            // và lần thả tương ứng cũng bỏ qua.
            var device = ctx.control?.device;
            Vector2? pos = device is Touchscreen ts ? ts.primaryTouch.position.ReadValue()
                : device is Pointer p ? p.position.ReadValue() : (Vector2?)null;
            if (pos.HasValue && OverSelectable(pos.Value))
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
        /// Raycast UI trực tiếp tại vị trí bấm, chỉ chặn khi trúng nút/slider. Không dùng
        /// EventSystem.IsPointerOverGameObject: gọi từ callback của Input System, hàm đó trả trạng thái
        /// của frame trước (ví dụ con trỏ còn "nằm trên" nút Chơi vừa bấm) nên chặn nhầm cú nhảy.
        /// </summary>
        bool OverSelectable(Vector2 screenPos)
        {
            var es = EventSystem.current;
            if (es == null) return false;
            if (_pointerData == null) _pointerData = new PointerEventData(es);
            _pointerData.Reset();
            _pointerData.position = screenPos;
            _hits.Clear();
            es.RaycastAll(_pointerData, _hits);
            for (int i = 0; i < _hits.Count; i++)
            {
                var go = _hits[i].gameObject;
                if (go != null && go.GetComponentInParent<Selectable>() != null)
                    return true;
            }
            return false;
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

        /// <summary>Số cạnh bấm/thả đang chờ giao cho tick (chẩn đoán).</summary>
        public int Pending => _timeline.Pending;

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
