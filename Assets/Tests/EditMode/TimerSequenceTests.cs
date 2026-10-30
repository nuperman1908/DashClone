using System.Collections.Generic;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>GĐ6 (linked-singing-quiche): bộ đếm giờ (Time, Time Event, Time Control), Sequence và Advanced Random.</summary>
    public class TimerSequenceTests
    {
        static LevelObject Obj(ObjectType t, float x, float y, int[] groups = null, Dictionary<string, object> p = null)
            => new LevelObject(t, x, y) { GroupIds = groups ?? new int[0], Params = p };

        static Dictionary<string, object> P(params (string k, object v)[] kv)
        {
            var d = new Dictionary<string, object>();
            foreach (var (k, v) in kv) d[k] = v is int i ? (double)i : v is float f ? (double)f : v;
            return d;
        }

        static void ToX(GameSimulation sim, float x)
        {
            for (int i = 0; i < 4000 && sim.Status == SimStatus.Running && sim.Players[0].X < x; i++)
                sim.Step(TickInput.None);
        }

        /// <summary>Chạy đến khi bộ đếm <paramref name="timer"/> đạt giờ <paramref name="t"/> (giờ của mô phỏng, không phải giờ thật).</summary>
        static void ToTime(GameSimulation sim, float t, int timer = 1)
        {
            for (int i = 0; i < 4000 && sim.Status == SimStatus.Running && sim.TimerValue(timer) < t; i++)
                sim.Step(TickInput.None);
        }

        static int First(GameSimulation sim, int group) => sim.Level.GroupMembers(group)[0];

        static void Probe(LevelData level, int group, float x = 40.5f, bool hidden = false)
            => level.Objects.Add(Obj(ObjectType.Block, x, 6.5f, new[] { group }, hidden ? P(("hidden", true)) : null));

        /// <summary>Trigger Toggle chỉ chạy khi được Spawn gọi: đặt group <paramref name="target"/> về <paramref name="on"/>.</summary>
        static void SpawnToggle(LevelData level, int ownGroup, int target, bool on)
            => level.Objects.Add(Obj(ObjectType.TriggerToggle, 1f, 0f, new[] { ownGroup }, P(("target", target), ("on", on), ("spawnOnly", true))));

        static void Time(LevelData level, float x, int timer = 1, float start = 0f, float mult = 1f, float stop = 0f)
            => level.Objects.Add(Obj(ObjectType.TriggerTime, x, 0f, null, P(("timer", timer), ("start", start), ("mult", mult), ("stop", stop))));

        static void TimeEvent(LevelData level, float time, int target, bool activate = true, bool spawn = false, int timer = 1)
            => level.Objects.Add(Obj(ObjectType.TriggerTimeEvent, 0f, 0f, null,
                P(("timer", timer), ("time", time), ("target", target), ("activate", activate), ("spawn", spawn))));

        static void Control(LevelData level, float x, bool pause, int timer = 1)
            => level.Objects.Add(Obj(ObjectType.TriggerTimeControl, x, 0f, null, P(("timer", timer), ("pause", pause))));

        // ---- Đăng ký, schema ----

        [Test]
        public void Ids_Registry_Category_And_Palette()
        {
            Assert.That((int)ObjectType.TriggerTime, Is.EqualTo(226));
            Assert.That((int)ObjectType.TriggerTimeEvent, Is.EqualTo(227));
            Assert.That((int)ObjectType.TriggerTimeControl, Is.EqualTo(228));
            Assert.That((int)ObjectType.TriggerSequence, Is.EqualTo(229));
            Assert.That((int)ObjectType.TriggerAdvancedRandom, Is.EqualTo(230));
            foreach (var t in new[] { ObjectType.TriggerTime, ObjectType.TriggerTimeEvent, ObjectType.TriggerTimeControl, ObjectType.TriggerSequence, ObjectType.TriggerAdvancedRandom })
            {
                Assert.That(ObjectRegistry.CategoryOf(t), Is.EqualTo(ObjectCategory.Script), t.ToString());
                CollectionAssert.Contains(EditorPalette.All, t, t.ToString());
                Assert.That(ParamSchema.Help(t), Is.Not.Empty, t.ToString());
                Assert.That(EditorPalette.GroupOf(t), Is.EqualTo(EditorPalette.GroupOf(ObjectType.TriggerRandom)), $"{t} cùng tab Logic với Random");
            }
        }

        [Test]
        public void ParamSchema_Keys_And_Defaults()
        {
            CollectionAssert.IsSubsetOf(new[] { "timer", "start", "mult", "stop" }, ParamSchema.For(ObjectType.TriggerTime).Select(d => d.Key).ToArray());
            CollectionAssert.IsSubsetOf(new[] { "timer", "time", "target", "activate", "spawn" }, ParamSchema.For(ObjectType.TriggerTimeEvent).Select(d => d.Key).ToArray());
            CollectionAssert.IsSubsetOf(new[] { "timer", "pause" }, ParamSchema.For(ObjectType.TriggerTimeControl).Select(d => d.Key).ToArray());
            CollectionAssert.IsSubsetOf(new[] { "g1", "g2", "g3", "g4", "g5", "g6", "mode" }, ParamSchema.For(ObjectType.TriggerSequence).Select(d => d.Key).ToArray());
            CollectionAssert.IsSubsetOf(new[] { "g1", "w1", "g6", "w6" }, ParamSchema.For(ObjectType.TriggerAdvancedRandom).Select(d => d.Key).ToArray());
            Assert.That(ParamSchema.Find(ObjectType.TriggerTime, "mult").Default, Is.EqualTo(1.0));
            Assert.That(ParamSchema.Find(ObjectType.TriggerSequence, "mode").Default, Is.EqualTo("stop"));
        }

        // ---- Time ----

        [Test]
        public void Timer_Does_Not_Exist_Until_Time_Trigger_Fires()
        {
            var level = TestUtil.Flat();
            Time(level, 30f);
            var sim = TestUtil.Sim(level);
            Assert.That(sim.TimerValue(1), Is.EqualTo(0f));
            Assert.That(sim.IsTimerRunning(1), Is.False);
            ToX(sim, 20f);
            Assert.That(sim.TimerValue(1), Is.EqualTo(0f), "icon chưa tới Trigger Time");
            Assert.That(sim.IsTimerRunning(1), Is.False);
            ToX(sim, 32f);
            Assert.That(sim.IsTimerRunning(1), Is.True);
            Assert.That(sim.TimerValue(1), Is.GreaterThan(0f));
        }

        [Test]
        public void Timer_Advances_By_Tick_And_Mult_Scales_It()
        {
            var one = TestUtil.Sim(Flat(timeMult: 1f));
            var two = TestUtil.Sim(Flat(timeMult: 2f));
            TestUtil.Run(one, TestUtil.Seconds(1.5f), TickInput.None);
            TestUtil.Run(two, TestUtil.Seconds(1.5f), TickInput.None);
            Assert.That(one.TimerValue(1), Is.InRange(1.0f, 1.5f), "chạy theo tick, không quá thời gian đã mô phỏng");
            Assert.That(two.TimerValue(1), Is.EqualTo(one.TimerValue(1) * 2f).Within(1e-3));
        }

        static LevelData Flat(float timeMult)
        {
            var level = TestUtil.Flat();
            Time(level, 1f, mult: timeMult);
            return level;
        }

        [Test]
        public void Time_Start_Value_Offsets_Timer_And_Stop_Clamps_It()
        {
            var level = TestUtil.Flat();
            Time(level, 1f, start: 2f, stop: 3f);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(0.3f), TickInput.None);
            Assert.That(sim.TimerValue(1), Is.GreaterThanOrEqualTo(2f), "bắt đầu từ giờ start");
            Assert.That(sim.IsTimerRunning(1), Is.True);
            TestUtil.Run(sim, TestUtil.Seconds(3f), TickInput.None);
            Assert.That(sim.TimerValue(1), Is.EqualTo(3f), "chạm giờ dừng thì kẹp lại");
            Assert.That(sim.IsTimerRunning(1), Is.False);
        }

        [Test]
        public void Timers_With_Different_Ids_Are_Independent()
        {
            var level = TestUtil.Flat();
            Time(level, 1f, timer: 1);
            Time(level, 30f, timer: 2);
            var sim = TestUtil.Sim(level);
            ToX(sim, 20f);
            Assert.That(sim.TimerValue(1), Is.GreaterThan(0f));
            Assert.That(sim.TimerValue(2), Is.EqualTo(0f));
            Assert.That(sim.TimerValue(99), Is.EqualTo(0f), "mã không có trong level");
        }

        // ---- Time Event ----

        [Test]
        public void TimeEvent_Fires_Once_When_Timer_Reaches_Its_Time()
        {
            var level = TestUtil.Flat();
            Probe(level, 1, hidden: true);
            Time(level, 1f);
            TimeEvent(level, 1f, target: 1);
            var sim = TestUtil.Sim(level);
            int probe = First(sim, 1);
            ToTime(sim, 0.8f);
            Assert.That(sim.IsHidden(probe), Is.True, "chưa đến giờ");
            ToTime(sim, 1.2f);
            Assert.That(sim.IsHidden(probe), Is.False, "đến giờ: hiện group");
        }

        [Test]
        public void TimeEvent_Activate_False_Hides_Group()
        {
            var level = TestUtil.Flat();
            Probe(level, 1);
            Time(level, 1f);
            TimeEvent(level, 0.5f, target: 1, activate: false);
            var sim = TestUtil.Sim(level);
            int probe = First(sim, 1);
            ToTime(sim, 0.3f);
            Assert.That(sim.IsHidden(probe), Is.False);
            ToTime(sim, 0.7f);
            Assert.That(sim.IsHidden(probe), Is.True);
        }

        [Test]
        public void TimeEvent_Never_Fires_Without_A_Started_Timer()
        {
            var level = TestUtil.Flat();
            Probe(level, 1, hidden: true);
            TimeEvent(level, 0f, target: 1);
            var sim = TestUtil.Sim(level);
            TestUtil.Run(sim, TestUtil.Seconds(3f), TickInput.None);
            Assert.That(sim.IsHidden(First(sim, 1)), Is.True, "không có Trigger Time khởi động bộ đếm");
        }

        [Test]
        public void TimeEvent_Spawn_Mode_Calls_Triggers_In_Group()
        {
            var level = TestUtil.Flat();
            Probe(level, 1);
            SpawnToggle(level, ownGroup: 5, target: 1, on: false);
            Time(level, 1f);
            TimeEvent(level, 0.5f, target: 5, spawn: true);
            var sim = TestUtil.Sim(level);
            int probe = First(sim, 1);
            ToTime(sim, 0.3f);
            Assert.That(sim.IsHidden(probe), Is.False);
            ToTime(sim, 0.8f);
            Assert.That(sim.IsHidden(probe), Is.True);
        }

        [Test]
        public void Time_Trigger_Run_Again_Rearms_Time_Events()
        {
            var level = TestUtil.Flat();
            Probe(level, 1);
            Time(level, 1f);
            TimeEvent(level, 0.5f, target: 1, activate: false);
            // x=39: hiện lại group; x=40: chạy lại bộ đếm từ 0 nên Time Event phải kích hoạt lần nữa.
            level.Objects.Add(Obj(ObjectType.TriggerToggle, 39f, 0f, null, P(("target", 1), ("on", true))));
            Time(level, 40f);
            var sim = TestUtil.Sim(level);
            int probe = First(sim, 1);
            ToX(sim, 38f);
            Assert.That(sim.IsHidden(probe), Is.True, "lần đầu đã ẩn");
            ToX(sim, 40.5f);
            Assert.That(sim.IsHidden(probe), Is.False, "Toggle hiện lại, bộ đếm vừa chạy lại");
            Assert.That(sim.TimerValue(1), Is.LessThan(0.3f));
            ToTime(sim, 0.7f);
            Assert.That(sim.IsHidden(probe), Is.True, "Time Event chạy lần hai");
        }

        // ---- Time Control ----

        [Test]
        public void TimeControl_Pauses_And_Resumes_The_Timer()
        {
            var level = TestUtil.Flat();
            Time(level, 1f);
            Control(level, 21f, pause: true);
            Control(level, 41f, pause: false);
            var sim = TestUtil.Sim(level);
            ToX(sim, 25f);
            float paused = sim.TimerValue(1);
            Assert.That(sim.IsTimerRunning(1), Is.False);
            Assert.That(paused, Is.GreaterThan(0f));
            ToX(sim, 38f);
            Assert.That(sim.TimerValue(1), Is.EqualTo(paused), "đang tạm dừng: giờ đứng yên");
            ToX(sim, 45f);
            Assert.That(sim.IsTimerRunning(1), Is.True);
            Assert.That(sim.TimerValue(1), Is.GreaterThan(paused));
        }

        [Test]
        public void TimeControl_Does_Nothing_Before_Timer_Starts()
        {
            var level = TestUtil.Flat();
            Control(level, 5f, pause: false);
            Time(level, 30f);
            var sim = TestUtil.Sim(level);
            ToX(sim, 20f);
            Assert.That(sim.IsTimerRunning(1), Is.False, "chạy tiếp không tự khởi động bộ đếm");
            Assert.That(sim.TimerValue(1), Is.EqualTo(0f));
        }

        [Test]
        public void TimeControl_Resume_Does_Not_Revive_A_Timer_That_Hit_Its_Stop_Time()
        {
            var level = TestUtil.Flat();
            Time(level, 1f, stop: 0.5f);
            Control(level, 30f, pause: false);
            var sim = TestUtil.Sim(level);
            ToX(sim, 35f);
            Assert.That(sim.TimerValue(1), Is.EqualTo(0.5f));
            Assert.That(sim.IsTimerRunning(1), Is.False);
        }

        // ---- Sequence ----

        /// <summary>
        /// Group 11, 12 hiện sẵn. Sequence (group 50) gồm bước 1 = ẩn 11, bước 2 = ẩn 12; Time Event spawn nó lúc 0.5, 1, 1.5 s.
        /// Lúc 1.25 s hai group được hiện lại, nên lần gọi thứ ba (bước 3 nếu có) quyết định cái nào bị ẩn.
        /// </summary>
        static LevelData SequenceLevel(string mode)
        {
            var level = TestUtil.Flat();
            Probe(level, 11, 40.5f);
            Probe(level, 12, 41.5f);
            SpawnToggle(level, ownGroup: 21, target: 11, on: false);
            SpawnToggle(level, ownGroup: 22, target: 12, on: false);
            level.Objects.Add(Obj(ObjectType.TriggerSequence, 1f, 0f, new[] { 50 },
                P(("g1", 21), ("g2", 22), ("mode", mode), ("spawnOnly", true))));
            Time(level, 1f);
            TimeEvent(level, 0.5f, target: 50, spawn: true);
            TimeEvent(level, 1f, target: 50, spawn: true);
            TimeEvent(level, 1.25f, target: 11);
            TimeEvent(level, 1.25f, target: 12);
            TimeEvent(level, 1.5f, target: 50, spawn: true);
            return level;
        }

        [Test]
        public void Sequence_Runs_Steps_In_Order_One_Per_Call()
        {
            var sim = TestUtil.Sim(SequenceLevel("stop"));
            int a = First(sim, 11), b = First(sim, 12);
            ToTime(sim, 0.3f);
            Assert.That(sim.IsHidden(a) || sim.IsHidden(b), Is.False, "chưa gọi");
            ToTime(sim, 0.8f);
            Assert.That(sim.IsHidden(a), Is.True, "lần 1: bước 1");
            Assert.That(sim.IsHidden(b), Is.False);
            ToTime(sim, 1.15f);
            Assert.That(sim.IsHidden(b), Is.True, "lần 2: bước 2");
        }

        [Test]
        public void Sequence_Stop_Mode_Does_Nothing_After_Last_Step()
        {
            var sim = TestUtil.Sim(SequenceLevel("stop"));
            ToTime(sim, 1.7f);
            Assert.That(sim.IsHidden(First(sim, 11)), Is.False);
            Assert.That(sim.IsHidden(First(sim, 12)), Is.False);
        }

        [Test]
        public void Sequence_Loop_Mode_Restarts_From_First_Step()
        {
            var sim = TestUtil.Sim(SequenceLevel("loop"));
            ToTime(sim, 1.7f);
            Assert.That(sim.IsHidden(First(sim, 11)), Is.True, "lần 3 quay lại bước 1");
            Assert.That(sim.IsHidden(First(sim, 12)), Is.False);
        }

        [Test]
        public void Sequence_Last_Mode_Repeats_Final_Step()
        {
            var sim = TestUtil.Sim(SequenceLevel("last"));
            ToTime(sim, 1.7f);
            Assert.That(sim.IsHidden(First(sim, 11)), Is.False);
            Assert.That(sim.IsHidden(First(sim, 12)), Is.True, "lần 3 lặp bước cuối");
        }

        [Test]
        public void Sequence_Cursor_And_Timer_Are_Restored_By_Checkpoint()
        {
            var sim = TestUtil.Sim(SequenceLevel("stop"));
            int a = First(sim, 11), b = First(sim, 12);
            ToTime(sim, 0.8f);
            Assert.That(sim.IsHidden(a), Is.True);
            var snap = sim.Capture();
            float timer = sim.TimerValue(1);
            ToTime(sim, 1.15f);
            Assert.That(sim.IsHidden(b), Is.True);

            sim.Restore(snap);
            Assert.That(sim.TimerValue(1), Is.EqualTo(timer));
            Assert.That(sim.IsHidden(a), Is.True);
            Assert.That(sim.IsHidden(b), Is.False, "bước 2 bị hoàn tác");
            ToTime(sim, 1.15f);
            Assert.That(sim.IsHidden(b), Is.True, "chạy lại: Time Event và vị trí trong dãy được phát lại đúng");
        }

        // ---- Advanced Random ----

        const int Rolls = 40;
        const float RunTo = 2f + Rolls * 2f + 2f;

        /// <summary>
        /// <paramref name="n"/> trigger Advanced Random cách nhau 2 block; mỗi cái chọn giữa group A (ẩn probe 200 + i) và group B (ẩn probe 400 + i).
        /// </summary>
        static LevelData RandomLevel(int n, float wa, float wb)
        {
            var level = TestUtil.Flat();
            for (int i = 0; i < n; i++)
            {
                Probe(level, 200 + i, 300f + i);
                Probe(level, 400 + i, 300f + i);
                SpawnToggle(level, ownGroup: 100 + i, target: 200 + i, on: false);
                SpawnToggle(level, ownGroup: 500 + i, target: 400 + i, on: false);
                level.Objects.Add(Obj(ObjectType.TriggerAdvancedRandom, 2f + i * 2f, 0f, null,
                    P(("g1", 100 + i), ("w1", wa), ("g2", 500 + i), ("w2", wb))));
            }
            return level;
        }

        static (bool a, bool b)[] Picks(GameSimulation sim, int n)
        {
            var r = new (bool, bool)[n];
            for (int i = 0; i < n; i++) r[i] = (sim.IsHidden(First(sim, 200 + i)), sim.IsHidden(First(sim, 400 + i)));
            return r;
        }

        [Test]
        public void AdvancedRandom_Zero_Weight_Group_Is_Never_Picked()
        {
            var onlyA = TestUtil.Sim(RandomLevel(Rolls, 1f, 0f));
            ToX(onlyA, RunTo);
            Assert.That(Picks(onlyA, Rolls).Count(p => p.a && !p.b), Is.EqualTo(Rolls));

            var onlyB = TestUtil.Sim(RandomLevel(Rolls, 0f, 5f));
            ToX(onlyB, RunTo);
            Assert.That(Picks(onlyB, Rolls).Count(p => p.b && !p.a), Is.EqualTo(Rolls));
        }

        [Test]
        public void AdvancedRandom_Equal_Weights_Pick_Exactly_One_And_Mix_Both()
        {
            var sim = TestUtil.Sim(RandomLevel(Rolls, 1f, 1f));
            ToX(sim, RunTo);
            var picks = Picks(sim, Rolls);
            Assert.That(picks.Count(p => p.a != p.b), Is.EqualTo(Rolls), "mỗi lần spawn đúng một group");
            Assert.That(picks.Count(p => p.a), Is.InRange(8, Rolls - 8));
        }

        [Test]
        public void AdvancedRandom_Heavier_Weight_Is_Picked_More_Often()
        {
            var sim = TestUtil.Sim(RandomLevel(Rolls, 9f, 1f));
            ToX(sim, RunTo);
            var picks = Picks(sim, Rolls);
            Assert.That(picks.Count(p => p.a), Is.GreaterThan(picks.Count(p => p.b) * 2));
        }

        [Test]
        public void AdvancedRandom_Is_Deterministic_And_Seed_Dependent()
        {
            var a = TestUtil.Sim(RandomLevel(Rolls, 1f, 1f));
            var b = TestUtil.Sim(RandomLevel(Rolls, 1f, 1f));
            var c = TestUtil.Sim(RandomLevel(Rolls, 1f, 1f));
            c.RandomSeed = 12345u;
            ToX(a, RunTo);
            ToX(b, RunTo);
            ToX(c, RunTo);
            Assert.That(Picks(b, Rolls), Is.EqualTo(Picks(a, Rolls)));
            Assert.That(Picks(c, Rolls), Is.Not.EqualTo(Picks(a, Rolls)));
        }

        [Test]
        public void AdvancedRandom_Replay_After_Checkpoint_Gives_Same_Outcome()
        {
            var sim = TestUtil.Sim(RandomLevel(Rolls, 1f, 1f));
            ToX(sim, 30f);
            var snap = sim.Capture();
            ToX(sim, RunTo);
            var first = Picks(sim, Rolls);
            sim.Restore(snap);
            ToX(sim, RunTo);
            Assert.That(Picks(sim, Rolls), Is.EqualTo(first));
        }

        // ---- Validator, serializer ----

        [Test]
        public void Validator_Warns_About_Orphan_TimeEvent_And_Empty_Group_Lists()
        {
            var level = TestUtil.Flat();
            Probe(level, 1);
            TimeEvent(level, 1f, target: 1, timer: 7);
            int orphan = level.Objects.Count - 1;
            Time(level, 5f, timer: 3);
            TimeEvent(level, 1f, target: 1, timer: 3);
            int okEvent = level.Objects.Count - 1;
            level.Objects.Add(Obj(ObjectType.TriggerSequence, 10f, 0f, null, P(("mode", "stop"))));
            int emptySeq = level.Objects.Count - 1;
            level.Objects.Add(Obj(ObjectType.TriggerAdvancedRandom, 11f, 0f, null, P(("g1", 77), ("w1", 1))));
            int badRandom = level.Objects.Count - 1;
            level.Objects.Add(Obj(ObjectType.TriggerSequence, 12f, 0f, null, P(("g1", 1), ("g2", 1))));
            int okSeq = level.Objects.Count - 1;
            var issues = LevelValidator.Check(level);
            Assert.That(issues.Any(i => i.ObjectIndex == orphan && i.Message.Contains("timer")), Is.True);
            Assert.That(issues.Any(i => i.ObjectIndex == okEvent), Is.False);
            Assert.That(issues.Any(i => i.ObjectIndex == emptySeq), Is.True);
            Assert.That(issues.Any(i => i.ObjectIndex == badRandom), Is.True);
            Assert.That(issues.Any(i => i.ObjectIndex == okSeq), Is.False);
        }

        [Test]
        public void Serializer_Round_Trips_Time_And_List_Params()
        {
            var level = TestUtil.Flat();
            Time(level, 1f, timer: 4, start: 1.5f, mult: 2f, stop: 9f);
            TimeEvent(level, 3f, target: 6, activate: false, spawn: true, timer: 4);
            level.Objects.Add(Obj(ObjectType.TriggerSequence, 2f, 0f, null, P(("g1", 3), ("g2", 4), ("mode", "loop"), ("delay", 0.5f))));
            level.Objects.Add(Obj(ObjectType.TriggerAdvancedRandom, 3f, 0f, null, P(("g1", 3), ("w1", 2.5f), ("g2", 4), ("w2", 1))));
            var back = LevelSerializer.FromJson(LevelSerializer.ToJson(level));
            var time = back.Objects.Single(o => o.Type == ObjectType.TriggerTime);
            Assert.That(time.GetFloat("timer", 0f), Is.EqualTo(4f));
            Assert.That(time.GetFloat("start", 0f), Is.EqualTo(1.5f));
            Assert.That(time.GetFloat("mult", 0f), Is.EqualTo(2f));
            Assert.That(time.GetFloat("stop", 0f), Is.EqualTo(9f));
            var ev = back.Objects.Single(o => o.Type == ObjectType.TriggerTimeEvent);
            Assert.That(ev.GetBool("activate", true), Is.False);
            Assert.That(ev.GetBool("spawn", false), Is.True);
            var seq = back.Objects.Single(o => o.Type == ObjectType.TriggerSequence);
            Assert.That(seq.GetString("mode", ""), Is.EqualTo("loop"));
            Assert.That(seq.GetFloat("g2", 0f), Is.EqualTo(4f));
            var rnd = back.Objects.Single(o => o.Type == ObjectType.TriggerAdvancedRandom);
            Assert.That(rnd.GetFloat("w1", 0f), Is.EqualTo(2.5f));
        }
    }
}
