using System.IO;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>
    /// Replay hồi quy (TECH_PLAN 8.3): mỗi level mẫu có một replay thắng do LevelSolver sinh ra
    /// (Tools/LevelGen). Đổi vật lý làm replay hỏng thì test báo ngay.
    /// </summary>
    public class LevelPlayabilityTests
    {
        static readonly string[] Levels = { "level_01", "level_02", "level_03", "level_04" };
        static readonly string[] MvpLevels = { "level_01", "level_02", "level_03" };

        static GameSimulation Load(string name)
        {
            var json = File.ReadAllText(Path.Combine(TestUtil.LevelsDir(), name + ".json"));
            return TestUtil.Sim(LevelSerializer.FromJson(json));
        }

        static Replay LoadReplay(string name)
            => Replay.FromJson(File.ReadAllText(Path.Combine(TestUtil.LevelsDir(), "Replays", name + ".replay.json")));

        [TestCaseSource(nameof(Levels))]
        public void Level_Replay_Reaches_Finish(string name)
        {
            var sim = Load(name);
            var status = Replay.Run(sim, LoadReplay(name), 10);
            Assert.That(status, Is.EqualTo(SimStatus.Completed), $"Dừng ở x = {sim.Players[0].X:0.0}");
        }

        [Test]
        public void Level4_Sandbox_Uses_All_Eight_Forms_And_Dual()
        {
            var sim = Load("level_04");
            var replay = LoadReplay("level_04");
            var player = new Replay.Player(replay);
            var seen = new bool[8];
            bool dual = false, mirror = false, mini = false;
            for (int t = 1; t <= replay.Length + 10 && sim.Status == SimStatus.Running; t++)
            {
                sim.Step(player.Next(t));
                seen[(int)sim.Players[0].Form] = true;
                dual |= sim.Dual;
                mirror |= sim.Mirrored;
                mini |= sim.Players[0].Mini;
            }
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Completed));
            for (int f = 0; f < 8; f++)
                Assert.That(seen[f], Is.True, $"Không đi qua form {(FormKind)f}");
            Assert.That(dual && mirror && mini, Is.True, "Đi qua dual, mirror và mini");
        }

        [Test]
        public void Level3_Replay_Uses_Every_Form_Section()
        {
            // GDD 8.3: Level 3 dạy ship, ball, UFO, wave — đường thắng không được đi tắt qua portal.
            var sim = Load("level_03");
            var replay = LoadReplay("level_03");
            var player = new Replay.Player(replay);
            var seen = new bool[8];
            for (int t = 1; t <= replay.Length + 10 && sim.Status == SimStatus.Running; t++)
            {
                sim.Step(player.Next(t));
                seen[(int)sim.Players[0].Form] = true;
            }
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Completed));
            foreach (var f in new[] { FormKind.Ship, FormKind.Ball, FormKind.Ufo, FormKind.Wave })
                Assert.That(seen[(int)f], Is.True, $"Không đi qua đoạn {f}");
        }

        [Test]
        public void Level2_Gate_Needs_Move_Trigger()
        {
            // Cùng replay thắng, nhưng bỏ trigger Move: cổng không mở và người chơi đâm vào cổng.
            var json = File.ReadAllText(Path.Combine(TestUtil.LevelsDir(), "level_02.json"));
            var level = LevelSerializer.FromJson(json);
            Assert.That(level.Objects.Exists(o => o.Type == ObjectType.TriggerMove), Is.True);
            level.Objects.RemoveAll(o => o.Type == ObjectType.TriggerMove);
            var sim = TestUtil.Sim(level);
            var status = Replay.Run(sim, LoadReplay("level_02"), 10);
            Assert.That(status, Is.EqualTo(SimStatus.Dead));
            Assert.That(sim.Players[0].X, Is.InRange(136f, 139f), "Chết ở cổng x = 138");
        }

        [TestCaseSource(nameof(Levels))]
        public void Level_Is_Not_Trivial(string name)
        {
            // Không bấm gì thì phải chết: level có thử thách thật.
            var sim = Load(name);
            TestUtil.Run(sim, TestUtil.Seconds(120f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
        }

        [TestCaseSource(nameof(MvpLevels))]
        public void Level_Length_About_300_Blocks(string name)
        {
            var sim = Load(name);
            Assert.That(sim.FinishX, Is.InRange(250f, 400f));
        }
    }
}
