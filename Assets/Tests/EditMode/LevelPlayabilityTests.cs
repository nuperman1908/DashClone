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
        static readonly string[] Levels = { "level_01", "level_02", "level_03" };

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

        [TestCaseSource(nameof(Levels))]
        public void Level_Is_Not_Trivial(string name)
        {
            // Không bấm gì thì phải chết: level có thử thách thật.
            var sim = Load(name);
            TestUtil.Run(sim, TestUtil.Seconds(120f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Dead));
        }

        [TestCaseSource(nameof(Levels))]
        public void Level_Length_About_300_Blocks(string name)
        {
            var sim = Load(name);
            Assert.That(sim.FinishX, Is.InRange(250f, 400f));
        }
    }
}
