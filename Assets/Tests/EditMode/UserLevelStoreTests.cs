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
            level.Song = LevelData.UserSong; // nhạc chỉ được giữ khi level dùng nhạc người chơi
            _store.Save(level);
            File.WriteAllBytes(_store.MusicPath(level.Id, "ogg"), new byte[] { 1, 2, 3 });
            var copy = _store.Duplicate(level.Id);
            Assert.AreNotEqual(level.Id, copy.Id);
            Assert.AreEqual("Hay (bản sao)", copy.Name);
            Assert.AreEqual(new byte[] { 1, 2, 3 }, File.ReadAllBytes(_store.FindMusic(copy.Id)));
            Assert.AreEqual(2, _store.List().Count);
        }

        [Test]
        public void Save_Keeps_Verification_Only_While_Simulated_Content_Is_Unchanged()
        {
            var level = _store.Create("a");
            var replay = new Replay { LevelHash = "khac" };
            Assert.IsFalse(_store.SaveVerification(level.Id, replay), "băm không khớp thì không nhận");
            replay.LevelHash = LevelHash.Compute(level);
            Assert.IsTrue(_store.SaveVerification(level.Id, replay));
            Assert.IsTrue(_store.Find(level.Id).Verified);

            // Đổi tên, nhạc, nhịp, điểm xuất phát: vẫn xác minh (FDD 7.1).
            level.Name = "Tên mới";
            level.Song = "abc";
            level.SongOffset = 1.5f;
            level.Bpm = 90f;
            level.Editor.HasStartPos = true;
            _store.Save(level);
            Assert.IsTrue(_store.Find(level.Id).Verified);
            Assert.IsNotNull(_store.LoadVerification(level.Id));

            // Sửa một object: mất xác minh. Sửa lại như cũ: có lại.
            level.Objects[0].X += 1f;
            _store.Save(level);
            Assert.IsFalse(_store.Find(level.Id).Verified);
            Assert.IsNull(_store.LoadVerification(level.Id));
            level.Objects[0].X -= 1f;
            _store.Save(level);
            Assert.IsTrue(_store.Find(level.Id).Verified);

            // Index mất: dựng lại từ replay cục bộ.
            File.Delete(Path.Combine(_dir, "index.json"));
            var fresh = new UserLevelStore(_dir, () => _now);
            Assert.IsTrue(fresh.Find(level.Id).Verified);
            fresh.ClearVerification(level.Id);
            Assert.IsFalse(fresh.Find(level.Id).Verified);
            Assert.IsNull(fresh.LoadReplay(level.Id));
        }

        [Test]
        public void Changing_Content_Resets_Best_Percent()
        {
            var level = _store.Create("a");
            _store.SetBestPercent(level.Id, 40);
            level.Name = "x";
            _store.Save(level);
            Assert.AreEqual(40, _store.Find(level.Id).BestPercent);
            level.Objects.Add(new LevelObject(ObjectType.Block, 3.5f, 0.5f));
            _store.Save(level);
            Assert.AreEqual(0, _store.Find(level.Id).BestPercent);
        }

        [Test]
        public void Staged_Music_Is_Committed_On_Save_And_Discarded_Otherwise()
        {
            var level = _store.Create("a");
            var a = new byte[] { 1, 2, 3 };
            var b = new byte[] { 4, 5, 6, 7 };
            level.Song = LevelData.UserSong;
            level.MusicHash = _store.StageMusic(level.Id, a, "ogg");
            Assert.IsNull(_store.FindMusic(level.Id), "chưa lưu thì chưa có nhạc chính thức");
            Assert.That(_store.ResolveMusic(level), Does.Contain(".music-"));
            _store.Save(level);
            Assert.That(_store.FindMusic(level.Id), Does.EndWith(".music.ogg"));
            CollectionAssert.AreEqual(a, File.ReadAllBytes(_store.ResolveMusic(level)));

            // Chèn nhạc khác rồi Undo (MusicHash quay về bản cũ) rồi lưu: vẫn là nhạc cũ, bản chờ bị dọn.
            string oldHash = level.MusicHash;
            level.MusicHash = _store.StageMusic(level.Id, b, "wav");
            CollectionAssert.AreEqual(b, File.ReadAllBytes(_store.ResolveMusic(level)));
            level.MusicHash = oldHash;
            CollectionAssert.AreEqual(a, File.ReadAllBytes(_store.ResolveMusic(level)));
            _store.Save(level);
            Assert.That(Directory.GetFiles(_dir, "*.music-*"), Is.Empty);
            CollectionAssert.AreEqual(a, File.ReadAllBytes(_store.FindMusic(level.Id)));

            // Chèn wav, lưu: thay ogg.
            level.MusicHash = _store.StageMusic(level.Id, b, "wav");
            _store.Save(level);
            Assert.That(_store.FindMusic(level.Id), Does.EndWith(".music.wav"));
            Assert.That(Directory.GetFiles(_dir, "*.music.*").Length, Is.EqualTo(1));

            // Gỡ nhạc rồi lưu: xóa file.
            level.Song = "";
            _store.Save(level);
            Assert.IsNull(_store.FindMusic(level.Id));
        }

        [Test]
        public void Orphan_Files_Are_Cleaned_On_Open()
        {
            var level = _store.Create("a");
            string orphan = UserLevelStore.NewId();
            File.WriteAllText(Path.Combine(_dir, orphan + ".replay.json"), "{}");
            File.WriteAllBytes(Path.Combine(_dir, orphan + ".music.ogg"), new byte[] { 1 });
            File.WriteAllText(Path.Combine(_dir, level.Id + ".json.tmp"), "x");
            var fresh = new UserLevelStore(_dir, () => _now);
            Assert.AreEqual(1, fresh.List().Count);
            Assert.That(Directory.GetFiles(_dir).Select(Path.GetFileName), Is.EquivalentTo(new[] { level.Id + ".json", "index.json" }));
        }

        [Test]
        public void Import_Gets_New_Id_Keeps_Origin_And_Writes_Music_And_Verification()
        {
            var src = LevelEditModel.NewLevel();
            src.Name = "Từ bạn";
            var replay = new Replay { LevelHash = LevelHash.Compute(src) };
            var imported = _store.Import(src, "a".PadRight(32, '0'), new byte[] { 9, 9 }, "mp3", replay);
            var e = _store.Find(imported.Id);
            Assert.IsTrue(e.Imported);
            Assert.IsTrue(e.Verified);
            Assert.AreEqual("a".PadRight(32, '0'), e.EffectiveOrigin);
            Assert.That(_store.FindMusic(imported.Id), Does.EndWith(".mp3"));
            Assert.AreEqual(1, _store.FindByOrigin("a".PadRight(32, '0')).Count);

            var again = _store.Import(_store.Load(imported.Id), e.OriginId, null, null, null, replaceId: imported.Id);
            Assert.IsNull(_store.Find(imported.Id), "Thay thế: bản cũ bị xóa");
            Assert.AreEqual(1, _store.List().Count);
            Assert.AreNotEqual(imported.Id, again.Id);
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
