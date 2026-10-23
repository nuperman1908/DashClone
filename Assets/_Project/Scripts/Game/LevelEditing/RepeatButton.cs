using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DashClone.Game
{
    /// <summary>
    /// Nút nhấn giữ lặp lại (nút nhích của Bảng Chỉnh, FDD 14.2): <see cref="Began"/> khi nhấn, <see cref="Fired"/> ngay
    /// rồi lặp sau <see cref="Delay"/> giây mỗi <see cref="Interval"/> giây, <see cref="Ended"/> khi thả hoặc rời nút.
    /// Bên gọi gộp cả chuỗi thành một bước hoàn tác giữa Began và Ended. Thời gian do <see cref="Tick"/> cấp (frame giả lập được).
    /// </summary>
    public sealed class RepeatButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public float Delay = 0.35f;
        public float Interval = 0.06f;
        public event Action Began, Fired, Ended;

        bool _held;
        float _timer;

        public bool Held => _held;

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || _held) return;
            _held = true;
            _timer = Delay;
            Began?.Invoke();
            Fired?.Invoke();
        }

        public void OnPointerUp(PointerEventData e) => Release();
        public void OnPointerExit(PointerEventData e) => Release();
        void OnDisable() => Release();

        void Release()
        {
            if (!_held) return;
            _held = false;
            Ended?.Invoke();
        }

        public void Tick(float dt)
        {
            if (!_held) return;
            _timer -= dt;
            while (_timer <= 0f && _held)
            {
                _timer += Interval;
                Fired?.Invoke();
            }
        }
    }
}
