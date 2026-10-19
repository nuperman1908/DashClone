using System;
using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Vòng đời của editor trong game (FDD 5.2, E3): mở một level, chạy input, camera và phần vẽ, lưu, thoát.
    /// Chơi thử (E5) và tự lưu (E6) chưa có. GameApp gọi <see cref="Tick"/> và <see cref="Render"/> thay cho
    /// vòng chơi khi <see cref="IsOpen"/>.
    /// </summary>
    public sealed class EditorController : IDisposable
    {
        /// <summary>Lưu level; trả về null nếu thành công, ngược lại là thông báo lỗi.</summary>
        public Func<LevelData, string> SaveHandler;
        public event Action Closed;

        readonly CameraRig _rig;
        readonly WorldView _world;
        readonly Func<PhysicsConfig> _config;
        readonly Action<string> _toast;
        readonly EditorInput _input;

        public bool IsOpen { get; private set; }
        public LevelEditModel Model { get; private set; }
        public EditorToolController Tools { get; private set; }
        public EditorCamera Camera { get; }
        public EditorCanvasView Canvas { get; }
        public EditorUI UI { get; }

        int _lookRevision = -1;

        public EditorController(Transform parent, CameraRig rig, WorldView world, LevelView levelView, ObjectVisuals visuals,
            Material material, UIFactory factory, Func<PhysicsConfig> config, Action<string> toast)
        {
            _rig = rig;
            _world = world;
            _config = config;
            _toast = toast ?? (_ => { });
            Camera = new EditorCamera(rig);
            Canvas = new EditorCanvasView(parent, levelView, visuals, material);
            UI = new EditorUI(parent, factory);
            _input = new EditorInput(this);

            UI.ExitClicked += RequestExit;
            UI.SaveClicked += () => Save();
            UI.UndoClicked += () => Tools?.Key(EditorKey.Undo);
            UI.RedoClicked += () => Tools?.Key(EditorKey.Redo);
            UI.ToolClicked += t => { if (Tools != null) Tools.Tool = t; };
            UI.BrushStepClicked += step => Tools?.Key(step > 0 ? EditorKey.NextBrush : EditorKey.PrevBrush);
            UI.SnapClicked += () => Tools?.Key(EditorKey.CycleSnap);
            UI.ConfirmSave += () => { if (Save()) Close(); };
            UI.ConfirmDiscard += Close;
        }

        public void Dispose() => Canvas.Dispose();

        public void Open(LevelData level)
        {
            Model = new LevelEditModel(level);
            Tools = new EditorToolController(Model);
            Camera.View.Width = EditorViewport.DefaultWidth;
            Camera.View.Aspect = Mathf.Max(0.1f, Camera.Camera.aspect);
            Camera.View.FocusX(0f);
            Camera.Apply();
            Canvas.Bind(Tools, Camera, _config());
            _input.Reset();
            _lookRevision = -1;
            UI.SetVisible(true);
            IsOpen = true;
        }

        /// <summary>Thoát ngay, không hỏi (dùng sau hộp thoại hoặc khi không có thay đổi).</summary>
        public void Close()
        {
            if (!IsOpen) return;
            Tools.CancelGesture();
            IsOpen = false;
            UI.SetVisible(false);
            Canvas.Unbind();
            Closed?.Invoke();
        }

        /// <summary>Thoát; nếu còn thay đổi chưa lưu thì hỏi Lưu / Bỏ / Hủy (FDD 4.3).</summary>
        public void RequestExit()
        {
            if (!IsOpen) return;
            if (Model.Dirty) UI.ShowDialog();
            else Close();
        }

        public bool Save()
        {
            if (!IsOpen) return false;
            Tools.CancelGesture();
            string error = SaveHandler != null ? SaveHandler(Model.Level) : "Không có nơi lưu";
            if (error != null)
            {
                _toast("Không lưu được: " + error);
                return false;
            }
            Model.MarkSaved();
            _toast("Đã lưu");
            return true;
        }

        public void FocusStart() => Camera.View.FocusX(0f);

        public void FocusEnd()
        {
            float end = 0f;
            foreach (var o in Model.Level.Objects) end = Math.Max(end, o.X);
            Camera.View.FocusX(Mathf.Max(0f, end - Camera.View.Width * 0.5f));
        }

        public void Tick(float dt)
        {
            if (!IsOpen) return;
            _input.Update(dt);
            if (IsOpen) UI.Refresh(Tools, Camera.View, Canvas.PointerOnCanvas);
        }

        public void Render(float dt, float time)
        {
            if (!IsOpen) return;
            Camera.Apply();
            ApplyLook();
            Canvas.Render(time);
            var dummy = new PlayerState { X = Camera.View.CenterX, Y = 0.5f, Gravity = 1 };
            _world.Render(_rig, dummy, dt, true);
        }

        /// <summary>Màu nền và sàn theo level (đổi khi thông tin level đổi, kể cả undo).</summary>
        void ApplyLook()
        {
            if (_lookRevision == Model.Revision) return;
            _lookRevision = Model.Revision;
            var bg = Palette.Hex(Model.Level.BackgroundColor);
            _rig.Camera.backgroundColor = Color.Lerp(bg, Color.black, 0.1f);
            _world.SetColors(bg, Palette.Hex(Model.Level.GroundColor));
        }
    }
}
