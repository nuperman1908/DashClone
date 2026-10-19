using DashClone.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace DashClone.Game
{
    /// <summary>
    /// Định tuyến chuột và phím của editor (FDD 6.2), tách khỏi <see cref="InputReader"/> của lúc chơi
    /// (GameApp tắt InputReader khi vào editor nên click đặt block không sinh lần nhảy nào).
    /// Đọc thiết bị theo frame; click trúng UI được xác định bằng raycast tại vị trí click.
    /// </summary>
    public sealed class EditorInput
    {
        /// <summary>Tốc độ kéo camera bằng phím mũi tên, tính theo phần độ rộng màn hình mỗi giây.</summary>
        const float ArrowPanScreensPerSecond = 0.8f;

        readonly EditorController _owner;
        Vector2 _lastPos;
        bool _hasLastPos;
        bool _leftIgnored, _rightIgnored;
        bool _panning;
        bool _leftDown, _rightDown;

        public EditorInput(EditorController owner) { _owner = owner; }

        public bool Panning => _panning;

        public void Reset()
        {
            _hasLastPos = false;
            _leftIgnored = _rightIgnored = _panning = false;
            _leftDown = _rightDown = false;
        }

        public void Update(float dt)
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            bool typing = TextFieldFocused();
            if (_owner.UI.DialogOpen)
            {
                if (kb != null && kb.escapeKey.wasPressedThisFrame) _owner.UI.HideDialog();
                _owner.Canvas.PointerOnCanvas = false;
                return;
            }
            if (kb != null && !typing) Keys(kb, dt);
            if (mouse != null) Pointer(mouse, kb != null && !typing && kb.spaceKey.isPressed, Mods(kb));
        }

        void Pointer(Mouse mouse, bool spaceHeld, EditorMods mods)
        {
            var cam = _owner.Camera;
            var tools = _owner.Tools;
            Vector2 pos = mouse.position.ReadValue();
            bool overUi = _owner.UI.IsOverUi(pos);
            Vector2 delta = _hasLastPos ? pos - _lastPos : Vector2.zero;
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
            _owner.Canvas.PointerOnCanvas = !overUi && !_panning;
            tools.PointerMove(world.x, world.y);

            Button(mouse.leftButton, EditorButton.Left, ref _leftDown, ref _leftIgnored, overUi, world, mods);
            Button(mouse.rightButton, EditorButton.Right, ref _rightDown, ref _rightIgnored, overUi, world, mods);
        }

        void Button(UnityEngine.InputSystem.Controls.ButtonControl b, EditorButton which, ref bool down, ref bool ignored, bool overUi, Vector2 world, EditorMods mods)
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

        void Keys(Keyboard kb, float dt)
        {
            var tools = _owner.Tools;
            bool ctrl = kb.ctrlKey.isPressed || kb.leftCommandKey.isPressed || kb.rightCommandKey.isPressed;
            bool shift = kb.shiftKey.isPressed;

            if (kb.escapeKey.wasPressedThisFrame && !tools.Key(EditorKey.Cancel)) _owner.RequestExit();

            if (ctrl)
            {
                if (kb.zKey.wasPressedThisFrame) tools.Key(shift ? EditorKey.Redo : EditorKey.Undo);
                if (kb.yKey.wasPressedThisFrame) tools.Key(EditorKey.Redo);
                if (kb.cKey.wasPressedThisFrame) tools.Key(EditorKey.Copy);
                if (kb.xKey.wasPressedThisFrame) tools.Key(EditorKey.Cut);
                if (kb.vKey.wasPressedThisFrame) tools.Key(EditorKey.Paste);
                if (kb.aKey.wasPressedThisFrame) tools.Key(EditorKey.SelectAll);
                if (kb.sKey.wasPressedThisFrame) _owner.Save();
            }
            else
            {
                if (kb.rKey.wasPressedThisFrame) tools.Key(EditorKey.Rotate);
                if (kb.fKey.wasPressedThisFrame) tools.Key(EditorKey.FlipX);
                if (kb.gKey.wasPressedThisFrame) tools.Key(EditorKey.FlipY);
                if (kb.qKey.wasPressedThisFrame || kb.leftBracketKey.wasPressedThisFrame) tools.Key(EditorKey.PrevBrush);
                if (kb.eKey.wasPressedThisFrame || kb.rightBracketKey.wasPressedThisFrame) tools.Key(EditorKey.NextBrush);
                if (kb.nKey.wasPressedThisFrame) tools.Key(EditorKey.CycleSnap);
                if (kb.digit1Key.wasPressedThisFrame) tools.Tool = EditorTool.Place;
                if (kb.digit2Key.wasPressedThisFrame) tools.Tool = EditorTool.Erase;
                if (kb.digit3Key.wasPressedThisFrame) tools.Tool = EditorTool.Select;
                if (kb.homeKey.wasPressedThisFrame) _owner.FocusStart();
                if (kb.endKey.wasPressedThisFrame) _owner.FocusEnd();
            }
            if (kb.deleteKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame) tools.Key(EditorKey.Delete);

            float h = (kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.leftArrowKey.isPressed ? 1f : 0f);
            float v = (kb.upArrowKey.isPressed ? 1f : 0f) - (kb.downArrowKey.isPressed ? 1f : 0f);
            if (h != 0f || v != 0f)
            {
                var view = _owner.Camera.View;
                float speed = view.Width * ArrowPanScreensPerSecond * (shift ? 3f : 1f) * dt;
                view.Pan(h * speed, v * speed);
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
