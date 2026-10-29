using System;

namespace DashClone.Core
{
    // Mọi số vật lý tính bằng block và giây (GDD 2). Nhãn [V]/[D]/[T] theo GDD 0.
    // Các class này được ScriptableObject PhysicsConfigAsset bọc lại để chỉnh trong Inspector.

    // [V] ghi "decompile" = lấy từ PlayerObject::updateJump của game gốc (github.com/camila314/gdp), quy đổi:
    // vận tốc unit/frame (60 FPS) × 60 / 30 = block/s; gia tốc unit/frame² × 3600 / 30 = block/s².

    [Serializable]
    public sealed class CubeConfig
    {
        public float gravity = 114.98388f;      // [V] decompile: m_gravity 0.958199 unit/frame²
        /// <summary>Vận tốc nhảy (block/s). Giữ nút không làm nhảy cao hơn.</summary>
        public float jumpVelocity = 22.360064f; // [V] decompile: m_yStart 11.180032 unit/frame → apex 2.128 ≈ 2.1333 (wiki)
        public float miniJumpFactor = 0.8f;     // [V] decompile: vehicleSize ≠ 1 → ×0.8 → apex 1.354 ≈ 1.3583 (wiki)
        public float maxFallSpeed = 30f;        // [V] decompile: rơi tối đa 15 unit/frame
        /// <summary>
        /// Game gốc đổi m_yStart và m_gravity theo portal tốc độ (PlayerObject::updateTimeMod), cho cube và robot
        /// (orb cũng dựa trên m_yStart). Ball, spider và các form bay luôn dùng <see cref="gravity"/>.
        /// Thứ tự 0.5x, 1x, 2x, 3x, 4x; đơn vị như trên (unit/frame × 2, unit/frame² × 120).
        /// </summary>
        public float[] jumpVelocityBySpeed = { 21.240064f, 22.360064f, 22.840064f, 22.460064f, 22.460064f }; // [V] yStart 10.620032 / 11.180032 / 11.420032 / 11.230032
        public float[] gravityBySpeed = { 112.82388f, 114.98388f, 114.86388f, 115.34388f, 115.34388f };      // [V] 0.940199 / 0.958199 / 0.957199 / 0.961199
        /// <summary>Tốc độ xoay hình trên không (độ/giây), chỉ là hiệu ứng.</summary>
        public float airSpinDegPerSec = 420f;   // [T]
    }

    /// <summary>
    /// Ship (decompile, nhánh isShip): gia tốc = hệ số × gravity cube, chia <see cref="miniDivisor"/> khi mini.
    /// Ngoài lúc vừa được pad/orb đẩy (<see cref="PlayerState.Boosted"/>), vận tốc bị kẹp trong [-maxFall, maxRise].
    /// </summary>
    [Serializable]
    public sealed class ShipConfig
    {
        public float ceiling = 10f;              // [V]
        public float holdAccelRising = 0.4f;     // [V] decompile: giữ nút, đang lên: v52 0.4
        public float holdAccelFalling = 0.5f;    // [V] decompile: giữ nút, đang rơi: v52 0.5
        public float releaseAccelRising = 0.48f; // [V] decompile: thả nút, đang lên: v51 1.2 × v52 0.4
        public float releaseAccelFalling = 0.32f;// [V] decompile: thả nút, đang rơi: v51 0.8 × v52 0.4
        public float boostedHoldDecel = 0.32f;   // [V] decompile: giữ nút khi đang bị đẩy lên quá nhanh: v51 0.8 × 0.4
        public float maxRiseSpeed = 16f;         // [V] decompile: 8 unit/frame
        public float maxFallSpeed = 12.8f;       // [V] decompile: 6.4 unit/frame
        public float miniDivisor = 0.85f;        // [V] decompile: v16 0.85 khi mini (gia tốc và giới hạn chia cho số này)
    }

