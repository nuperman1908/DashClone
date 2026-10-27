using System;
using System.Diagnostics;
using System.IO;
using DashClone.Core;

namespace DashClone.Tools
{
    /// <summary>
    /// Nhập level Geometry Dash (.gmd) thành level JSON của game, in báo cáo những gì bị bỏ/làm gần đúng,
    /// kiểm tra hợp lệ và chạy thử mô phỏng. Trong Unity dùng menu DashClone/Import Geometry Dash Level.
    /// Chạy: dotnet run --project Tools/GdImport -- "level.gmd" Assets/_Project/Data/Levels/level_05.json
    /// --no-deco bỏ trang trí; --solve chạy bộ giải; --probe in quỹ đạo xa nhất và object quanh chỗ chết (chẩn đoán chỗ kẹt).
    /// </summary>
    static class Program
    {
        static int Main(string[] args)
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Cách dùng: GdImport <file.gmd> <output.json> [tên level] [--no-deco] [--solve [--ticks N]] [--probe] [--user <thư mục UserLevels>]");
                return 2;
            }
            bool deco = Array.IndexOf(args, "--no-deco") < 0;
            var level = GdImporter.ImportGmd(File.ReadAllText(args[0]), out var report, deco);
            if (args.Length > 2 && !args[2].StartsWith("--", StringComparison.Ordinal)) level.Name = args[2];
            Console.WriteLine(report);

            var issues = LevelValidator.Check(level);
            int errors = LevelValidator.CountErrors(issues);
            Console.WriteLine($"Kiểm tra: {errors} lỗi, {issues.Count - errors} cảnh báo");
            foreach (var i in issues)
                if (i.Severity == IssueSeverity.Error) Console.WriteLine("  LỖI: " + i.Message);
            // Gom cảnh báo theo loại (bỏ phần "Object #n (Loại)" đầu câu và số cụ thể).
            var kinds = new System.Collections.Generic.SortedDictionary<string, int>();
            foreach (var i in issues)
            {
                if (i.Severity != IssueSeverity.Warning) continue;
                string k = System.Text.RegularExpressions.Regex.Replace(i.Message, @"^Object #\d+ ", "");
                k = System.Text.RegularExpressions.Regex.Replace(k, @"-?\d+(\.\d+)?", "N");
                kinds[k] = kinds.TryGetValue(k, out int c) ? c + 1 : 1;
            }
            foreach (var kv in kinds) Console.WriteLine($"  cảnh báo {kv.Value} × {kv.Key}");

            string json = LevelSerializer.ToJson(level);
            // Đọc lại để chắc file ghi ra nạp được.
            var back = LevelSerializer.FromJson(json);
            var cfg = new PhysicsConfig();
            var sw = Stopwatch.StartNew();
            var baked = LevelBaker.Bake(back, cfg);
            var sim = new GameSimulation(baked, cfg);
            int ticks = 0;
            while (sim.Status == SimStatus.Running && ticks < PhysicsConfig.TickRate * 600)
            {
                sim.Step(default);
                ticks++;
            }
            Console.WriteLine($"Bake + mô phỏng không bấm: {sw.ElapsedMilliseconds} ms, {sim.Status} tại x = {sim.Players[0].X:0.0} / {baked.FinishX:0.0} sau {ticks / (float)PhysicsConfig.TickRate:0.0} s");
            Console.WriteLine($"Object: {back.Objects.Count}, dài {baked.FinishX:0} block");

            if (Array.IndexOf(args, "--solve") >= 0)
            {
                // Bộ giải tìm đường thắng: cho biết level đổi sang có chơi được không, và kẹt ở đâu.
                var solver = new LevelSolver { MaxNodes = 2_000_000 };
                int ti = Array.IndexOf(args, "--ticks");
                if (ti >= 0 && ti + 1 < args.Length) solver.DecisionTicks = int.Parse(args[ti + 1]);
                sw.Restart();
                var replay = solver.Solve(new GameSimulation(baked, cfg));
                Console.WriteLine(replay != null
                    ? $"Bộ giải: THẮNG ({replay.Length / (float)PhysicsConfig.TickRate:0.0} s, {solver.NodesExplored} nút, {sw.ElapsedMilliseconds} ms)"
                    : $"Bộ giải: không thắng, xa nhất x ≈ {solver.MaxX:0.0} ({solver.NodesExplored} nút, {sw.ElapsedMilliseconds} ms)");
            }

            if (Array.IndexOf(args, "--probe") >= 0) Probe(baked, cfg);

