using DashClone.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace DashClone.Game
{
    /// <summary>
    /// Định tuyến chuột, phím và chạm của editor (FDD 6.2), tách khỏi <see cref="InputReader"/> của lúc chơi
    /// (GameApp tắt InputReader khi vào editor nên click đặt block không sinh lần nhảy nào).
    /// Đọc thiết bị theo frame; click trúng UI được xác định bằng raycast tại vị trí click.
    /// Chạm (E8): hai ngón luôn kéo + chụm zoom; một ngón vẽ / chọn khi bật Swipe, không thì kéo camera và chạm nhẹ là bấm.
    /// </summary>
    public sealed class EditorInput
    {
        /// <summary>Tốc độ kéo camera bằng phím mũi tên, tính theo phần độ rộng màn hình mỗi giây.</summary>
        const float ArrowPanScreensPerSecond = 0.8f;
        const float NudgeDelay = 0.35f, NudgeInterval = 0.07f;
        /// <summary>Ngón di chuyển ít hơn bấy nhiêu pixel thì coi là chạm nhẹ (bấm), không phải kéo.</summary>
        const float TapSlopPx = 24f;

        readonly EditorController _owner;
        Vector2 _lastPos;
        bool _hasLastPos;
        bool _leftIgnored, _rightIgnored;
        bool _panning;
        bool _leftDown, _rightDown;
        int _nudgeX, _nudgeY;
        float _nudgeTimer;

        // Chạm
        int _touchMode; // 0 không, 1 một ngón (đang quyết), 2 một ngón vẽ, 3 một ngón kéo camera, 4 hai ngón
        Vector2 _touchStart, _touchLast;
        float _pinchDist;
        Vector2 _pinchMid;
        bool _touchIgnored;

        public EditorInput(EditorController owner) { _owner = owner; }

        public bool Panning => _panning;
        /// <summary>Thiết bị chạm vừa được dùng (ẩn bản mờ của cọ, gợi ý bố cục cảm ứng).</summary>
        public bool LastWasTouch { get; private set; }

        public void Reset()
        {
            _hasLastPos = false;
            _leftIgnored = _rightIgnored = _panning = false;
            _leftDown = _rightDown = false;
            _touchMode = 0;
            EndNudge();
        }

        public void Update(float dt)
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool typing = TextFieldFocused() || _owner.UI.Typing;
            if (_owner.UI.DialogOpen)
            {
                if (kb != null && kb.escapeKey.wasPressedThisFrame) _owner.UI.HideDialog();
                _owner.Canvas.PointerOnCanvas = false;
                return;
            }
            if (kb != null && !typing) Keys(kb, dt);
            else EndNudge();
            if (!_owner.IsOpen || _owner.IsPlaytesting) return;
            if (Touchscreen.current != null && Touch(Touchscreen.current)) return;
            if (mouse != null) Pointer(mouse, kb != null && !typing && kb.spaceKey.isPressed, Mods(kb));
        }

        // ------------------------------------------------------------ Chuột

        void Pointer(Mouse mouse, bool spaceHeld, EditorMods mods)
        {
            var cam = _owner.Camera;
            var tools = _owner.Tools;
            Vector2 pos = mouse.position.ReadValue();
            bool overUi = _owner.UI.IsOverUi(pos);
            Vector2 delta = _hasLastPos ? pos - _lastPos : Vector2.zero;
            if (_hasLastPos && delta.sqrMagnitude > 0.01f) LastWasTouch = false;
            _lastPos = pos;
            _hasLastPos = true;

            // Kéo camera: chuột giữa, hoặc Space + chuột trái.
            bool leftPressed = mouse.leftButton.wasPressedThisFrame;
            if (!_panning && !overUi && !tools.Busy && (mouse.middleButton.wasPressedThisFrame || (leftPressed && spaceHeld)))
            {
                _panning = true;
                if (leftPressed) _leftIgnored = true;
            }
            if (_panning)
            {
                cam.PanPixels(delta);
                if (!mouse.middleButton.isPressed && !(spaceHeld && mouse.leftButton.isPressed)) _panning = false;
            }

            if (!overUi)
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll != 0f)
                {
                    // Windows báo 120 mỗi nấc, nền tảng khác báo 1; quy về số nấc.
                    float notches = Mathf.Abs(scroll) >= 20f ? scroll / 120f : scroll;
                    cam.ZoomAtScreen(Mathf.Clamp(notches, -5f, 5f), pos);
                }
            }

            Vector2 world = cam.ScreenToWorld(pos);
            _owner.Canvas.PointerOnCanvas = !overUi && !_panning && !LastWasTouch;
            tools.PointerMove(world.x, world.y);

            Button(mouse.leftButton, EditorButton.Left, ref _leftDown, ref _leftIgnored, overUi, world, mods);
            Button(mouse.rightButton, EditorButton.Right, ref _rightDown, ref _rightIgnored, overUi, world, mods);
        }

        void Button(ButtonControl b, EditorButton which, ref bool down, ref bool ignored, bool overUi, Vector2 world, EditorMods mods)
        {
            var tools = _owner.Tools;
            if (b.wasPressedThisFrame && !down)
            {
                down = true;
                // Bấm lên UI (hoặc đã dùng để kéo camera) thì cả lần bấm này không chạm vào level.
                if (overUi || _panning) ignored = true;
                if (!ignored) tools.PointerDown(which, world.x, world.y, mods);
            }
            if (down && !b.isPressed)
            {
                down = false;
                if (!ignored) tools.PointerUp(which, world.x, world.y);
                ignored = false;
            }
        }

        // ------------------------------------------------------------ Chạm (E8, F27)

        /// <summary>Xử lý chạm; trả về true nếu có ngón trên màn (bỏ qua chuột giả lập từ chạm).</summary>
        bool Touch(Touchscreen ts)
        {
            int active = 0;
            TouchControl t0 = null, t1 = null;
            foreach (var t in ts.touches)
            {
                if (!t.press.isPressed) continue;
                if (active == 0) t0 = t; else if (active == 1) t1 = t;
                active++;
            }
            var tools = _owner.Tools;
            var cam = _owner.Camera;
            if (active == 0)
            {
                if (_touchMode == 0) return false;
                // Nhấc ngón.
                if (_touchMode == 1 && !_touchIgnored)
                {
                    // Chạm nhẹ: bấm đúng một lần tại chỗ (đặt / xóa / chọn theo công cụ).
                    var w = cam.ScreenToWorld(_touchStart);
                    tools.PointerMove(w.x, w.y);
                    tools.PointerDown(EditorButton.Left, w.x, w.y);
                    tools.PointerUp(EditorButton.Left, w.x, w.y);
                }
                else if (_touchMode == 2)
                {
                    var w = cam.ScreenToWorld(_touchLast);
                    tools.PointerUp(EditorButton.Left, w.x, w.y);
                }
                _touchMode = 0;
                return true;
            }
            LastWasTouch = true;
            _owner.Canvas.PointerOnCanvas = false;

            if (active >= 2)
            {
                Vector2 a = t0.position.ReadValue(), b = t1.position.ReadValue();
                Vector2 mid = (a + b) * 0.5f;
                float dist = Mathf.Max(1f, Vector2.Distance(a, b));
                if (_touchMode != 4)
                {
                    // Ngón thứ hai: hủy nét đang vẽ, chuyển sang kéo + zoom.
                    if (_touchMode == 2) tools.CancelGesture();
                    _touchMode = 4;
                    _pinchDist = dist;
                    _pinchMid = mid;
                    return true;
                }
                cam.PanPixels(mid - _pinchMid);
                var focus = cam.ScreenToWorld(mid);
                cam.View.ZoomAt(_pinchDist / dist, focus.x, focus.y);
                _pinchDist = dist;
                _pinchMid = mid;
                return true;
            }

            Vector2 pos = t0.position.ReadValue();
            if (_touchMode == 0)
            {
                _touchMode = 1;
                _touchStart = _touchLast = pos;
                _touchIgnored = _owner.UI.IsOverUi(pos);
                return true;
            }
            if (_touchMode == 4 || _touchIgnored) { _touchLast = pos; return true; }
            if (_touchMode == 1 && (pos - _touchStart).magnitude > TapSlopPx)
            {
                if (EditorSettings.Swipe)
                {
                    _touchMode = 2;
                    var w = cam.ScreenToWorld(_touchStart);
                    tools.PointerMove(w.x, w.y);
                    tools.PointerDown(EditorButton.Left, w.x, w.y);
                }
                else _touchMode = 3;
            }
            if (_touchMode == 2)
            {
                var w = cam.ScreenToWorld(pos);
                tools.PointerMove(w.x, w.y);
            }
            else if (_touchMode == 3) cam.PanPixels(pos - _touchLast);
            _touchLast = pos;
            return true;
        }

        // ------------------------------------------------------------ Phím

        void Keys(Keyboard kb, float dt)
        {
            var tools = _owner.Tools;
            bool ctrl = kb.ctrlKey.isPressed || kb.leftCommandKey.isPressed || kb.rightCommandKey.isPressed;
            bool shift = kb.shiftKey.isPressed;
            bool alt = kb.altKey.isPressed;

            if (_owner.IsPlaytesting) return; // lúc chơi thử GameApp xử lý phím

            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (_owner.UI.PopupOpen) _owner.UI.HidePopups();
                else if (_owner.CameraMusicPlaying) _owner.ToggleCameraMusic();
                else if (!tools.Key(EditorKey.Cancel)) _owner.RequestExit();
            }
            if (kb.f1Key.wasPressedThisFrame) _owner.UI.ToggleKeymap();
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
            {
                if (ctrl) _owner.ToggleCameraMusic();
                else _owner.Playtest(shift);
                return;
            }
            if (kb.bKey.wasPressedThisFrame && _owner.CameraMusicPlaying) _owner.TapGuideline();

            // Ctrl+số lưu, Alt+số gọi lại vị trí camera (F22).
            for (int d = 0; d <= 9; d++)
            {
                if (!DigitPressed(kb, d)) continue;
                if (ctrl) _owner.SaveBookmark(d);
                else if (alt) _owner.RecallBookmark(d);
            }

            if (ctrl)
            {
                if (kb.zKey.wasPressedThisFrame) tools.Key(shift ? EditorKey.Redo : EditorKey.Undo);
                if (kb.yKey.wasPressedThisFrame) tools.Key(EditorKey.Redo);
                if (kb.cKey.wasPressedThisFrame) tools.Key(EditorKey.Copy);
                if (kb.xKey.wasPressedThisFrame) tools.Key(EditorKey.Cut);
                if (kb.vKey.wasPressedThisFrame) tools.Key(EditorKey.Paste);
                if (kb.dKey.wasPressedThisFrame) tools.Key(EditorKey.Duplicate);
                if (kb.aKey.wasPressedThisFrame) tools.Key(shift ? EditorKey.SelectSameType : EditorKey.SelectAll);
                if (kb.sKey.wasPressedThisFrame) _owner.Save();
                if (shift && kb.leftArrowKey.wasPressedThisFrame) tools.Key(EditorKey.SelectLeft);
                if (shift && kb.rightArrowKey.wasPressedThisFrame) tools.Key(EditorKey.SelectRight);
            }
            else if (!alt)
            {
                if (kb.rKey.wasPressedThisFrame) tools.Key(shift ? EditorKey.RotateCcw : EditorKey.Rotate);
                if (kb.tKey.wasPressedThisFrame) tools.Key(shift ? EditorKey.Rotate45Ccw : EditorKey.Rotate45);
                if (kb.fKey.wasPressedThisFrame) tools.Key(EditorKey.FlipX);
                if (kb.gKey.wasPressedThisFrame) tools.Key(EditorKey.FlipY);
                if (kb.qKey.wasPressedThisFrame || kb.leftBracketKey.wasPressedThisFrame) tools.Key(EditorKey.PrevBrush);
                if (kb.eKey.wasPressedThisFrame || kb.rightBracketKey.wasPressedThisFrame) tools.Key(EditorKey.NextBrush);
                if (kb.nKey.wasPressedThisFrame) tools.Key(EditorKey.CycleSnap);
                if (kb.mKey.wasPressedThisFrame) tools.Key(EditorKey.CycleNudge);
                if (kb.iKey.wasPressedThisFrame) tools.Key(EditorKey.Eyedropper);
                if (kb.digit1Key.wasPressedThisFrame) tools.Tool = EditorTool.Place;
                if (kb.digit2Key.wasPressedThisFrame) tools.Tool = EditorTool.Erase;
                if (kb.digit3Key.wasPressedThisFrame) tools.Tool = EditorTool.Select;
                if (kb.homeKey.wasPressedThisFrame) _owner.FocusStart();
                if (kb.endKey.wasPressedThisFrame) _owner.FocusEnd();
            }
            if (kb.deleteKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame) tools.Key(EditorKey.Delete);

            int h = (kb.rightArrowKey.isPressed ? 1 : 0) - (kb.leftArrowKey.isPressed ? 1 : 0);
            int v = (kb.upArrowKey.isPressed ? 1 : 0) - (kb.downArrowKey.isPressed ? 1 : 0);
            if (alt && !ctrl)
            {
                // Alt + mũi tên: nhích vùng chọn (14.2); giữ phím lặp lại, cả chuỗi là một bước hoàn tác.
                Nudge(h, v, dt);
                return;
            }
            EndNudge();
            if ((h != 0 || v != 0) && !ctrl)
            {
                var view = _owner.Camera.View;
                float speed = view.Width * ArrowPanScreensPerSecond * (shift ? 3f : 1f) * dt;
                view.Pan(h * speed, v * speed);
            }
        }

        void Nudge(int h, int v, float dt)
        {
            var tools = _owner.Tools;
            if (h == 0 && v == 0) { EndNudge(); return; }
            if (h != _nudgeX || v != _nudgeY)
            {
                if (_nudgeX == 0 && _nudgeY == 0) tools.Model.BeginStroke("Nhích");
                _nudgeX = h;
                _nudgeY = v;
                _nudgeTimer = NudgeDelay;
                tools.Nudge(h, v);
                return;
            }
            _nudgeTimer -= dt;
            while (_nudgeTimer <= 0f)
            {
                _nudgeTimer += NudgeInterval;
                tools.Nudge(h, v);
            }
        }

        void EndNudge()
        {
            if (_nudgeX == 0 && _nudgeY == 0) return;
            _nudgeX = _nudgeY = 0;
            _owner.Tools?.Model.EndStroke();
        }

        static bool DigitPressed(Keyboard kb, int d)
        {
            switch (d)
            {
                case 0: return kb.digit0Key.wasPressedThisFrame;
                case 1: return kb.digit1Key.wasPressedThisFrame;
                case 2: return kb.digit2Key.wasPressedThisFrame;
                case 3: return kb.digit3Key.wasPressedThisFrame;
                case 4: return kb.digit4Key.wasPressedThisFrame;
                case 5: return kb.digit5Key.wasPressedThisFrame;
                case 6: return kb.digit6Key.wasPressedThisFrame;
                case 7: return kb.digit7Key.wasPressedThisFrame;
                case 8: return kb.digit8Key.wasPressedThisFrame;
                default: return kb.digit9Key.wasPressedThisFrame;
            }
        }

        static EditorMods Mods(Keyboard kb)
        {
            if (kb == null) return EditorMods.None;
            var m = EditorMods.None;
            if (kb.shiftKey.isPressed) m |= EditorMods.Shift;
            if (kb.ctrlKey.isPressed) m |= EditorMods.Ctrl;
            return m;
        }

        static bool TextFieldFocused()
        {
            var es = EventSystem.current;
            var go = es != null ? es.currentSelectedGameObject : null;
            if (go == null) return false;
            var field = go.GetComponent<InputField>();
            return field != null && field.isFocused;
        }
    }
}
