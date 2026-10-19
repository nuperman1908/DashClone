using System;
using System.Diagnostics;
using System.IO;
using DashClone.Core;

namespace DashClone.Tools
{
    /// <summary>
    /// Sinh level mẫu (GDD 8.3). Tọa độ dùng theo ô: Block(x, y) đặt khối ở ô [x, x+1] × [y, y+1].
    /// Mỗi level được giải bằng <see cref="LevelSolver"/>; không giải được thì báo lỗi và không ghi file.
    /// Chạy: dotnet run --project Tools/LevelGen [-- level_01]
    /// </summary>
    static class Program
    {
        static int Main(string[] args)
        {
            string root = FindRoot();
            string outDir = Path.Combine(root, "Assets", "_Project", "Data", "Levels");
            string replayDir = Path.Combine(outDir, "Replays");
            Directory.CreateDirectory(replayDir);

            // Form mà đường thắng phải đi qua: chặn trường hợp level bị "đi tắt" bỏ qua portal.
            var levels = new (string file, Func<LevelData> build, FormKind[] forms)[]
            {
                ("level_01", Level1, new[] { FormKind.Cube }),
                ("level_02", Level2, new[] { FormKind.Cube }),
                ("level_03", Level3, new[] { FormKind.Cube, FormKind.Ship, FormKind.Ball, FormKind.Ufo, FormKind.Wave }),
                ("level_04", Level4, new[] { FormKind.Cube, FormKind.Ship, FormKind.Ball, FormKind.Ufo, FormKind.Wave,
                                             FormKind.Robot, FormKind.Spider, FormKind.Swing }),
            };

            int failures = 0;
            foreach (var (file, build, forms) in levels)
            {
                if (args.Length > 0 && Array.IndexOf(args, file) < 0)
                    continue;
                var level = build();
                var issues = LevelValidator.Validate(level);
                foreach (var i in issues) Console.WriteLine($"  [{file}] cảnh báo: {i}");

                var cfg = new PhysicsConfig();
                var sim = new GameSimulation(LevelBaker.Bake(level, cfg), cfg);
                var solver = new LevelSolver();
                var sw = Stopwatch.StartNew();
                var replay = solver.Solve(sim);
                sw.Stop();
                if (replay == null)
                {
                    Console.WriteLine($"[{file}] KHÔNG GIẢI ĐƯỢC ({solver.NodesExplored} nút, {sw.ElapsedMilliseconds} ms). Bộ giải tới xa nhất x ≈ {solver.MaxX:0.0}");
                    failures++;
                    continue;
                }
                replay.Level = file;

                // Kiểm tra lại replay từ đầu và ghi lại các form đã đi qua.
                sim.Reset();
                var seen = new bool[8];
                var player = new Replay.Player(replay);
                var used = new System.Collections.Generic.HashSet<ObjectType>();
                for (int t = 1; t <= replay.Length + 10 && sim.Status == SimStatus.Running; t++)
                {
                    sim.Step(player.Next(t));
                    seen[(int)sim.Players[0].Form] = true;
                    for (int e = 0; e < sim.Events.Count; e++)
                        if (sim.Events[e].Object >= 0) used.Add(sim.Level.Objects[sim.Events[e].Object].Type);
                    sim.Events.Clear();
                }
                // Loại object có tương tác (portal, pad, orb, trigger) mà đường thắng không chạm tới.
                var unused = new System.Collections.Generic.SortedSet<string>();
                foreach (var o in level.Objects)
                {
                    var cat = ObjectRegistry.CategoryOf(o.Type);
                    if ((cat == ObjectCategory.Trigger || cat == ObjectCategory.Script) && !used.Contains(o.Type) && !o.GetBool("spawnOnly", false))
                        unused.Add(o.Type.ToString());
                }
                if (unused.Count > 0) Console.WriteLine($"  [{file}] đường thắng không dùng: {string.Join(", ", unused)}");
                if (sim.Status != SimStatus.Completed)
                {
                    Console.WriteLine($"[{file}] replay không hoàn thành khi chạy lại ({sim.Status})");
                    failures++;
                    continue;
                }
                var missing = Array.FindAll(forms, f => !seen[(int)f]);
                if (missing.Length > 0)
                {
                    Console.WriteLine($"[{file}] đường thắng bỏ qua form: {string.Join(", ", missing)} — cần chặn lối tắt");
                    failures++;
                    continue;
                }

                File.WriteAllText(Path.Combine(outDir, file + ".json"), LevelSerializer.ToJson(level));
                File.WriteAllText(Path.Combine(replayDir, file + ".replay.json"), replay.ToJson());
                Console.WriteLine($"[{file}] \"{level.Name}\": {level.Objects.Count} object, dài {sim.FinishX:0} block, " +
                                  $"{replay.Length / (float)PhysicsConfig.TickRate:0.0} s, {replay.Toggles.Count} lần đổi nút, " +
                                  $"giải {solver.NodesExplored} nút / {sw.ElapsedMilliseconds} ms");
            }
            return failures == 0 ? 0 : 1;
        }