    [Serializable]
    public sealed class BallConfig
    {
        public float ceiling = 8f;           // [V]
        public float gravityFactor = 0.6f;   // [V] decompile: float_b 0.6
        public float maxFallSpeed = 30f;     // [V] decompile: rơi tối đa 15 unit/frame (không giới hạn chiều lên)
        /// <summary>Vận tốc ngay sau khi đảo: nhảy cube × 0.5 (flipGravity giảm nửa) × 0.6.</summary>
        public float flipSpeed = 6.708019f;  // [V] decompile: yStart 11.180032 × 0.5 × 0.6 unit/frame
    }

    /// <summary>
    /// UFO (decompile, nhánh isBird): bấm nâng vận tốc lên ít nhất vận tốc hop. Vận tốc hop tính từ apex đo được
    /// (decompile cho 7 unit/frame → apex 1.39, thấp hơn số đo 1.5666; giữ số đo).
    /// </summary>
    [Serializable]
    public sealed class UfoConfig
    {
        public float ceiling = 10f;              // [V]
        public float hopApex = 1.5666f;          // [V]
        public float miniHopApex = 1.2f;         // [V]
        public float riseGravityFactor = 0.6f;   // [V] decompile: 1.2 × 0.5
        public float fallGravityFactor = 0.4f;   // [V] decompile: 0.8 × 0.5
        public float maxRiseSpeed = 16f;         // [V] decompile: 8 unit/frame
        public float maxFallSpeed = 12.8f;       // [V] decompile: 6.4 unit/frame
        public float miniDivisor = 0.85f;        // [V] decompile: v16 0.85 khi mini
    }

    [Serializable]
    public sealed class WaveConfig
    {
        public float ceiling = 10f;      // [V]
        public float slope = 1f;         // [V] 45°
        public float miniSlope = 2f;     // [V] ≈63.435°
        public float hitboxScale = 0.4f; // [T] so với hitbox chính
    }

    [Serializable]
    public sealed class RobotConfig
    {
        public float maxApex = 3.5111f;     // [V]
        public float miniMaxApex = 2.7666f; // [V]
        public float gravityFactor = 0.9f;  // [V] decompile: float_b 0.9
        /// <summary>Giữ nút tối đa bấy nhiêu giây thì vận tốc còn được giữ nguyên.</summary>
        public float maxHoldTime = 0.25f;   // [V] decompile: m_accelerationOrSpeed += dt/10 tới 1.5 = 60 tick
        public float maxFallSpeed = 30f;    // [V] decompile: rơi tối đa 15 unit/frame
    }

    [Serializable]
    public sealed class SpiderConfig
    {
        public float ceiling = 9f;          // [V]
        public float gravityFactor = 0.6f;  // [V] decompile: float_b 0.6
        public float maxFallSpeed = 70f;    // [V] decompile: rơi tối đa 15 unit/frame
    }

    [Serializable]
    public sealed class SwingConfig
    {
        public float ceiling = 10f;              // [V]
        public float gravityFactor = 0.4f;       // [V] decompile: × 0.4 (cỡ thường)
        public float miniGravityFactor = 0.6f;   // [V] decompile: × 0.6 (mini)
        public float flipVelocityFactor = 0.8f;  // [V] decompile: đảo trọng lực giữ 80% vận tốc
        public float maxVerticalSpeed = 16f;     // [V] decompile: ±8 unit/frame
    }

