using System;
using System.IO;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    public class UserLevelStoreTests
    {
        string _dir;
        long _now;
        UserLevelStore _store;

        [SetUp]
        public void Setup()
        {
            _dir = Path.Combine(Path.GetTempPath(), "dashclone_store_" + Guid.NewGuid().ToString("N"));
            _now = 1_700_000_000;
            _store = new UserLevelStore(_dir, () => _now);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        [Test]
        public void Create_Assigns_Id_And_Appears_In_List()
        {
            var level = _store.Create("  Tuấn  ");
            Assert.IsTrue(UserLevelStore.IsValidId(level.Id));
            Assert.AreEqual("Tuấn", level.Author);
            Assert.AreEqual(_now, level.CreatedUtc);
            var list = _store.List();
            Assert.AreEqual(1, list.Count);
            Assert.AreEqual(level.Id, list[0].Id);
            Assert.AreEqual(1, list[0].ObjectCount);
        }

        [Test]
        public void Save_Then_Load_Round_Trips()
        {
            var level = _store.Create("a");
            level.Objects.Add(new LevelObject(ObjectType.Spike, 5.5f, 0.5f));
            level.SongOffset = 2.5f;
            _now += 60;
            _store.Save(level);
            var loaded = _store.Load(level.Id);
            Assert.AreEqual(LevelSerializer.ToJson(level), LevelSerializer.ToJson(loaded));
            Assert.AreEqual(_now, loaded.ModifiedUtc);
            Assert.AreEqual(1_700_000_000, loaded.CreatedUtc);
        }

        [Test]
        public void List_Is_Newest_First()
        {
            var a = _store.Create("a");
            _now += 10;
            var b = _store.Create("b");
            _now += 10;
            _store.Save(a);
            Assert.AreEqual(new[] { a.Id, b.Id }, _store.List().Select(e => e.Id).ToArray());
        }

        [Test]
        public void Save_Leaves_No_Temp_File()
        {
            var level = _store.Create("a");
            _store.Save(level);
            Assert.IsEmpty(Directory.GetFiles(_dir, "*.tmp"));
        }

        [Test]
        public void Delete_Removes_Every_Related_File()
        {
            var level = _store.Create("a");
            _store.SaveReplay(level.Id, "{}");
            _store.SaveAutosave(level);
            File.WriteAllBytes(_store.MusicPath(level.Id, "mp3"), new byte[] { 1 });
            _store.Delete(level.Id);
            Assert.IsEmpty(Directory.GetFiles(_dir).Where(f => !f.EndsWith("index.json")).ToArray());
            Assert.IsEmpty(_store.List());
        }

        [Test]
        public void Duplicate_Copies_Music_And_Gets_New_Id()
        {
            var level = _store.Create("a");
            level.Name = "Hay";
            _store.Save(level);
            File.WriteAllBytes(_store.MusicPath(level.Id, "ogg"), new byte[] { 1, 2, 3 });
            var copy = _store.Duplicate(level.Id);
            Assert.AreNotEqual(level.Id, copy.Id);
            Assert.AreEqual("Hay (bản sao)", copy.Name);
            Assert.AreEqual(new byte[] { 1, 2, 3 }, File.ReadAllBytes(_store.FindMusic(copy.Id)));
            Assert.AreEqual(2, _store.List().Count);
        }

        [Test]
        public void Save_Invalidates_Verification_And_Replay()
        {
            var level = _store.Create("a");
            _store.SaveReplay(level.Id, "{}");
            _store.SetVerified(level.Id, true);
            Assert.IsTrue(_store.Find(level.Id).Verified);
            _store.Save(level);
            Assert.IsFalse(_store.Find(level.Id).Verified);
            Assert.IsNull(_store.LoadReplay(level.Id));
        }

        [Test]
        public void Best_Percent_Only_Increases_And_Persists()
        {
            var level = _store.Create("a");
            _store.SetBestPercent(level.Id, 40);
            _store.SetBestPercent(level.Id, 25);
            Assert.AreEqual(40, new UserLevelStore(_dir).Find(level.Id).BestPercent);
        }

        [Test]
        public void Index_Is_Rebuilt_When_Missing_Or_Corrupt()
        {
            var level = _store.Create("a");
            File.WriteAllText(Path.Combine(_dir, "index.json"), "{ không phải json");
            var reopened = new UserLevelStore(_dir);
            Assert.AreEqual(1, reopened.List().Count);
            File.Delete(Path.Combine(_dir, "index.json"));
            Assert.AreEqual(level.Id, new UserLevelStore(_dir).List()[0].Id);
        }

        [Test]
        public void List_Drops_Entries_Whose_File_Vanished()
        {
            var level = _store.Create("a");
            File.Delete(_store.LevelPath(level.Id));
            Assert.IsEmpty(_store.List());
        }

        [Test]
        public void Corrupt_Level_File_Is_Skipped_But_Not_Deleted()
        {
            string id = UserLevelStore.NewId();
            string path = Path.Combine(_dir, id + ".json");
            File.WriteAllText(path, "{{{");
            Assert.IsEmpty(_store.List());
            Assert.IsTrue(File.Exists(path));
        }

        [TestCase("..\\evil")]
        [TestCase("../evil")]
        [TestCase("")]
        [TestCase("ABCDEF0123456789ABCDEF0123456789")]
        [TestCase("zzzz")]
        public void Invalid_Id_Is_Rejected(string id)
        {
            Assert.IsFalse(UserLevelStore.IsValidId(id));
            Assert.Throws<ArgumentException>(() => _store.Load(id));
            Assert.Throws<ArgumentException>(() => _store.Delete(id));
        }

        [Test]
        public void Autosave_Is_Newer_Until_Saved()
        {
            var level = _store.Create("a");
            Assert.IsFalse(_store.HasNewerAutosave(level.Id));
            File.SetLastWriteTimeUtc(_store.LevelPath(level.Id), DateTime.UtcNow.AddMinutes(-5));
            level.Objects.Add(new LevelObject(ObjectType.Block, 3.5f, 0.5f));
            _store.SaveAutosave(level);
            Assert.IsTrue(_store.HasNewerAutosave(level.Id));
            Assert.AreEqual(2, _store.LoadAutosave(level.Id).Objects.Count);
            _store.Save(level);
            Assert.IsFalse(_store.HasNewerAutosave(level.Id));
        }

        [Test]
        public void Name_Is_Sanitized()
        {
            Assert.AreEqual("ab", UserLevelStore.Sanitize("a\u0001b\n"));
            Assert.AreEqual(40, UserLevelStore.Sanitize(new string('x', 100)).Length);
            Assert.AreEqual("Level", UserLevelStore.Sanitize("   "));
        }

        [Test]
        public void Oversized_File_Is_Rejected()
        {
            var level = _store.Create("a");
            File.WriteAllBytes(_store.LevelPath(level.Id), new byte[UserLevelStore.MaxFileBytes + 1]);
            Assert.Throws<InvalidDataException>(() => _store.Load(level.Id));
        }
    }

    public class LevelVersionTests
    {
        [Test]
        public void Old_File_Without_Version_Or_Identity_Still_Loads()
        {
            var l = LevelSerializer.FromJson("{\"name\": \"x\", \"objects\": []}");
            Assert.AreEqual("", l.Id);
            Assert.AreEqual(0, l.CreatedUtc);
        }

        [Test]
        public void Newer_Version_Is_Rejected_With_Clear_Error()
        {
            var ex = Assert.Throws<LevelVersionException>(() => LevelSerializer.FromJson("{\"version\": 99, \"objects\": []}"));
            Assert.AreEqual(99, ex.Version);
            StringAssert.Contains("99", ex.Message);
        }

        [Test]
        public void Identity_Fields_Round_Trip_But_Are_Omitted_When_Empty()
        {
            var l = new LevelData { Name = "n" };
            StringAssert.DoesNotContain("author", LevelSerializer.ToJson(l));
            l.Id = UserLevelStore.NewId(); l.Author = "A"; l.CreatedUtc = 1_700_000_000; l.ModifiedUtc = 1_700_000_500;
            var b = LevelSerializer.FromJson(LevelSerializer.ToJson(l));
            Assert.AreEqual(l.Id, b.Id);
            Assert.AreEqual("A", b.Author);
            Assert.AreEqual(1_700_000_000, b.CreatedUtc);
            Assert.AreEqual(1_700_000_500, b.ModifiedUtc);
        }

        [Test]
        public void Undo_Of_Meta_Edit_Never_Changes_Identity()
        {
            var m = new LevelEditModel(LevelEditModel.NewLevel());
            m.SetMeta("name", l => l.Name = "B");
            m.Level.Id = UserLevelStore.NewId();
            string id = m.Level.Id;
            m.Undo();
            Assert.AreEqual(id, m.Level.Id);
        }
    }
}