        /// <summary>Khi không giải được: tìm x xa nhất bộ giải với tới, để biết đoạn nào quá khó.</summary>
        static float Probe(GameSimulation sim)
        {
            float best = 0f;
            var rng = new Random(7);
            var start = sim.Capture();
            for (int attempt = 0; attempt < 3000; attempt++)
            {
                sim.Restore(start);
                bool held = false;
                while (sim.Status == SimStatus.Running)
                {
                    if (sim.Tick % 6 == 0) held = rng.NextDouble() < 0.4;
                    sim.Step(new TickInput { Held = held, Pressed = held && sim.Tick % 6 == 0 });
                }
                best = Math.Max(best, sim.Players[0].X);
            }
            return best;
        }

        static string FindRoot()
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets", "_Project")))
                dir = dir.Parent;
            if (dir == null) throw new DirectoryNotFoundException("Không thấy Assets/_Project");
            return dir.FullName;
        }

        // ------------------------------------------------------------------ Level 1: Học nhảy

        static LevelData Level1()
        {
            var b = new Builder("Học nhảy", "#2B6CE0", "#1A3F8F", bpm: 128);
            // Khởi động
            b.Spike(16);
            b.Spike(28);
            b.Spikes(40, 2);
            // Đáp lên khối rồi nhảy xuống
            b.Block(52, 0);
            b.Spike(56);
            // Bục dài cao 1 rồi ba gai
            b.Row(64, 0, 8);
            b.Spikes(75, 1);
            b.Spikes(86, 3);
            // Cầu thang 3 bậc, nhảy qua hố gai
            b.Column(98, 0, 1);
            b.Column(102, 0, 2);
            b.Column(106, 0, 3);
            b.Spikes(108, 4);
            // Bục dài cao 1, gai trên mặt bục
            b.Row(122, 0, 30);
            b.Spike(128, 1);
            b.Spikes(137, 2, 1);
            b.Spike(146, 1);
            // Trần thấp: gai dưới trần (đáy trần 3.5)
            b.Row(160, 3, 14, slabFromTop: true);
            b.Spike(165);
            b.Spike(171);
            // Cột cao 2
            b.Column(184, 0, 2);
            b.Column(190, 0, 2);
            b.Spike(193);
            b.Column(196, 0, 2);
            // Dốc lên, bục, dốc xuống; rồi dốc thoải 2×1
            b.Slope(208, 0);
            b.Row(209, 0, 4);
            b.Slope(213, 0, flipX: true);
            b.Slope(218, 0, wide: true);
            b.Row(220, 0, 3);
            b.Spike(221, 1);
            b.Slope(223, 0, wide: true, flipX: true);
            b.Spikes(229, 2);
            // Đoạn kết: nhịp gai đều
            for (int i = 0; i < 6; i++)
                b.Spike(238 + i * 9);
            b.Spikes(292, 2);
            b.Finish(310);
            return b.Level;
        }

        // ------------------------------------------------------------------ Level 2: Tốc độ

