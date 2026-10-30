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
        /// <summary>Dịch chuyển tới bề mặt gần nhất phía trên (theo trọng lực) rồi đảo trọng lực.</summary>
        PadSpider = 44,

        // Orb
        OrbPink = 50,
        OrbYellow = 51,
        OrbRed = 52,
        OrbBlue = 53,
        OrbGreen = 54,
        OrbBlack = 55,
        OrbDashGreen = 56,
        OrbDashPink = 57,
        /// <summary>Như <see cref="PadSpider"/> nhưng cần bấm khi đang chạm.</summary>
        OrbSpider = 58,
        /// <summary>Bấm khi đang chạm để Toggle hoặc Spawn một group, không đổi trạng thái người chơi.</summary>
        OrbToggle = 59,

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

        // Trang trí kiểu Geometry Dash (dải 110..139, cùng quy tắc với 90..99): tấm, cột, thanh, xích, gai, vòng, quầng sáng.
        DecoSlab = 110,
        DecoSlopeWide = 111,
        DecoPillar = 112,
        DecoPillarTall = 113,
        DecoBar = 114,
        DecoBeam = 115,
        DecoChain = 116,
        DecoSpikeTiny = 117,
        DecoSpikeLow = 118,
        DecoSpikeTall = 119,
        DecoDot = 120,
        DecoCircleBig = 121,
        DecoRingBig = 122,
        DecoHalo = 123,
        DecoGlowSmall = 124,
        DecoGearBig = 125,
        DecoGearSmall = 126,
        DecoBlockBig = 127,
        DecoBlockMini = 128,
        DecoSquareBig = 129,
        DecoArrowLong = 130,
        DecoTriangleBig = 131,
        DecoSlopeSmall = 132,

        // Vật thu thập và khối báo va chạm (FDD 3.7).
        /// <summary>Xu bí mật: chạm là nhặt, hoàn tác khi chết.</summary>
        Coin = 100,
        /// <summary>Xu người dùng: như xu bí mật, tối đa 3 mỗi level.</summary>
        CoinUser = 101,
        /// <summary>Khối vô hình, không đặc, không gây chết; chỉ báo va chạm cho <see cref="TriggerCollision"/> qua tham số blockId.</summary>
        CollisionBlock = 102,
        /// <summary>Vật phẩm đếm: chạm là nhặt (tham số item, amount), cộng vào bộ đếm item cho <see cref="TriggerCount"/>; hoàn tác khi chết.</summary>
        ItemPickup = 103,

        // Khối chức năng của GD 2.2 (dải 140..149).
        /// <summary>Orb teleport: bấm khi đang chạm để dịch y của icon tới một object ngẫu nhiên (tất định) trong group đích; x và vận tốc giữ nguyên.</summary>
        OrbTeleport = 140,
        /// <summary>Khối vỡ: va ngang thì vỡ (ẩn) và không làm người chơi chết; đáp lên mặt trên vẫn đứng được.</summary>
        BreakableBlock = 141,
        /// <summary>Vùng lực hình vuông: khi người chơi chạm, đẩy theo hướng "lên" của object (quay theo góc xoay), cường độ "strength" × trọng lực cube.</summary>
        ForceBlock = 142,
        /// <summary>Như <see cref="ForceBlock"/> nhưng hitbox tròn.</summary>
        ForceCircle = 143,
        /// <summary>Khối gây chết khi chạm (hitbox vuông).</summary>
        DamageBlock = 144,
        /// <summary>Như <see cref="DamageBlock"/> nhưng hitbox tròn.</summary>
        DamageCircle = 145,
        /// <summary>Khối bật/tắt group (hoặc spawn) khi người chơi chạm vào, như orb Toggle nhưng không cần bấm.</summary>
        ToggleBlock = 146,

        // Trigger mở rộng (dải 200..249).
        /// <summary>Dừng mọi Move đang chạy trên group đích, giữ nguyên vị trí hiện tại.</summary>
        TriggerStop = 200,
        /// <summary>Xoay group đích (degrees, theo chiều kim đồng hồ) quanh tâm riêng hoặc quanh tâm group center.</summary>
        TriggerRotate = 201,
        /// <summary>Phóng to/thu nhỏ hình vẽ của group đích (factor); hitbox giữ nguyên kích thước.</summary>
        TriggerScale = 202,
        /// <summary>Group đích đi theo độ dời của group follow, nhân hệ số xMod, yMod.</summary>
        TriggerFollow = 203,
        /// <summary>Kích hoạt khi người chơi bấm trong lúc trigger nằm trong khoảng nhìn.</summary>
        TriggerTouch = 204,
        /// <summary>Theo dõi bộ đếm item: khi số item đã nhặt (hoặc cộng bằng pickup) đạt count thì Toggle (activate) hoặc Spawn group đích, một lần.</summary>
        TriggerCount = 205,
        /// <summary>Chạy ngay khi người chơi chết (Toggle hoặc Spawn group đích); hoàn tác khi hồi checkpoint.</summary>
        TriggerOnDeath = 206,
        /// <summary>Khi icon đi qua x: gieo chance% (tất định), trúng thì spawn target1, trượt thì spawn target2.</summary>
        TriggerRandom = 207,
        /// <summary>Kích hoạt khi hai khối (blockA, blockB; 0 = người chơi) bắt đầu hoặc thôi chạm nhau.</summary>
        TriggerCollision = 208,
        /// <summary>Rung camera (strength, interval, duration). Chỉ ảnh hưởng hình ảnh, không đổi vật lý.</summary>
        TriggerShake = 209,
        /// <summary>Dịch khung nhìn camera (offsetX, offsetY block) trong duration giây. Chỉ ảnh hưởng hình ảnh.</summary>
        TriggerCameraOffset = 210,
        /// <summary>Camera đứng yên tại vị trí hiện tại hoặc tại group đích (xOnly / yOnly khóa một trục). Chỉ hình ảnh.</summary>
        TriggerCameraStatic = 211,
        /// <summary>Thoát Camera Static: camera bám người chơi lại. Chỉ hình ảnh.</summary>
        TriggerCameraFollow = 212,
        /// <summary>Kết thúc level (hoàn thành) sau delay giây, như chạm cột đích.</summary>
        TriggerEnd = 213,
        /// <summary>Hiện (on=true) hoặc ẩn (on=false) icon người chơi. Chỉ hình ảnh; vật lý và va chạm giữ nguyên.</summary>
        TriggerPlayerVisible = 214,
        /// <summary>Bật (on=true) hoặc tắt (on=false) vệt đuôi của icon. Chỉ hình ảnh.</summary>
        TriggerPlayerTrail = 215,
        /// <summary>Đảo hướng chạy ngang như Reverse Portal, nhưng kích hoạt theo x (hoặc touch).</summary>
        TriggerReverse = 216,
        /// <summary>Dịch icon chính theo trục Y tới vị trí của group đích (target); X giữ nguyên.</summary>
        TriggerTeleport = 217,
        /// <summary>Player Control: dừng nhảy (mọi form coi như không bấm) và/hoặc dừng chạy ngang, đặt theo stopJump / stopMove.</summary>
        TriggerPlayerControl = 218,
        /// <summary>Gravity: nhân trọng lực của mọi form (factor 0.1..10, 1 = bình thường).</summary>
        TriggerGravity = 219,
        /// <summary>Time Warp: nhân tốc độ chạy của game (factor 0.1..10). Chỉ đổi nhịp thời gian thật, mô phỏng giữ nguyên.</summary>
        TriggerTimeWarp = 220,
        /// <summary>Follow Player Y: group đích đi theo độ dời dọc của icon chính, nhân yMod, trong duration giây (0 = tới khi Stop).</summary>
        TriggerFollowPlayerY = 221,
        /// <summary>Item Edit: sửa bộ đếm của một item (đặt, cộng, trừ, nhân, chia). Gồm cả trigger Pickup của GD (cộng).</summary>
        TriggerItemEdit = 222,
        /// <summary>Item Compare: so sánh bộ đếm item với item khác hoặc hằng số, spawn target1 nếu đúng, target2 nếu sai.</summary>
        TriggerItemCompare = 223,
        /// <summary>Item Persistent: đánh dấu item giữ giá trị (bộ đếm và các pickup đã nhặt) qua các lần chết và khởi động lại.</summary>
        TriggerItemPersistent = 224,
        /// <summary>Reset Group: đưa object trong group về trạng thái ban đầu (hiện/ẩn, vị trí, góc, cỡ, đã kích hoạt/nhặt).</summary>
        TriggerResetGroup = 225,
        /// <summary>Time: khởi động (hoặc đặt lại) đồng hồ tất định số tick của simulation, id "timer". Đồng hồ chạy lên theo mult giây mỗi giây, tới stop thì dừng.</summary>
        TriggerTime = 226,
        /// <summary>Time Event: theo dõi đồng hồ "timer"; khi đồng hồ chạm hoặc vượt "time" thì Toggle hoặc Spawn group đích, một lần.</summary>
        TriggerTimeEvent = 227,
        /// <summary>Time Control: dừng (stop) hoặc chạy tiếp (!stop) đồng hồ "timer".</summary>
        TriggerTimeControl = 228,
        /// <summary>Sequence: mỗi lần kích hoạt spawn group kế tiếp trong danh sách g1..g6 (mode: dừng ở cuối, lặp vòng, hoặc giữ nguyên phần tử cuối).</summary>
        TriggerSequence = 229,
        /// <summary>Advanced Random: gieo tất định theo trọng số w1..w6, spawn một trong các group g1..g6.</summary>
        TriggerAdvancedRandom = 230,
        /// <summary>Area Move: object của group trong tầm "range" quanh icon chính trôi theo vận tốc (dx, dy) block/s; càng gần icon càng nhanh (range 0 = mọi nơi, đủ tốc độ).</summary>
        TriggerAreaMove = 231,
        /// <summary>Area Rotate: object của group trong tầm "range" quanh icon chính quay "speed" độ/s (theo chiều kim đồng hồ nếu dương); càng gần icon càng nhanh.</summary>
        TriggerAreaRotate = 232,
        /// <summary>Advanced Follow: group đích đuổi theo object đầu của group "follow" với tốc độ tối đa "speed" block/s, tăng tốc "accel" block/s², dừng khi còn cách "range" block.</summary>
        TriggerAdvancedFollow = 233,
        /// <summary>Keyframe: group đích đi qua các điểm x1,y1..x6,y6 (độ dời từ vị trí lúc kích hoạt) trong "duration" giây; loop=true thì quay về điểm xuất phát rồi lặp.</summary>
        TriggerKeyframe = 234,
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
