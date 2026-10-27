using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Gói zip (FDD 9.2, E10) và nhận định dạng nhạc (8, E9): round-trip và bộ test tấn công ở mục 10.1.</summary>
    [TestFixture]
    public class PackageTests
    {
        static readonly byte[] Ogg = Head("OggS", 300);
        static readonly byte[] Wav = WavBytes();

        static byte[] Head(string magic, int len)
        {
            var b = new byte[len];
            Encoding.ASCII.GetBytes(magic).CopyTo(b, 0);
            for (int i = magic.Length; i < len; i++) b[i] = (byte)(i * 7);
            return b;
        }

        static byte[] WavBytes()
        {
            var b = new byte[64];
            Encoding.ASCII.GetBytes("RIFF").CopyTo(b, 0);
            Encoding.ASCII.GetBytes("WAVE").CopyTo(b, 8);
            return b;
        }

        static LevelData Level()
        {
            var l = LevelEditModel.NewLevel();
            l.Name = "Gói thử";
            l.Author = "Tôi";
            l.Id = UserLevelStore.NewId();
            l.Objects.Add(new LevelObject(ObjectType.Spike, 10.5f, 0.5f));
            return l;
        }

        static byte[] Zip(params (string name, byte[] data)[] entries)
        {
            var ms = new MemoryStream();
            using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
                foreach (var (name, data) in entries)
                {
                    var e = z.CreateEntry(name);
                    using (var s = e.Open()) s.Write(data, 0, data.Length);
                }
            return ms.ToArray();
        }

        static byte[] U(string s) => Encoding.UTF8.GetBytes(s);

        static (string, byte[])[] Entries(byte[] zip)
        {
            using (var z = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
                return z.Entries.Select(e =>
                {
                    var ms = new MemoryStream();
                    using (var s = e.Open()) s.CopyTo(ms);
                    return (e.FullName, ms.ToArray());
                }).ToArray();
        }

        // ------------------------------------------------------------ Round-trip

        [Test]
        public void Round_Trip_Keeps_Level_Music_And_Replay_Byte_For_Byte()
        {
            var level = Level();
            var replay = new Replay { Level = level.Name, Length = 99, LevelHash = LevelHash.Compute(level) };
            replay.Toggles.AddRange(new[] { 3, 9 });
            var info = new PackageMusicInfo { OriginalName = "bai hat.ogg", DurationSec = 12.5f };
            var zip = LevelPackage.Build(level, Ogg, AudioFormat.Ogg, info, replay, 1_700_000_000);

            var names = Entries(zip).Select(e => e.Item1).ToArray();
            CollectionAssert.AreEquivalent(new[] { "manifest.json", "level.json", "music.ogg", "replay.json" }, names);

            var p = LevelPackage.Open(zip);
            Assert.AreEqual(level.Id, p.Manifest.LevelId, "levelId gốc nằm trong manifest");
            Assert.AreEqual(LevelHash.Compute(level), LevelHash.Compute(p.Level));
            CollectionAssert.AreEqual(Ogg, p.Music);
            Assert.AreEqual(AudioFormat.Ogg, p.MusicFormat);
            Assert.AreEqual(LevelData.UserSong, p.Level.Song);
            Assert.AreEqual(LevelHash.Sha256Hex(Ogg), p.Level.MusicHash);
            Assert.AreEqual("bai hat.ogg", p.Level.MusicName);
            CollectionAssert.AreEqual(replay.Toggles, p.Replay.Toggles);
            Assert.AreEqual(replay.ToJson(), p.Replay.ToJson());
            Assert.That(p.Warnings, Is.Empty);
            Assert.AreEqual("", p.Level.Id, "Id do kho cấp khi nhập");

            // level.json trong gói: ToJson của level giống hệt (trừ Id), đọc được bằng trình giải nén thường.
            var json = Encoding.UTF8.GetString(Entries(zip).Single(e => e.Item1 == "level.json").Item2);
            var copy = level.Clone(); copy.Id = ""; copy.Song = LevelData.UserSong;
            Assert.AreEqual(LevelSerializer.ToJson(copy), json);
        }

        [Test]
        public void Replay_Is_Verified_On_Open_When_Config_Given()
        {
            var level = TestUtil.Flat();
            level.Objects[0].X = 30f;
            level.Objects.Add(new LevelObject(ObjectType.Spike, 12.5f, 0.5f));
            var solver = new LevelSolver();
            var replay = solver.Solve(TestUtil.Sim(level));
            Assert.IsNotNull(replay);
            replay.LevelHash = LevelHash.Compute(level);
            var zip = LevelPackage.Build(level, null, AudioFormat.Unknown, null, replay, 0);
            Assert.IsTrue(LevelPackage.Open(zip, TestUtil.Config()).ReplayVerified);

            // Replay thua: bỏ replay, gói vẫn nhập được.
            var bad = new Replay { Length = 10 };
            zip = LevelPackage.Build(level, null, AudioFormat.Unknown, null, bad, 0);
            var p = LevelPackage.Open(zip, TestUtil.Config());
            Assert.IsFalse(p.ReplayVerified);
            Assert.IsNull(p.Replay);
            Assert.That(p.Warnings, Has.Some.Contains("không thắng"));
        }

        [Test]
        public void Export_Without_Music_Keeps_Name_And_Hash_And_Reports_Missing()
        {
            var level = Level();
            var info = new PackageMusicInfo { OriginalName = "abc.ogg", Sha256 = LevelHash.Sha256Hex(Ogg), Bytes = Ogg.Length };
            var p = LevelPackage.Open(LevelPackage.Build(level, null, AudioFormat.Unknown, info, null, 0));
            Assert.IsTrue(p.MusicMissing);
            Assert.AreEqual("abc.ogg", p.Manifest.Music.OriginalName);
            Assert.AreEqual(LevelHash.Sha256Hex(Ogg), p.Level.MusicHash, "máy nhận dùng băm để tự khớp nếu có file trùng");
            Assert.That(p.Warnings, Has.Some.Contains("abc.ogg"));
        }

        [TestCase("Level: một/hai\\ba?", "Level mộthaiba.zip")]
        [TestCase("   ", "level.zip")]
        [TestCase("CON", "_CON.zip")]
        public void Safe_File_Name(string name, string expected) => Assert.AreEqual(expected, LevelPackage.SafeFileName(name));

        // ------------------------------------------------------------ Tấn công (10.1)

        static byte[] Valid() => LevelPackage.Build(Level(), null, AudioFormat.Unknown, null, null, 0);

        static string Reject(byte[] zip)
        {
            var e = Assert.Throws<PackageException>(() => LevelPackage.Open(zip));
            Assert.That(e.Message, Is.Not.Empty);
            return e.Message;
        }

        [Test]
        public void Rejects_Zip_Slip_Names()
        {
            var ok = Entries(Valid());
            Assert.That(Reject(Zip(ok.Concat(new[] { ("..\\x", U("bad")) }).ToArray())), Does.Contain("không an toàn"));
            Assert.That(Reject(Zip(ok.Concat(new[] { ("/abs", U("bad")) }).ToArray())), Does.Contain("không an toàn"));
            Assert.That(Reject(Zip(ok.Concat(new[] { ("sub/level.json", U("bad")) }).ToArray())), Does.Contain("không an toàn"));
        }

        [Test]
        public void Ignores_Unknown_Names_But_Counts_Them()
        {
            var ok = Entries(Valid());
            var p = LevelPackage.Open(Zip(ok.Concat(new[] { ("readme.txt", U("hi")) }).ToArray()));
            Assert.AreEqual(1, p.IgnoredEntries);
            Assert.That(p.Warnings, Has.Some.Contains("Bỏ qua 1"));
        }

        [Test]
        public void Rejects_Duplicate_Names_And_Too_Many_Entries()
        {
            var ok = Entries(Valid());
            Assert.That(Reject(Zip(ok.Concat(new[] { ("level.json", ok[1].Item2) }).ToArray())), Does.Contain("cùng tên"));
            var many = ok.Concat(Enumerable.Range(0, 7).Select(i => ("x" + i, U("a")))).ToArray();
            Assert.That(Reject(Zip(many)), Does.Contain("tối đa 8"));
        }

        [Test]
        public void Rejects_Zip_Bomb_By_Counting_Real_Bytes()
        {
            // Số 0 nén còn rất nhỏ: header ghi nhỏ, nội dung thật vượt trần JSON.
            var ok = Entries(Valid());
            var bomb = Zip(ok[0], ("level.json", new byte[LevelPackage.MaxJsonBytes + 1024 * 1024]));
            Assert.Less(bomb.Length, 100_000);
            Assert.That(Reject(bomb), Does.Contain("giới hạn kích thước"));
        }

        [Test]
        public void Rejects_Bad_Manifest_Level_And_Truncated_Zip()
        {
            var ok = Entries(Valid());
            var manifest = Encoding.UTF8.GetString(ok.Single(e => e.Item1 == "manifest.json").Item2);
            var wrongHash = manifest.Replace(LevelHash.Compute(LevelSerializer.FromJson(Encoding.UTF8.GetString(ok[1].Item2))), new string('0', 64));
            Assert.That(Reject(Zip(("manifest.json", U(wrongHash)), ok[1])), Does.Contain("Băm level"));
            Assert.That(Reject(Zip(ok[0], ("level.json", U("{\"objects\": [")))), Does.Contain("level.json hỏng"));
            Assert.That(Reject(Zip(ok[1])), Does.Contain("thiếu manifest"));
            Assert.That(Reject(Zip(ok[0])), Does.Contain("thiếu level.json"));
            var future = manifest.Replace("\"packageVersion\": 1", "\"packageVersion\": 9");
            Assert.That(Reject(Zip(("manifest.json", U(future)), ok[1])), Does.Contain("cập nhật game"));
            var valid = Valid();
            Assert.That(Reject(valid.Take(valid.Length / 2).ToArray()), Does.Contain("không phải gói"));
            Assert.That(Reject(U("không phải zip")), Does.Contain("không phải gói"));
            Assert.That(Reject(new byte[0]), Does.Contain("rỗng"));
            Assert.That(Reject(new byte[LevelPackage.MaxZipBytes + 1]), Does.Contain("25 MB"));
        }

        [Test]
        public void Rejects_Fake_Music_And_Music_Hash_Mismatch()
        {
            var level = Level();
            var info = new PackageMusicInfo { OriginalName = "x.ogg" };
            var ok = Entries(LevelPackage.Build(level, Ogg, AudioFormat.Ogg, info, null, 0));
            var exe = Head("MZ", 400);
            var fake = ok.Select(e => e.Item1 == "music.ogg" ? (e.Item1, exe) : e).ToArray();
            Assert.That(Reject(Zip(fake)), Does.Contain("không phải file nhạc"));
            var other = Head("OggS", 301);
            var swapped = ok.Select(e => e.Item1 == "music.ogg" ? (e.Item1, other) : e).ToArray();
            Assert.That(Reject(Zip(swapped)), Does.Contain("Băm nhạc"));
            var wrongExt = ok.Select(e => e.Item1 == "music.ogg" ? ("music.mp3", e.Item2) : e).ToArray();
            Assert.That(Reject(Zip(wrongExt)), Does.Contain("không phải file nhạc"));
        }

        [Test]
        public void Rejects_Levels_Over_User_Limits()
        {
            var level = Level();
            for (int i = 0; i < 30; i++) level.Objects.Add(new LevelObject(ObjectType.Block, i + 0.5f, 3.5f));
            var zip = LevelPackage.Build(level, null, AudioFormat.Unknown, null, null, 0);
            var e = Assert.Throws<PackageException>(() => LevelPackage.Open(zip, null, new LevelLimits { MaxObjects = 10 }));
            Assert.That(e.Message, Does.Contain("tối đa 10"));
        }

        // ------------------------------------------------------------ Nhạc (8, 9.3)

        [Test]
        public void Audio_Sniffer_Uses_Magic_Bytes_Not_Extension()
        {
            Assert.AreEqual(AudioFormat.Ogg, AudioSniffer.Detect(Ogg));
            Assert.AreEqual(AudioFormat.Wav, AudioSniffer.Detect(Wav));
            // MP3 không thẻ: khung MPEG1 Layer III 128 kbps 44.1 kHz.
            Assert.AreEqual(AudioFormat.Mp3, AudioSniffer.Detect(new byte[] { 0xFF, 0xFB, 0x90, 0x64, 0, 0 }));
            // MP3 có thẻ ID3v2 dài 20 byte rồi tới khung.
            var id3 = new byte[64];
            Encoding.ASCII.GetBytes("ID3").CopyTo(id3, 0);
            id3[3] = 4; id3[9] = 20;
            id3[30] = 0xFF; id3[31] = 0xFB; id3[32] = 0x90; id3[33] = 0x64;
            Assert.AreEqual(AudioFormat.Mp3, AudioSniffer.Detect(id3));
            id3[30] = 0x12;
            Assert.AreEqual(AudioFormat.Unknown, AudioSniffer.Detect(id3), "sau thẻ ID3 không có khung MPEG");
            Assert.AreEqual(AudioFormat.Unknown, AudioSniffer.Detect(Head("MZ", 100)));
            Assert.AreEqual(AudioFormat.Unknown, AudioSniffer.Detect(new byte[0]));
            Assert.AreEqual(AudioFormat.Unknown, AudioSniffer.Detect(new byte[] { 0x4F, 0x67 }), "file cắt ngang");
            Assert.AreEqual(AudioFormat.Unknown, AudioSniffer.Detect(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }), "sync nhưng bitrate cấm");
            Assert.AreEqual(AudioFormat.Unknown, AudioSniffer.Detect(Encoding.ASCII.GetBytes("RIFF0000AVI LIST")));
        }

        [Test]
        public void Tap_Tempo_Averages_And_Drops_Outliers()
        {
            var tap = new TapTempo();
            foreach (var t in new[] { 0.0, 0.5, 1.0, 1.5 }) tap.Tap(t);
            Assert.AreEqual(120f, tap.Bpm, 0.01f);
            tap.Tap(2.6); // lệch hẳn
            tap.Tap(3.1);
            Assert.AreEqual(120f, tap.Bpm, 0.5f);
            tap.Tap(10.0); // nghỉ lâu: bắt đầu lại
            Assert.AreEqual(0f, tap.Bpm);
        }

        [Test]
        public void Timeline_Follows_Speed_Portals()
        {
            var cfg = TestUtil.Config();
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.Speed2x, 20f, 1f));
            var tl = new LevelTimeline(level, cfg);
            float v1 = cfg.Speed(1), v2 = cfg.Speed(2);
            Assert.AreEqual(10f / v1, tl.TimeAt(10f), 1e-4f);
            Assert.AreEqual(20f / v1 + 10f / v2, tl.TimeAt(30f), 1e-4f);
            Assert.AreEqual(30f, tl.XAt(tl.TimeAt(30f)), 1e-3f);
            Assert.AreEqual(v2, tl.SpeedAt(25f));
            var beats = tl.BeatXs(60f, 0.5f, 20f);
            Assert.AreEqual(0.5f * v1, beats[0], 1e-3f, "giây nhạc 1 = giây level 0.5");
            Assert.AreEqual(1.5f * v1, beats[1], 1e-3f);
        }
    }

    /// <summary>Phần Core của chơi thử, xác minh, bộ giải chia lát (E5–E7).</summary>
    [TestFixture]
    public class PlaytestCoreTests
    {
        [Test]
        public void Start_State_Takes_Portals_Before_X()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.PortalShip, 10f, 2f));
            level.Objects.Add(new LevelObject(ObjectType.Speed3x, 12f, 1f));
            level.Objects.Add(new LevelObject(ObjectType.PortalGravityToggle, 14f, 2f));
            level.Objects.Add(new LevelObject(ObjectType.PortalSizeMini, 16f, 2f));
            level.Objects.Add(new LevelObject(ObjectType.PortalWave, 40f, 2f));
            var s = StartState.At(level, 30f);
            Assert.AreEqual(FormKind.Ship, s.Form);
            Assert.AreEqual(3, s.Speed);
            Assert.IsTrue(s.GravityFlipped);
            Assert.IsTrue(s.Mini);
            var start = StartState.At(level, 5f);
            Assert.AreEqual(FormKind.Cube, start.Form);
            Assert.AreEqual(1, start.Speed);

            var sim = TestUtil.Sim(level);
            sim.ResetAt(30f, s);
            Assert.AreEqual(30f, sim.Players[0].X);
            Assert.AreEqual(FormKind.Ship, sim.Players[0].Form);
            Assert.AreEqual(3, sim.SpeedIndex);
            Assert.AreEqual(-1, sim.Players[0].Gravity);
        }

        [Test]
        public void Ignore_Damage_Passes_Through_Spikes()
        {
            var level = TestUtil.Flat();
            level.Objects[0].X = 20f;
            for (int i = 3; i < 15; i++) level.Objects.Add(new LevelObject(ObjectType.Spike, i + 0.5f, 0.5f));
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, 240 * 10, TickInput.None);
            Assert.AreEqual(SimStatus.Dead, sim.Status);
            sim.IgnoreDamage = true;
            sim.Reset();
            TestUtil.Run(sim, 240 * 10, TickInput.None);
            Assert.AreEqual(SimStatus.Completed, sim.Status);
        }

        [Test]
        public void Sliced_Solver_Matches_Synchronous_And_Can_Be_Cancelled()
        {
            var level = TestUtil.Flat();
            level.Objects[0].X = 40f;
            foreach (float x in new[] { 10.5f, 20.5f, 30.5f }) level.Objects.Add(new LevelObject(ObjectType.Spike, x, 0.5f));
            var sync = new LevelSolver().Solve(TestUtil.Sim(level));
            Assert.IsNotNull(sync);

            var sliced = new LevelSolver();
            sliced.Begin(TestUtil.Sim(level));
            int slices = 0;
            float lastProgress = 0f;
            while (sliced.Step(50) == SolverState.Running)
            {
                Assert.GreaterOrEqual(sliced.Progress, lastProgress);
                lastProgress = sliced.Progress;
                slices++;
            }
            Assert.AreEqual(SolverState.Solved, sliced.State);
            Assert.Greater(slices, 0);
            CollectionAssert.AreEqual(sync.Toggles, sliced.Result.Toggles);
            Assert.AreEqual(sync.Length, sliced.Result.Length);

            var cancel = new LevelSolver();
            cancel.Begin(TestUtil.Sim(level));
            cancel.Step(10);
            cancel.Cancel();
            Assert.AreEqual(SolverState.Cancelled, cancel.State);
            Assert.AreEqual(SolverState.Cancelled, cancel.Step(1000));

            var hopeless = TestUtil.Flat();
            hopeless.Objects[0].X = 40f;
            for (int i = 0; i < 6; i++) hopeless.Objects.Add(new LevelObject(ObjectType.Block, 10.5f, i + 0.5f));
            var s = new LevelSolver { MaxNodes = 500 };
            s.Begin(TestUtil.Sim(hopeless));
            while (s.Step(64) == SolverState.Running) { }
            Assert.AreEqual(SolverState.NotFound, s.State);
        }

        [Test]
        public void Verification_Survives_Rename_But_Not_Content_Change()
        {
            var level = TestUtil.Flat();
            level.Objects[0].X = 30f;
            level.Objects.Add(new LevelObject(ObjectType.Spike, 12.5f, 0.5f));
            var replay = new LevelSolver().Solve(TestUtil.Sim(level));
            replay.LevelHash = LevelHash.Compute(level);
            var cfg = TestUtil.Config();
            Assert.IsTrue(LevelVerifier.Verify(level, replay, cfg));

            level.Name = "khác"; level.Song = "x"; level.SongOffset = 2f; level.Bpm = 77f; level.Author = "b";
            level.Editor.Guidelines.Add(1f); level.Editor.HasStartPos = true; level.Objects[1].Layer = 3;
            Assert.AreEqual(replay.LevelHash, LevelHash.Compute(level));
            Assert.IsTrue(LevelVerifier.Verify(level, replay, cfg));

            level.Objects[1].X += 0.25f;
            Assert.AreNotEqual(replay.LevelHash, LevelHash.Compute(level));
            Assert.IsFalse(LevelVerifier.Verify(level, replay, cfg), "băm khác thì không xác minh, kể cả khi replay vẫn thắng");
        }

        [Test]
        public void Replay_Json_Rejects_Garbage()
        {
            Assert.Throws<FormatException>(() => Replay.FromJson("{\"toggles\": [\"a\"]}"));
            Assert.Throws<FormatException>(() => Replay.FromJson("{\"toggles\": [5, 3]}"));
            Assert.Throws<FormatException>(() => Replay.FromJson("{\"length\": 1e12}"));
            var r = Replay.FromJson("{\"levelSha256\": \"ab\", \"length\": 4, \"toggles\": [1, 2]}");
            Assert.AreEqual("ab", r.LevelHash);
        }
    }
}