        static LevelData Level2()
        {
            var b = new Builder("Tốc độ", "#7A2BE0", "#3E1673", bpm: 140);
            b.Spike(14);
            // 2x
            b.Portal(ObjectType.Speed2x, 22, 1.5f);
            b.Trigger(ObjectType.TriggerColor, 22, "channel=bg; color=#3A3AE6; duration=0.6");
            b.Trigger(ObjectType.TriggerPulse, 22, "color=#FFFFFF; fadeIn=0.02; hold=0.03; fadeOut=0.3");
            b.Spike(32);
            b.Spikes(44, 2);
            // Pad vàng vượt tường gai
            b.Pad(ObjectType.PadYellow, 56);
            b.Spikes(58, 6);
            // Bục và slab
            b.Row(72, 0, 6);
            b.Slab(80, 1);
            b.Slab(81, 1);
            b.Slab(84, 2);
            b.Slab(85, 2);
            b.Spikes(78, 10);
            // Orb vàng qua hố gai dài
            b.Spikes(96, 7);
            b.Orb(ObjectType.OrbYellow, 98.5f, 2.2f);
            // 3x
            b.Portal(ObjectType.Speed3x, 118, 1.5f);
            b.Trigger(ObjectType.TriggerColor, 118, "channel=bg; color=#C42B7A; duration=0.4");
            b.Trigger(ObjectType.TriggerColor, 118, "channel=ground; color=#5E1238; duration=0.4");
            b.Trigger(ObjectType.TriggerPulse, 118, "color=#FFFFFF; fadeIn=0.02; hold=0.03; fadeOut=0.3");
            b.Spike(130);
            // Cổng cao 3 chắn đường, trigger Move nâng cổng lên khi người chơi tới x = 128.
            for (int gy = 0; gy < 3; gy++) b.Block(138, gy, group: 1);
            b.Trigger(ObjectType.TriggerMove, 128, "target=1; dy=4; duration=0.4; easing=inOut");
            b.Spikes(146, 2);
            // Pad hồng lên bục thấp
            b.Pad(ObjectType.PadPink, 158);
            b.Row(162, 0, 10);
            b.Spikes(160, 2);
            b.Spike(168, 1);
            // Về 1x, pad đỏ lên bục cao
            b.Portal(ObjectType.Speed1x, 180, 1.5f);
            b.Pad(ObjectType.PadRed, 188);
            b.Row(194, 3, 12);
            b.Spikes(190, 16);
            b.Spike(201, 4);
            // 0.5x với cưa
            b.Portal(ObjectType.SpeedHalf, 214, 1.5f);
            b.Trigger(ObjectType.TriggerCamera, 214, "zoom=0.85; duration=0.8");
            b.Trigger(ObjectType.TriggerColor, 214, "channel=bg; color=#2B8FC4; duration=0.8");
            b.Saw(224, 1.2f, 1.6f);
            b.Saw(234, 1.2f, 1.6f);
            b.Orb(ObjectType.OrbRed, 243f, 1.2f);
            b.Spikes(242, 6);
            // 4x chạy nước rút
            b.Portal(ObjectType.Speed4x, 256, 1.5f);
            b.Trigger(ObjectType.TriggerCamera, 256, "zoom=1.15; duration=0.5");
            b.Trigger(ObjectType.TriggerColor, 256, "channel=bg; color=#D93B2B; duration=0.3");
            b.Trigger(ObjectType.TriggerColor, 256, "channel=ground; color=#5C140D; duration=0.3");
            b.Spike(272);
            b.Spikes(290, 2);
            b.Spike(312);
            b.Spikes(334, 3);
            b.Finish(360);
            return b.Level;
        }

        // ------------------------------------------------------------------ Level 3: Form

