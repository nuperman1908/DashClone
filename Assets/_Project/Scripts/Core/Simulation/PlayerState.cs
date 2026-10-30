using System;

namespace DashClone.Core
{
    /// <summary>Input của một tick (TECH_PLAN 3). Ghi theo số tick, không theo giờ thực.</summary>
    [Serializable]
    public struct TickInput
    {
        /// <summary>Nút đang được giữ trong tick này.</summary>
        public bool Held;
        /// <summary>Nút vừa được bấm ở tick này (cạnh lên).</summary>
        public bool Pressed;

        public static readonly TickInput None = default;
        public static TickInput Hold => new TickInput { Held = true };
        public static TickInput Press => new TickInput { Held = true, Pressed = true };

        public override string ToString() => Pressed ? "Press" : Held ? "Hold" : "-";
    }

    /// <summary>Trạng thái một icon người chơi. Struct để sao chép rẻ (checkpoint, nội suy, bộ giải).</summary>
    [Serializable]
    public struct PlayerState
    {
        /// <summary>Tâm hitbox (block).</summary>
        public float X;
        public float Y;
        /// <summary>Vận tốc dọc trong hệ thế giới (block/s).</summary>
        public float VelY;
        /// <summary>+1 trọng lực bình thường (rơi xuống), -1 đảo ngược.</summary>
        public int Gravity;
        public FormKind Form;
        public bool Mini;

        public bool OnGround;
        public bool OnCeiling;
        /// <summary>Đang đứng trên vùng khối J (tắt auto-jump).</summary>
        public bool OnJZone;
        public bool Alive;

        /// <summary>Có một lần bấm chưa dùng và nút vẫn đang giữ (dùng cho orb, ball, UFO, spider...).</summary>
        public bool PressBuffered;
        public bool RobotBoosting;
        public int RobotHoldTicks;
        public bool Dashing;
        public float DashVelY;
        /// <summary>
        /// Vừa được pad/orb đẩy (m_isAccelerating của game gốc): ship/UFO chưa bị kẹp vận tốc cho tới khi
        /// vận tốc trở lại khoảng thường.
        /// </summary>
        public bool Boosted;
        /// <summary>
        /// Vừa đảo trọng lực bằng pad/orb/portal: các object đảo trọng lực khác bị bỏ qua cho tới khi người chơi
        /// rời hết vùng chạm của chúng (dãy pad liền nhau chỉ đảo một lần).
        /// </summary>
        public bool GravityLock;

        /// <summary>Vùng chơi có biên (ship, ball, UFO, wave, spider, swing, dual).</summary>
        public bool HasCorridor;
        public float CorridorBottom;
        public float CorridorTop;

        public float LocalVelY => VelY * Gravity;
    }

    public enum SimStatus : byte
    {
        Running,
        Dead,
        Completed,
    }

    public enum SimEventType : byte
    {
        Jump,
        Land,
        Died,
        Completed,
        Portal,
        Pad,
        Orb,
        GravityFlip,
        Teleport,
        FormChanged,
        /// <summary>Trigger theo x vừa chạy (Object = chỉ số trigger).</summary>
        Script,
        /// <summary>Nhặt xu (Object = chỉ số xu).</summary>
        Coin,
        /// <summary>Nhặt vật phẩm đếm (Object = chỉ số pickup).</summary>
        Item,
        /// <summary>Khối chức năng vừa tác dụng (khối lực, khối Toggle). Presentation có thể bỏ qua.</summary>
        Special,
    }

    public struct SimEvent
    {
        public SimEventType Type;
        public int Player;
        /// <summary>Chỉ số object đã bake liên quan, -1 nếu không có.</summary>
        public int Object;
        public int Tick;
    }

    /// <summary>Bộ đệm sự kiện cố định cho Presentation đọc rồi xóa mỗi frame (không cấp phát).</summary>
    public sealed class SimEventBuffer
    {
        readonly SimEvent[] _items = new SimEvent[256];
        public int Count { get; private set; }

        public SimEvent this[int i] => _items[i];

        public void Add(SimEventType type, int player, int obj, int tick)
        {
            if (Count >= _items.Length)
                return;
            _items[Count++] = new SimEvent { Type = type, Player = player, Object = obj, Tick = tick };
        }

        public void Clear() => Count = 0;
    }
}
