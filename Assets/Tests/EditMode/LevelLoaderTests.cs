using System.IO;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Nạp level JSON (TECH_PLAN 6, 8.1 Level_Loader).</summary>
    public class LevelLoaderTests
    {
        const string Sample = @"{
  // chú thích được phép
  ""name"": ""Mẫu"",
  ""startSpeed"": 2,
  ""startForm"": ""Ship"",
  ""objects"": [
    {""id"": ""Spike"", ""x"": 12, ""y"": 0.5},
    {""id"": 1, ""x"": 3.5, ""y"": 0.5, ""rot"": 90, ""groupIds"": [4, 7]},
    {""id"": ""OrbYellow"", ""x"": 3.5, ""y"": 2, ""params"": {""multi"": true}},
    {""id"": ""FinishLine"", ""x"": 50, ""y"": 0}
  ]
}";

        [Test]
        public void Level_Loader_Reads_All_Fields()
        {
            var l = LevelSerializer.FromJson(Sample);
            Assert.That(l.Name, Is.EqualTo("Mẫu"));
            Assert.That(l.StartSpeed, Is.EqualTo(2));
            Assert.That(l.StartForm, Is.EqualTo(FormKind.Ship));
            Assert.That(l.Objects.Count, Is.EqualTo(4));
            Assert.That(l.Objects[1].Type, Is.EqualTo(ObjectType.Block), "id số");
            Assert.That(l.Objects[1].Rot, Is.EqualTo(90f));
            Assert.That(l.Objects[1].GroupIds, Is.EqualTo(new[] { 4, 7 }));
            Assert.That(l.Objects[2].GetBool("multi", false), Is.True);
        }

        [Test]
        public void Level_Loader_Bake_Sorts_By_X_Stable()
        {
            var baked = LevelBaker.Bake(LevelSerializer.FromJson(Sample), TestUtil.Config());
            var xs = baked.Objects.Select(o => o.X).ToArray();
            Assert.That(xs, Is.Ordered);
            // Hai object cùng x = 3.5: giữ thứ tự gốc (Block trước Orb).
            Assert.That(baked.Objects[0].Type, Is.EqualTo(ObjectType.Block));
            Assert.That(baked.Objects[1].Type, Is.EqualTo(ObjectType.OrbYellow));
            Assert.That(baked.HasFinish, Is.True);
            Assert.That(baked.FinishX, Is.EqualTo(50f));
        }

        [Test]
        public void Level_Loader_Roundtrip()
        {
            var a = LevelSerializer.FromJson(Sample);
            var json = LevelSerializer.ToJson(a);
            var b = LevelSerializer.FromJson(json);
            Assert.That(b.Objects.Count, Is.EqualTo(a.Objects.Count));
            for (int i = 0; i < a.Objects.Count; i++)
            {
                Assert.That(b.Objects[i].Type, Is.EqualTo(a.Objects[i].Type));
                Assert.That(b.Objects[i].X, Is.EqualTo(a.Objects[i].X));
                Assert.That(b.Objects[i].Y, Is.EqualTo(a.Objects[i].Y));
                Assert.That(b.Objects[i].Rot, Is.EqualTo(a.Objects[i].Rot));
            }
            Assert.That(b.StartForm, Is.EqualTo(a.StartForm));
            Assert.That(LevelSerializer.ToJson(b), Is.EqualTo(json));
        }

        [Test]
        public void Level_Loader_Rejects_Unknown_Id()
        {
            Assert.Throws<System.FormatException>(() =>
                LevelSerializer.FromJson(@"{""objects"": [{""id"": ""Banana"", ""x"": 1, ""y"": 1}]}"));
            Assert.Throws<System.FormatException>(() =>
                LevelSerializer.FromJson(@"{""objects"": [{""id"": 999, ""x"": 1, ""y"": 1}]}"));
        }

        [Test]
        public void Validator_Reports_Missing_Finish_And_Duplicates()
        {
            var l = new LevelData { Name = "x" }
                .Add(ObjectType.Block, 1, 0.5f)
                .Add(ObjectType.Block, 1, 0.5f);
            var issues = LevelValidator.Validate(l);
            Assert.That(issues.Any(i => i.Contains("FinishLine")), Is.True);
            Assert.That(issues.Any(i => i.Contains("trùng")), Is.True);
        }

        [Test]
        public void Shipped_Levels_Are_Valid()
        {
            var files = Directory.GetFiles(TestUtil.LevelsDir(), "*.json")
                .Where(f => !f.EndsWith(".replay.json")).ToArray();
            Assert.That(files.Length, Is.GreaterThanOrEqualTo(4), "3 level mẫu MVP (GDD 8.3) và level thử nghiệm");
            // Level làm tay: không lỗi, không cảnh báo. Level nhập từ Geometry Dash (level_NN_tên.json) có thể còn cảnh báo
            // hợp lệ (bản sao khác group, khối có group nằm dưới sàn chờ Move) nhưng không được có lỗi.
            foreach (var f in files)
            {
                var level = LevelSerializer.FromJson(File.ReadAllText(f));
                var name = Path.GetFileNameWithoutExtension(f);
                if (System.Text.RegularExpressions.Regex.IsMatch(name, @"^level_\d+$"))
                    Assert.That(LevelValidator.Validate(level), Is.Empty, name);
                else
                    Assert.That(LevelValidator.Check(level).Where(i => i.Severity == IssueSeverity.Error).Select(i => i.Message), Is.Empty, name);
            }
        }
    }
}