        static LevelData Level3()
        {
            var b = new Builder("Form", "#E0532B", "#7A2614", bpm: 132);
            b.Spike(12);
            // Ship: vùng 0..10
            b.Portal(ObjectType.PortalShip, 22, 1.5f);
            b.Column(34, 0, 4);
            b.Column(44, 6, 4);
            b.Column(54, 0, 5);
            b.Column(63, 5, 5);
            b.Column(72, 0, 3);
            b.Column(73, 7, 3);
            b.Spikes(80, 8);
            b.Column(90, 4, 2);
            // Ball: vùng 0..8
            b.Funnel(100, 10);
            b.Portal(ObjectType.PortalBall, 100, 1.5f);
            b.Spikes(112, 2);
            b.CeilingSpikes(122, 2, 8);
            b.Spikes(132, 2);
            b.CeilingSpikes(142, 2, 8);
            b.Spikes(152, 3);
            // UFO: vùng 0..10
            b.Funnel(164, 8);
            b.Portal(ObjectType.PortalUfo, 164, 1.5f);
            b.Column(174, 0, 3);
            b.Column(184, 0, 4);
            b.Column(194, 6, 4);
            b.Column(202, 0, 3);
            b.Spikes(196, 6);
            // Wave: vùng 0..10
            b.Funnel(214, 10);
            b.Portal(ObjectType.PortalWave, 214, 1.5f);
            b.Column(226, 0, 4);
            b.Column(236, 6, 4);
            b.Column(246, 0, 4);
            b.Column(256, 6, 4);
            b.Column(264, 0, 3);
            b.Column(264, 7, 3);
            // Cube về đích
            b.Funnel(276, 10);
            b.Portal(ObjectType.PortalCube, 276, 1.5f);
            b.Spike(290);
            b.Spikes(302, 2);
            b.Finish(320);
            return b.Level;
        }

        // ------------------------------------------------------------------ Level 4: Sân thử (mọi thứ)