    /// <summary>
    /// Pad: vận tốc = <see cref="padVelocity"/> × bumpMod × (mini 0.8), không phụ thuộc tốc độ (propellPlayer).
    /// Orb: vận tốc = m_yStart theo tốc độ × hệ số × (mini 0.8) (ringJump). Hệ số theo form: xem <see cref="Orb"/>,
    /// <see cref="Pad"/>. Nguồn [V]: StarryDawn72/open-source-gd-project (GD 2.2081, kiểm chứng trong game).
    /// bumpMod theo form (ship/UFO/ball) suy từ bảng vận tốc pad đo được (GD-Remake gd/constants.py).
    /// </summary>
    [Serializable]
    public sealed class PadOrbConfig
    {
        /// <summary>16 unit/frame.</summary>
        public float padVelocity = 32f;     // [V]
        public float pinkPad = 0.65f;       // [V] bumpMod
        public float yellowPad = 1.0f;      // [V] bumpMod
        public float redPad = 1.25f;        // [V] bumpMod
        /// <summary>Pad xanh: bumpMod 0.8 rồi đảo trọng lực (giảm nửa), tính về phía trọng lực mới.</summary>
        public float bluePad = 0.4f;        // [V]
        /// <summary>Ball, spider và swing nhận lực pad × hệ số này.</summary>
        public float padBallFactor = 0.6f;  // [V]
        public float pinkOrb = 0.72f;       // [V]
        public float yellowOrb = 1.0f;      // [V]
        public float redOrb = 1.38f;        // [V]
        public float greenOrb = 1.0f;       // [V]
        /// <summary>Orb đen: vận tốc cố định (block/s) về phía trọng lực, không phụ thuộc mini.</summary>
        public float blackOrbSpeed = 30f;   // [V] 15 unit/frame (UFO 11.2, ship/wave 14, spider 16.5)
        /// <summary>Vận tốc (về phía trọng lực mới) sau orb xanh dương: 0.8 rồi giảm nửa khi đảo.</summary>
        public float blueFlip = 0.4f;       // [V]
        /// <summary>Ball và spider nhận lực orb × hệ số này.</summary>
        public float orbBallFactor = 0.7f;  // [V]
        /// <summary>Swing nhận lực orb × hệ số này.</summary>
        public float orbSwingFactor = 0.6f; // [V] ringJump GD 2.2081
        /// <summary>Tốc độ dash so với tốc độ ngang.</summary>
        public float dashSpeedFactor = 2f;
        /// <summary>Tầm dò tối đa (block) của pad/orb Spider để không xuyên qua cả level.</summary>
        public float spiderRange = 20f;     // [T]
    }

    /// <summary>Hitbox object (GDD 5.1, [T]). Kích thước theo block, trước khi nhân scale.</summary>
    [Serializable]
    public sealed class HitboxConfig
    {
        public float spikeWidth = 0.2f;
        public float spikeHeight = 0.4f;
        public float smallSpikeWidth = 0.15f;
        public float smallSpikeHeight = 0.2f;
        /// <summary>Bán kính hitbox cưa so với bán kính sprite.</summary>
        public float sawRadiusRatio = 0.4f;
        public float portalWidth = 1f;
        public float portalHeight = 3f;
        public float padWidth = 0.8f;
        public float padHeight = 0.25f;
        public float orbSize = 1.2f;
    }

    [Serializable]
    public sealed class PhysicsConfig
    {
        public const int TickRate = 240;
        public const float TickDt = 1f / TickRate;

        /// <summary>Tốc độ ngang theo cấp 0.5x, 1x, 2x, 3x, 4x (block/s) [V].</summary>
        public float[] speeds = { 8.372f, 10.386f, 12.914f, 15.6f, 19.2f };
        /// <summary>
        /// Hệ số thời gian trục dọc: game gốc gọi updateJump(dt × 0.9) và cộng y = vận tốc × dt × 0.9
        /// (PlayerObject::update, StarryDawn72/open-source-gd-project, GD 2.2081). Mọi vận tốc/gia tốc dọc trong config
        /// tính theo "thời gian game gốc" (unit/frame × 2); tốc độ ngang là block/s thật. Độ cao nhảy không đổi,
        /// thời gian bay dài thêm 1/0.9.
        /// </summary>
        public float verticalTimeScale = 0.9f; // [V]
        /// <summary>Khoảng y-snap: 24 GD unit = 0.8 block [V].</summary>
        public float ySnap = 0.8f;
        /// <summary>Cạnh hitbox chính (block) [V].</summary>
        public float playerSize = 1f;
        /// <summary>Cạnh hitbox solid bên trong (block) [T]. Chồng lên solid là chết.</summary>
        public float innerHitboxSize = 0.5f;
        public float miniScale = 0.5f;          // [V]
        public float respawnDelay = 0.75f;      // [T]
        /// <summary>Đi ra ngoài khoảng này (block) theo trục y thì chết (rơi khỏi thế giới).</summary>
        public float worldKillY = 120f;
        public int dualCorridorHeight = 9;      // [V]
        public int dualCorridorHeightFlying = 10; // [V]

