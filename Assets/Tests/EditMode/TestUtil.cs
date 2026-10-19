using System;
using System.IO;
using DashClone.Core;

namespace DashClone.Tests
{
    /// <summary>Tiện ích dựng level và chạy mô phỏng cho test.</summary>
    static class TestUtil
    {
        public static PhysicsConfig Config() => new PhysicsConfig();

        /// <summary>Level phẳng, không chướng ngại, cột kết thúc rất xa.</summary>
        public static LevelData Flat(FormKind form = FormKind.Cube, bool mini = false, int speed = 1)
        {
            var l = new LevelData { Name = "test", StartForm = form, StartMini = mini, StartSpeed = speed };
            l.Objects.Add(new LevelObject(ObjectType.FinishLine, 5000f, 0f));
            return l;
        }

        public static LevelData Add(this LevelData l, ObjectType t, float x, float y, float rot = 0f)
        {
            l.Objects.Add(new LevelObject(t, x, y, rot));
            return l;
        }

        public static GameSimulation Sim(LevelData level, PhysicsConfig config = null)
            => new GameSimulation(LevelBaker.Bake(level, config ?? Config()), config ?? Config());

        public static GameSimulation Sim(LevelData level, PhysicsConfig config, out PhysicsConfig used)
        {
            used = config ?? Config();
            return new GameSimulation(LevelBaker.Bake(level, used), used);
        }

        /// <summary>Chạy <paramref name="ticks"/> tick với input theo hàm của số tick (bắt đầu 1).</summary>
        public static void Run(GameSimulation sim, int ticks, Func<int, TickInput> input)
        {
            for (int t = 1; t <= ticks && sim.Status == SimStatus.Running; t++)
                sim.Step(input(t));
        }

        public static void Run(GameSimulation sim, int ticks, TickInput input)
            => Run(sim, ticks, _ => input);

        /// <summary>Giữ nút từ tick 1 (tick 1 là cạnh bấm).</summary>
        public static TickInput HoldFromStart(int t) => t == 1 ? TickInput.Press : TickInput.Hold;

        /// <summary>Bấm đúng một tick rồi thả.</summary>
        public static TickInput TapAt1(int t) => t == 1 ? TickInput.Press : TickInput.None;

        /// <summary>Độ cao lớn nhất của đáy hitbox so với sàn trong <paramref name="ticks"/> tick.</summary>
        public static float MaxBottom(GameSimulation sim, int ticks, Func<int, TickInput> input)
        {
            float max = float.MinValue;
            for (int t = 1; t <= ticks && sim.Status == SimStatus.Running; t++)
            {
                sim.Step(input(t));
                var p = sim.Players[0];
                float bottom = p.Y - sim.HalfSize(p);
                if (bottom > max) max = bottom;
            }
            return max;
        }

        public static int Seconds(float s) => (int)Math.Round(s * PhysicsConfig.TickRate);

        /// <summary>Tìm thư mục gốc dự án (chứa Assets/) từ thư mục làm việc, chạy được cả trong Unity lẫn dotnet.</summary>
        public static string ProjectRoot()
        {
            foreach (var start in new[] { Directory.GetCurrentDirectory(), AppDomain.CurrentDomain.BaseDirectory })
            {
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "_Project")))
                        return dir.FullName;
                    dir = dir.Parent;
                }
            }
            throw new DirectoryNotFoundException("Không tìm thấy thư mục dự án chứa Assets/_Project");
        }

        public static string LevelsDir() => Path.Combine(ProjectRoot(), "Assets", "_Project", "Data", "Levels");
    }
}