        /// <summary>
        /// Level thử nghiệm: lần lượt đi qua mọi loại object, cả 8 form, mọi portal, pad, orb, khối đặc biệt
        /// và trigger. Độ khó thấp, mỗi đoạn cách nhau một khoảng trống. Nền đổi màu ở mỗi đoạn để dễ nhận ra.
        /// </summary>
        static LevelData Level4()
        {
            var b = new Builder("Sân thử (mọi thứ)", "#3A4A5C", "#1E2833", bpm: 120);
            void Section(int x, string color) => b.Trigger(ObjectType.TriggerColor, x, $"channel=bg; color={color}; duration=0.4");

            // 1. Cube: gai, gai nhỏ, slab, cưa
            Section(4, "#2B6CE0");
            b.Spike(14);
            b.Put(ObjectType.SpikeSmall, 22.5f, 0.5f);
            b.Slab(28, 0); b.Slab(29, 0); b.Slab(30, 0);
            b.Saw(40f, 1.1f, 1.6f);

            // 2. Dốc 1×1 và 2×1
            Section(46, "#2BA0E0");
            b.Slope(50, 0);
            b.Row(51, 0, 4);
            b.Slope(55, 0, flipX: true);
            b.Slope(60, 0, wide: true);
            b.Row(62, 0, 2);
            b.Slope(64, 0, wide: true, flipX: true);

            // 3. Pad hồng (nằm ngay sau trần thấp nên không thể nhảy né), vàng (qua gai), đỏ (lên bục cao)
            Section(68, "#7A2BE0");
            b.Row(69, 2, 6);
            b.Pad(ObjectType.PadPink, 75);
            for (int x = 76; x < 81; x++) b.Slab(x, 0);
            b.Spike(83);
            b.Pad(ObjectType.PadYellow, 88);
            b.Spikes(90, 3);
            b.Pad(ObjectType.PadRed, 102);
            b.Spikes(104, 12);
            b.Row(107, 3, 8);

            // 4. Orb: vàng và hồng qua hố gai dài (nhảy thường không đủ), đỏ lên bục cao 4,
            //    dash xanh lá vượt hàng gai rồi dừng ở cột khối S, orb đen (tùy chọn) đẩy xuống nhanh.
            Section(120, "#C42B7A");
            b.Spikes(126, 6);
            b.Orb(ObjectType.OrbYellow, 127.5f, 2.2f);
            b.Spikes(136, 6);
            b.Orb(ObjectType.OrbPink, 139f, 2.0f);
            b.Spikes(148, 13);
            b.Orb(ObjectType.OrbRed, 149.5f, 1.5f);
            b.Row(152, 3, 9);
            b.Spikes(161, 9);
            b.Put(ObjectType.OrbDashGreen, 162.5f, 4.5f, -10f);
            for (int y = 0; y < 8; y++) b.Cell(ObjectType.BlockS, 170, y);
            b.Orb(ObjectType.OrbBlack, 172.5f, 5f);

            // 5. Năm portal tốc độ
            Section(176, "#2BC47A");
            b.Portal(ObjectType.Speed2x, 180, 1.5f); b.Spike(190);
            b.Portal(ObjectType.Speed3x, 200, 1.5f); b.Spike(214);
            b.Portal(ObjectType.Speed4x, 226, 1.5f); b.Spike(244);
            b.Portal(ObjectType.SpeedHalf, 262, 1.5f); b.Spike(268);
            b.Portal(ObjectType.Speed1x, 276, 1.5f);

            // 6. Mini: đường hầm thấp chỉ icon nhỏ chui qua
            Section(282, "#E0A02B");
            b.Portal(ObjectType.PortalSizeMini, 286, 1.5f);
            for (int x = 292; x < 300; x++) b.Put(ObjectType.Slab, x + 0.5f, 0.85f, 180f); // trần ở y = 0.85
            b.Spike(305);
            b.Portal(ObjectType.PortalSizeNormal, 312, 1.5f);

            // 7. Khối đặc biệt: J (giữ nút không tự nhảy), H (đụng đầu không chết), F (đảo trọng lực)
            Section(318, "#5C6B7A");
            for (int x = 322; x < 330; x++) b.Cell(ObjectType.BlockJ, x, 0);
            for (int x = 336; x < 344; x++) { b.Block(x, 2); b.Cell(ObjectType.BlockH, x, 2); }
            b.Spike(339);
            for (int x = 350; x < 360; x++) { b.Block(x, 2); b.Cell(ObjectType.BlockF, x, 2); }
            b.Portal(ObjectType.PortalGravityNormal, 362, 1.5f);

            // 8. Trigger: cổng mở bằng Move, gai biến mất bằng Toggle, Spawn → Pulse, Alpha, Camera
            Section(368, "#8F2B2B");
            for (int gy = 0; gy < 3; gy++) b.Block(384, gy, group: 1);
            b.Trigger(ObjectType.TriggerMove, 374, "target=1; dy=4; duration=0.5; easing=inOut");
            var vanish = b.Put(ObjectType.Spike, 396.5f, 0.5f); vanish.GroupIds = new[] { 2 };
            var vanish2 = b.Put(ObjectType.Spike, 397.5f, 0.5f); vanish2.GroupIds = new[] { 2 };
            b.Trigger(ObjectType.TriggerToggle, 390, "target=2; on=false");
            b.Trigger(ObjectType.TriggerSpawn, 400, "target=3; delay=0.3");
            var pulse = b.Put(ObjectType.TriggerPulse, 9000f, 6f);
            pulse.GroupIds = new[] { 3 };
            pulse.Params = new System.Collections.Generic.Dictionary<string, object> { ["color"] = "#FFFFFF", ["spawnOnly"] = true, ["fadeOut"] = 0.4 };
            for (int x = 404; x < 410; x++) b.Block(x, 4, group: 4);
            b.Trigger(ObjectType.TriggerAlpha, 402, "target=4; opacity=0.2; duration=0.8");
            b.Trigger(ObjectType.TriggerCamera, 404, "zoom=1.3; duration=0.6");
            b.Trigger(ObjectType.TriggerCamera, 416, "zoom=1; duration=0.6");

            // 9. Ship: cột, đảo trọng lực, teleport, orb xanh dương
            Section(420, "#2B8FC4");
            b.Portal(ObjectType.PortalShip, 424, 1.5f);
            b.Column(434, 0, 4);
            b.Column(442, 6, 4);
            // Phễu: khe y 3..7 trùng portal, ship buộc phải đi qua.
            b.Column(449, 0, 3); b.Column(449, 7, 3); b.Column(450, 0, 3); b.Column(450, 7, 3);
            b.Portal(ObjectType.PortalGravityFlip, 450, 5f);
            b.Column(458, 0, 4);
            b.Column(465, 0, 3); b.Column(465, 7, 3); b.Column(466, 0, 3); b.Column(466, 7, 3);
            b.Portal(ObjectType.PortalGravityNormal, 466, 5f);
            b.Column(471, 4, 6); b.Column(472, 4, 6); // phễu kết thúc trước portal: teleport không đẩy vào block
            b.Portal(ObjectType.PortalTeleportIn, 474.5f, 2f);
            b.Portal(ObjectType.PortalTeleportOut, 478, 7f);
            b.Column(480, 0, 5);
            b.Orb(ObjectType.OrbBlue, 488f, 5f);

            // 10. Ball: pad xanh dương, portal đảo trọng lực bật/tắt, orb xanh lá
            b.Funnel(500, 10);
            b.Portal(ObjectType.PortalBall, 500, 1.5f);
            Section(500, "#C4562B");
            b.Spikes(510, 2);
            b.Pad(ObjectType.PadBlue, 518);
            b.CeilingSpikes(526, 2, 8);
            b.CeilingSpikes(532, 5, 8); // trên trần có gai: ball phải lăn trên sàn qua portal
            b.Portal(ObjectType.PortalGravityToggle, 534, 1.5f);
            b.Spikes(540, 2);
            b.Orb(ObjectType.OrbGreen, 548f, 4f);

            // 11. UFO
            b.Funnel(560, 8);
            b.Portal(ObjectType.PortalUfo, 560, 1.5f);
            Section(560, "#C4A02B");
            b.Column(570, 0, 3);
            b.Column(580, 0, 4);
            b.Column(588, 6, 4);
            b.Spikes(592, 4);

            // 12. Wave: cột thường, cột phủ khối D (chạm an toàn), wave mini dốc gấp
            b.Funnel(604, 10);
            b.Portal(ObjectType.PortalWave, 604, 1.5f);
            Section(604, "#2BC4B4");
            b.Column(614, 0, 4);
            b.Column(622, 6, 4);
            for (int y = 0; y < 3; y++) { b.Block(630, y); b.Cell(ObjectType.BlockD, 630, y); }
            b.Portal(ObjectType.PortalSizeMini, 638, 5f);
            b.Column(646, 0, 4);
            b.Column(652, 6, 4);
            b.Portal(ObjectType.PortalSizeNormal, 660, 5f);

            // 13. Robot: tường cao 3, phải giữ nút để nhảy cao
            b.Funnel(668, 10);
            b.Portal(ObjectType.PortalRobot, 668, 1.5f);
            Section(668, "#6B2BC4");
            b.Column(680, 0, 3);
            b.Spikes(690, 2);

            // 14. Spider: gai sàn và gai trần xen kẽ
            b.Portal(ObjectType.PortalSpider, 700, 1.5f);
            Section(700, "#C42B4A");
            b.Spikes(710, 3);
            b.CeilingSpikes(718, 3, 9);
            b.Spikes(726, 3);

            // 15. Swing
            b.Funnel(738, 9);
            b.Portal(ObjectType.PortalSwing, 738, 1.5f);
            Section(738, "#2B4AC4");
            b.Column(748, 0, 4);
            b.Column(756, 6, 4);
            b.Column(764, 0, 4);

            // 16. Dual cube: hai icon đối xứng, gai trên sàn và dưới trần
            b.Funnel(776, 10);
            b.Portal(ObjectType.PortalCube, 776, 1.5f);
            Section(776, "#7A7A2B");
            b.Portal(ObjectType.PortalDualOn, 786, 1.5f);
            b.Spike(796);
            b.CeilingSpikes(806, 1, 9);
            b.Portal(ObjectType.PortalDualOff, 816, 1.5f);

            // 17. Mirror
            Section(824, "#2B7A5C");
            b.Portal(ObjectType.PortalMirrorOn, 828, 1.5f);
            b.Spike(838);
            b.Spike(848);
            b.Portal(ObjectType.PortalMirrorOff, 856, 1.5f);

            Section(862, "#3A4A5C");
            b.Finish(875);
            return b.Level;
        }