            int ui = Array.IndexOf(args, "--user");
            if (ui >= 0 && ui + 1 < args.Length)
            {
                // Lưu vào kho My Levels (thư mục UserLevels trong persistentDataPath của game).
                var store = new UserLevelStore(args[ui + 1]);
                level.Id = "";
                store.Save(level);
                var limits = LevelValidator.Check(level, LevelLimits.User);
                Console.WriteLine($"Đã lưu vào My Levels: {level.Name} (id {level.Id})");
                foreach (var i in limits)
                    if (i.Severity == IssueSeverity.Error) Console.WriteLine("  giới hạn level người chơi: " + i.Message);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1])));
            File.WriteAllText(args[1], json);
            Console.WriteLine("Đã ghi " + args[1]);
            return errors > 0 ? 1 : 0;
        }

        /// <summary>
        /// Chẩn đoán chỗ kẹt: DFS như LevelSolver nhưng giữ đường đi xa nhất, rồi chạy lại đường đó và in
        /// trạng thái người chơi cùng object gây chết ở các nhánh chết xa nhất.
        /// </summary>
        static void Probe(BakedLevel baked, PhysicsConfig cfg)
        {
            const int step = 6; // như LevelSolver.DecisionTicks: khoá trạng thái làm tròn y nên bước khác cho kết quả khác
            var sim = new GameSimulation(baked, cfg);
            var snaps = new System.Collections.Generic.List<SimSnapshot> { sim.Capture() };
            var tried = new System.Collections.Generic.List<int> { 0 };
            var path = new System.Collections.Generic.List<bool>();
            var visited = new System.Collections.Generic.HashSet<long>();
            float best = 0f;
            bool[] bestPath = new bool[0];
            var deaths = new System.Collections.Generic.Dictionary<int, int>();
            int nodes = 0;
            while (tried.Count > 0 && nodes++ < 400_000)
            {
                int d = tried.Count - 1;
                if (tried[d] >= 2) { tried.RemoveAt(d); if (path.Count > 0) path.RemoveAt(path.Count - 1); continue; }
                bool prev = path.Count > 0 && path[path.Count - 1];
                bool held = tried[d] == 0 ? prev : !prev;
                tried[d]++;
                sim.Restore(snaps[d]);
                sim.Events.Clear();
                for (int t = 0; t < step && sim.Status == SimStatus.Running; t++)
                    sim.Step(new TickInput { Held = held, Pressed = held && !prev && t == 0 });
                var p = sim.Players[0];
                if (sim.Status == SimStatus.Dead)
                {
                    if (p.X > best - 3f)
                        for (int k = 0; k < baked.Objects.Length; k++)
                        {
                            var b = baked.Objects[k].Shape.Bounds;
                            var cat = baked.Objects[k].Category;
                            if ((cat == ObjectCategory.Solid || cat == ObjectCategory.Hazard || cat == ObjectCategory.Slope)
                                && b.MinX < p.X + 0.6f && b.MaxX > p.X - 0.6f && b.MinY < p.Y + 0.6f && b.MaxY > p.Y - 0.6f)
                                deaths[k] = deaths.TryGetValue(k, out int c) ? c + 1 : 1;
                        }
                    if (p.X > best - 3f && Math.Abs(p.Y) > cfg.worldKillY - 1f) deaths[-1] = deaths.TryGetValue(-1, out int c2) ? c2 + 1 : 1;
                    continue;
                }
                // Cùng các trường với LevelSolver.StateKey (thiếu trường nào là gộp nhầm nhánh khác nhau).
                long key;
                unchecked
                {
                    key = sim.Tick;
                    key = key * 31 + (long)Math.Round(p.Y * 8f);
                    key = key * 31 + (long)Math.Round(p.VelY * 0.5f);
                    key = key * 31 + p.Gravity;
                    key = key * 31 + (int)p.Form;
                    key = key * 31 + (p.Mini ? 1 : 0);
                    key = key * 31 + (p.OnGround ? 1 : 0);
                    key = key * 31 + (p.PressBuffered ? 1 : 0);
                    key = key * 31 + (p.RobotBoosting ? 1 : 0);
                    key = key * 31 + (p.Dashing ? 1 : 0);
                    key = key * 31 + (p.Boosted ? 1 : 0);
                    key = key * 31 + sim.SpeedIndex;
                    key = key * 31 + (sim.Dual ? 1 : 0);
                    key = key * 31 + (held ? 1 : 0);
                }
                if (!visited.Add(key)) continue;
                path.Add(held);
                if (p.X > best) { best = p.X; bestPath = path.ToArray(); }
                tried.Add(0);
                if (snaps.Count <= d + 1) snaps.Add(new SimSnapshot());
                sim.CaptureInto(snaps[d + 1]);
            }
            Console.WriteLine($"Probe: xa nhất x = {best:0.00}, {nodes} nút");
            sim.Reset();
            for (int i = 0; i < bestPath.Length; i++)
            {
                bool prev = i > 0 && bestPath[i - 1];
                for (int t = 0; t < step; t++)
                {
                    sim.Events.Clear();
                    sim.Step(new TickInput { Held = bestPath[i], Pressed = bestPath[i] && !prev && t == 0 });
                    var p = sim.Players[0];
                    for (int e = 0; e < sim.Events.Count; e++)
                    {
                        var ev = sim.Events[e];
                        if (ev.Type == SimEventType.Script) continue;
                        string what = ev.Object >= 0 ? $"{baked.Objects[ev.Object].Type}@({baked.Objects[ev.Object].X:0.##},{baked.Objects[ev.Object].Y:0.##})" : "";
                        if (p.X > best - 40f) Console.WriteLine($"  t={sim.Tick} x={p.X:0.00} y={p.Y:0.00} vy={p.VelY:0.0} {p.Form} {ev.Type} {what}");
                    }
                    if (p.X > best - 6f && sim.Tick % 3 == 0) Console.WriteLine($"  t={sim.Tick} x={p.X:0.00} y={p.Y:0.00} vy={p.VelY:0.0} g={p.Gravity} ground={p.OnGround} held={bestPath[i]}");
                }
            }
            Console.WriteLine("Object gây chết ở các nhánh xa nhất:");
            foreach (var kv in deaths)
            {
                if (kv.Key < 0) { Console.WriteLine($"  (không object) × {kv.Value}"); continue; }
                var o = baked.Objects[kv.Key];
                var src = baked.Source.Objects[o.SourceIndex];
                Console.WriteLine($"  {o.Type} @({o.X:0.##},{o.Y:0.##}) shape {o.Shape.Bounds.MinX:0.##}..{o.Shape.Bounds.MaxX:0.##} × {o.Shape.Bounds.MinY:0.##}..{o.Shape.Bounds.MaxY:0.##} groups [{string.Join(",", src.GroupIds)}] × {kv.Value}");
            }
        }
    }
}