        public CubeConfig cube = new CubeConfig();
        public ShipConfig ship = new ShipConfig();
        public BallConfig ball = new BallConfig();
        public UfoConfig ufo = new UfoConfig();
        public WaveConfig wave = new WaveConfig();
        public RobotConfig robot = new RobotConfig();
        public SpiderConfig spider = new SpiderConfig();
        public SwingConfig swing = new SwingConfig();
        public PadOrbConfig padOrb = new PadOrbConfig();
        public HitboxConfig hitboxes = new HitboxConfig();

        public float Speed(int index)
        {
            if (index < 0) index = 0;
            if (index >= speeds.Length) index = speeds.Length - 1;
            return speeds[index];
        }

        /// <summary>Vận tốc nhảy cube ở tốc độ 1x (block/s theo thời gian game gốc).</summary>
        public float CubeJumpVelocity(bool mini)
            => cube.jumpVelocity * (mini ? cube.miniJumpFactor : 1f);

        /// <summary>Vận tốc nhảy cube (m_yStart) theo cấp tốc độ; gốc cho nhảy cube, robot và lực orb.</summary>
        public float CubeJumpVelocity(bool mini, int speedIndex)
            => BySpeed(cube.jumpVelocityBySpeed, speedIndex, cube.jumpVelocity) * (mini ? cube.miniJumpFactor : 1f);

        /// <summary>Trọng lực cube/robot (m_gravity) theo cấp tốc độ.</summary>
        public float CubeGravity(int speedIndex) => BySpeed(cube.gravityBySpeed, speedIndex, cube.gravity);

        static float BySpeed(float[] table, int i, float fallback)
            => table != null && i >= 0 && i < table.Length ? table[i] : fallback;

        public static float VelocityForApex(float gravity, float apex)
            => (float)Math.Sqrt(2.0 * gravity * apex);

        /// <summary>Chiều cao vùng chơi của form có biên, 0 nếu không có biên (GDD 4.3).</summary>
        public float CeilingFor(FormKind form)
        {
            switch (form)
            {
                case FormKind.Ship: return ship.ceiling;
                case FormKind.Ball: return ball.ceiling;
                case FormKind.Ufo: return ufo.ceiling;
                case FormKind.Wave: return wave.ceiling;
                case FormKind.Spider: return spider.ceiling;
                case FormKind.Swing: return swing.ceiling;
                default: return 0f;
            }
        }

        public PhysicsConfig Clone()
        {
            var c = (PhysicsConfig)MemberwiseClone();
            c.speeds = (float[])speeds.Clone();
            c.cube = (CubeConfig)Copy(cube);
            c.cube.jumpVelocityBySpeed = (float[])cube.jumpVelocityBySpeed.Clone();
            c.cube.gravityBySpeed = (float[])cube.gravityBySpeed.Clone();
            c.ship = (ShipConfig)Copy(ship);
            c.ball = (BallConfig)Copy(ball);
            c.ufo = (UfoConfig)Copy(ufo);
            c.wave = (WaveConfig)Copy(wave);
            c.robot = (RobotConfig)Copy(robot);
            c.spider = (SpiderConfig)Copy(spider);
            c.swing = (SwingConfig)Copy(swing);
            c.padOrb = (PadOrbConfig)Copy(padOrb);
            c.hitboxes = (HitboxConfig)Copy(hitboxes);
            return c;
        }

        static object Copy(object o)
            => typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(o, null);
    }
}