        /// <summary>Trợ giúp đặt object theo ô.</summary>
        sealed class Builder
        {
            public readonly LevelData Level;

            public Builder(string name, string bg, string ground, float bpm)
            {
                Level = new LevelData { Name = name, BackgroundColor = bg, GroundColor = ground, Bpm = bpm };
            }

            LevelObject Add(ObjectType t, float x, float y, float rot = 0f)
            {
                var o = new LevelObject(t, x, y, rot);
                Level.Objects.Add(o);
                return o;
            }

            public void Block(int x, int y, int group = 0)
            {
                var o = Add(ObjectType.Block, x + 0.5f, y + 0.5f);
                if (group > 0) o.GroupIds = new[] { group };
            }

            /// <summary>Trigger tại x với tham số dạng "khóa=giá trị; ...".</summary>
            public void Trigger(ObjectType t, float x, string parameters)
            {
                var o = Add(t, x, 6f);
                o.Params = new System.Collections.Generic.Dictionary<string, object>();
                foreach (var part in parameters.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var kv = part.Split('=');
                    string k = kv[0].Trim(), v = kv[1].Trim();
                    if (bool.TryParse(v, out bool bv)) o.Params[k] = bv;
                    else if (double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d)) o.Params[k] = d;
                    else o.Params[k] = v;
                }
            }
            public void Slab(int x, int y) => Add(ObjectType.Slab, x + 0.5f, y + 0.5f);

