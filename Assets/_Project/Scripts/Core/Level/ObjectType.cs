namespace DashClone.Core
{
    /// <summary>
    /// Loại object trong level. Giá trị số là định danh lưu trong file level (GDD 8.2), không được đổi.
    /// </summary>
    public enum ObjectType
    {
        None = 0,

        // Khối và hazard (GDD 5.1)
        Block = 1,
        Slab = 2,
        Spike = 3,
        SpikeSmall = 4,
        Saw = 5,
        /// <summary>Dốc tam giác vuông 1×1 (45°). Mặc định mặt dốc đi lên sang phải, khối nằm dưới.</summary>
        Slope = 6,
        /// <summary>Dốc 2×1 (≈26.57°).</summary>
        SlopeWide = 7,
        FinishLine = 9,

        // Portal đổi form (GDD 5.2)
        PortalCube = 10,
        PortalShip = 11,
        PortalBall = 12,
        PortalUfo = 13,
        PortalWave = 14,
        PortalRobot = 15,
        PortalSpider = 16,
        PortalSwing = 17,

        // Portal trạng thái
        PortalGravityNormal = 20,
        PortalGravityFlip = 21,
        PortalGravityToggle = 22,
        PortalSizeMini = 23,
        PortalSizeNormal = 24,
        PortalMirrorOn = 25,
        PortalMirrorOff = 26,
        PortalDualOn = 27,
        PortalDualOff = 28,
        PortalTeleportIn = 29,
        PortalTeleportOut = 30,

        // Portal tốc độ
        SpeedHalf = 31,
        Speed1x = 32,
        Speed2x = 33,
        Speed3x = 34,
        Speed4x = 35,

        /// <summary>Portal đảo hướng chạy: đang sang phải thì chạy sang trái và ngược lại, vận tốc dọc giữ nguyên.</summary>
        PortalReverse = 36,

        // Pad (GDD 5.3)
        PadPink = 40,
        PadYellow = 41,
        PadRed = 42,
        PadBlue = 43,

        // Orb
        OrbPink = 50,
        OrbYellow = 51,
        OrbRed = 52,
        OrbBlue = 53,
        OrbGreen = 54,
        OrbBlack = 55,
        OrbDashGreen = 56,
        OrbDashPink = 57,

        // Khối đặc biệt, không hiện khi chơi (GDD 5.4)
        BlockD = 60,
        BlockJ = 61,
        BlockS = 62,
        BlockH = 63,
        BlockF = 64,

        // Trigger (GDD 5.5, tập con). Kích hoạt khi icon chính đi qua x của trigger, ẩn khi chơi.
        TriggerMove = 70,
        TriggerToggle = 71,
        TriggerColor = 72,
        TriggerAlpha = 73,
        TriggerPulse = 74,
        TriggerSpawn = 75,
        TriggerCamera = 76,

        // Trang trí: chỉ là hình, không va chạm, không ảnh hưởng mô phỏng. Tham số color, z (lớp vẽ), spin.
        DecoSquare = 90,
        DecoBlock = 91,
        DecoCircle = 92,
        DecoRing = 93,
        DecoTriangle = 94,
        DecoSlope = 95,
        DecoGlow = 96,
        DecoArrow = 97,
        DecoGear = 98,
        DecoLine = 99,
    }

    public enum FormKind : byte
    {
        Cube,
        Ship,
        Ball,
        Ufo,
        Wave,
        Robot,
        Spider,
        Swing,
    }

    /// <summary>Vai trò của object trong mô phỏng.</summary>
    public enum ObjectCategory : byte
    {
        None,
        Solid,
        Slope,
        Hazard,
        Trigger,
        Zone,
        Finish,
        /// <summary>Trigger theo vị trí x (Move, Toggle, Color...).</summary>
        Script,
    }

    /// <summary>Cờ của khối đặc biệt (Zone).</summary>
    [System.Flags]
    public enum ZoneFlags : byte
    {
        None = 0,
        D = 1,
        J = 2,
        S = 4,
        H = 8,
        F = 16,
    }
}