            /// <summary>Dốc có ô trái ở x (dốc thoải chiếm 2 ô). Mặc định đi lên; flipX đi xuống.</summary>
            public void Slope(int x, int y, bool wide = false, bool flipX = false)
            {
                var o = Add(wide ? ObjectType.SlopeWide : ObjectType.Slope, x + (wide ? 1f : 0.5f), y + 0.5f);
                o.FlipX = flipX;
            }
            public void Spike(int x, int y = 0) => Add(ObjectType.Spike, x + 0.5f, y + 0.5f);

            public void Spikes(int x, int count, int y = 0)
            {
                for (int i = 0; i < count; i++) Spike(x + i, y);
            }

            /// <summary>Gai treo ngược dưới trần cao <paramref name="ceiling"/>.</summary>
            public void CeilingSpikes(int x, int count, int ceiling)
            {
                for (int i = 0; i < count; i++)
                    Add(ObjectType.Spike, x + i + 0.5f, ceiling - 0.5f, 180f);
            }

            /// <summary>Hàng khối dài <paramref name="length"/>, đáy ở ô y, cao <paramref name="height"/>.</summary>
            public void Row(int x, int y, int length, int height = 1, bool slabFromTop = false)
            {
                for (int i = 0; i < length; i++)
                for (int k = 0; k < height; k++)
                {
                    if (slabFromTop && k == 0)
                        Add(ObjectType.Slab, x + i + 0.5f, y + 0.5f, 180f); // nửa trên của ô
                    else
                        Block(x + i, y + k);
                }
            }

            /// <summary>Tường chắn phía trên portal ở x (ô x-1 và x, từ y = 3 tới trần) để buộc đi qua portal.</summary>
            public void Funnel(int x, int ceiling)
            {
                Column(x - 1, 3, ceiling - 3);
                Column(x, 3, ceiling - 3);
            }

            public void Column(int x, int y, int height)
            {
                for (int k = 0; k < height; k++) Block(x, y + k);
            }

            public void Portal(ObjectType t, float x, float y) => Add(t, x, y);

            /// <summary>Đặt object bất kỳ (tọa độ tâm).</summary>
            public LevelObject Put(ObjectType t, float x, float y, float rot = 0f) => Add(t, x, y, rot);

            /// <summary>Đặt object chiếm ô (x, y), ví dụ khối đặc biệt.</summary>
            public LevelObject Cell(ObjectType t, int x, int y) => Add(t, x + 0.5f, y + 0.5f);
            public void Pad(ObjectType t, int x) => Add(t, x + 0.5f, 0.5f);
            public void Orb(ObjectType t, float x, float y) => Add(t, x, y);

            public void Saw(float x, float y, float scale)
            {
                var o = Add(ObjectType.Saw, x, y);
                o.Scale = scale;
            }

            public void Finish(int x) => Add(ObjectType.FinishLine, x, 0f);
        }
    }
}
