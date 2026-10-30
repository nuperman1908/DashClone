using System.Collections.Generic;
using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>E15 (FDD_GDObjectEditor): trigger Stop, Touch, Collision, Collision Block và xu.</summary>
    public class TriggerLogicTests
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

        static int Index(GameSimulation sim, ObjectType type) => System.Array.FindIndex(sim.Level.Objects, o => o.Type == type);

        static int Count(GameSimulation sim, SimEventType type)
        {
            int n = 0;
            for (int e = 0; e < sim.Events.Count; e++) if (sim.Events[e].Type == type) n++;
            return n;
        }

        /// <summary>Chạy không bấm tới khi player qua <paramref name="x"/>, cộng số sự kiện <paramref name="type"/> đã phát.</summary>
        static int CountTo(GameSimulation sim, float x, SimEventType type)
        {
            int n = 0;
            for (int i = 0; i < 4000 && sim.Status == SimStatus.Running && sim.Players[0].X < x; i++)
            {
                sim.Step(TickInput.None);
                n += Count(sim, type);
                sim.Events.Clear();
            }
            return n;
        }

        /// <summary>Tường cao 3 ở x = 30 thuộc group 7 chặn đường.</summary>
        static LevelData Wall()
        {
            var level = TestUtil.Flat();
            for (int y = 0; y < 3; y++)
                level.Objects.Add(Obj(ObjectType.Block, 30.5f, y + 0.5f, new[] { 7 }));
            return level;
        }

        /// <summary>Khối trên cao thuộc group 1, chỉ để đọc trạng thái ẩn/hiện.</summary>
        static void Probe(LevelData level, int group = 1)
            => level.Objects.Add(Obj(ObjectType.Block, 40.5f, 6.5f, new[] { group }));

        // ---- Đăng ký ----

        [Test]
        public void Ids_Registry_And_Category()
        {
            Assert.That((int)ObjectType.Coin, Is.EqualTo(100));
            Assert.That((int)ObjectType.CoinUser, Is.EqualTo(101));
            Assert.That((int)ObjectType.CollisionBlock, Is.EqualTo(102));
            Assert.That((int)ObjectType.TriggerStop, Is.EqualTo(200));
            Assert.That((int)ObjectType.TriggerTouch, Is.EqualTo(204));
            Assert.That((int)ObjectType.TriggerCollision, Is.EqualTo(208));
            Assert.That(ObjectRegistry.CategoryOf(ObjectType.TriggerStop), Is.EqualTo(ObjectCategory.Script));
            Assert.That(ObjectRegistry.CategoryOf(ObjectType.TriggerTouch), Is.EqualTo(ObjectCategory.Script));
            Assert.That(ObjectRegistry.CategoryOf(ObjectType.TriggerCollision), Is.EqualTo(ObjectCategory.Script));
            Assert.That(ObjectRegistry.CategoryOf(ObjectType.CollisionBlock), Is.EqualTo(ObjectCategory.None));
            Assert.That(ObjectRegistry.HandlerOf(ObjectType.Coin), Is.Not.Null);
            Assert.That(ObjectRegistry.HandlerOf(ObjectType.CoinUser), Is.Not.Null);
            foreach (var t in new[] { ObjectType.Coin, ObjectType.CoinUser, ObjectType.CollisionBlock, ObjectType.TriggerStop, ObjectType.TriggerTouch, ObjectType.TriggerCollision })
                Assert.That(EditorPalette.All, Does.Contain(t));
            Assert.That(EditorPalette.Groups.Any(g => g.Name == "Xu"), Is.True);
        }

        // ---- Stop ----

        static LevelData MoveAndStop(bool withStop)
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.Block, 40.5f, 6.5f, new[] { 3 }));
            level.Objects.Add(Obj(ObjectType.TriggerMove, 1f, 0f, null, P(("target", 3), ("dx", 10), ("dy", 0), ("duration", 2f), ("easing", "linear"))));
            if (withStop) level.Objects.Add(Obj(ObjectType.TriggerStop, 10f, 0f, null, P(("target", 3))));
            return level;
        }

        [Test]
        public void Stop_Freezes_Move_At_Current_Offset()
        {
            var sim = TestUtil.Sim(MoveAndStop(true));
            int block = Index(sim, ObjectType.Block);
            ToX(sim, 12f);
            float frozen = sim.OffsetX(block);
            Assert.That(frozen, Is.GreaterThan(1f).And.LessThan(9f), "đã dịch một phần");
            TestUtil.Run(sim, TestUtil.Seconds(2.5f), TickInput.None);
            Assert.That(sim.OffsetX(block), Is.EqualTo(frozen), "Stop giữ nguyên vị trí");
        }

        [Test]
        public void Move_Without_Stop_Completes()
        {
            var sim = TestUtil.Sim(MoveAndStop(false));
            int block = Index(sim, ObjectType.Block);
            ToX(sim, 12f);
            TestUtil.Run(sim, TestUtil.Seconds(2.5f), TickInput.None);
            Assert.That(sim.OffsetX(block), Is.EqualTo(10f).Within(0.001f));
        }

        [Test]
        public void Stop_Only_Affects_Its_Target_Group()
        {
            var level = MoveAndStop(true);
            level.Objects.Add(Obj(ObjectType.Block, 44.5f, 6.5f, new[] { 4 }));
            level.Objects.Add(Obj(ObjectType.TriggerMove, 1f, 0f, null, P(("target", 4), ("dx", 10), ("dy", 0), ("duration", 2f), ("easing", "linear"))));
            var sim = TestUtil.Sim(level);
            int other = System.Array.FindIndex(sim.Level.Objects, o => o.Type == ObjectType.Block && o.TargetGroup == 0 && sim.Level.Objects[System.Array.IndexOf(sim.Level.Objects, o)].X > 44f);
            ToX(sim, 12f);
            TestUtil.Run(sim, TestUtil.Seconds(2.5f), TickInput.None);
            Assert.That(sim.OffsetX(other), Is.EqualTo(10f).Within(0.001f), "group 4 không bị Stop của group 3");
        }

        // ---- Touch ----

        [Test]
        public void Touch_Toggle_Hides_Group_Only_When_Pressed()
        {
            var level = Wall();
            level.Objects.Add(Obj(ObjectType.TriggerTouch, 5f, 0f, null, P(("target", 7), ("on", false))));

            var idle = TestUtil.Sim(level);
            TestUtil.Run(idle, TestUtil.Seconds(3.5f), TickInput.None);
            Assert.That(idle.Status, Is.EqualTo(SimStatus.Dead), "không bấm: tường vẫn chặn");

            var sim = TestUtil.Sim(level);
            int wall = Index(sim, ObjectType.Block);
            sim.Step(TickInput.Press);
            Assert.That(sim.IsHidden(wall), Is.True);
            Assert.That(Count(sim, SimEventType.Script), Is.EqualTo(1));
            TestUtil.Run(sim, TestUtil.Seconds(3f), TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running), "tường đã tắt: chạy qua an toàn");
        }

        [Test]
        public void Touch_Ignores_Press_When_Trigger_Out_Of_View()
        {
            var level = Wall();
            level.Objects.Add(Obj(ObjectType.TriggerTouch, 20f, 0f, null, P(("target", 7), ("on", false))));
            var sim = TestUtil.Sim(level);
            int wall = Index(sim, ObjectType.Block);
            sim.Step(TickInput.Press);
            Assert.That(sim.IsHidden(wall), Is.False, "trigger ở xa hơn tầm nhìn phía trước");
            ToX(sim, 8f);
            sim.Step(TickInput.Press);
            Assert.That(sim.IsHidden(wall), Is.True, "tới gần thì bấm có tác dụng");
        }

        [Test]
        public void Touch_Spawn_Mode_Fires_Spawn_Only_Group_After_Delay()
        {
            var level = TestUtil.Flat();
            Probe(level);
            level.Objects.Add(Obj(ObjectType.TriggerTouch, 5f, 0f, null, P(("target", 5), ("mode", "spawn"), ("delay", 0.5))));
            level.Objects.Add(Obj(ObjectType.TriggerToggle, 4000f, 0f, new[] { 5 }, P(("target", 1), ("on", false), ("spawnOnly", true))));
            var sim = TestUtil.Sim(level);
            int block = Index(sim, ObjectType.Block);
            Assert.That(sim.Level.Objects.Any(o => o.Type == ObjectType.TriggerTouch && o.SpawnMode), Is.True);

            sim.Step(TickInput.Press);
            TestUtil.Run(sim, TestUtil.Seconds(0.4f), TickInput.None);
            Assert.That(sim.IsHidden(block), Is.False, "chưa hết trễ 0.5 s");
            TestUtil.Run(sim, TestUtil.Seconds(0.2f), TickInput.None);
            Assert.That(sim.IsHidden(block), Is.True);
        }

        [Test]
        public void Touch_HoldMode_Reverts_On_Release()
        {
            var level = TestUtil.Flat();
            Probe(level);
            level.Objects.Add(Obj(ObjectType.TriggerTouch, 5f, 0f, null, P(("target", 1), ("on", false), ("holdMode", true))));
            var sim = TestUtil.Sim(level);
            int block = Index(sim, ObjectType.Block);
            sim.Step(TickInput.Press);
            Assert.That(sim.IsHidden(block), Is.True);
            sim.Step(TickInput.Hold);
            Assert.That(sim.IsHidden(block), Is.True, "đang giữ");
            sim.Step(TickInput.None);
            Assert.That(sim.IsHidden(block), Is.False, "thả nút: đặt ngược lại");
        }

        [Test]
        public void Touch_Without_HoldMode_Keeps_State_On_Release()
        {
            var level = TestUtil.Flat();
            Probe(level);
            level.Objects.Add(Obj(ObjectType.TriggerTouch, 5f, 0f, null, P(("target", 1), ("on", false))));
            var sim = TestUtil.Sim(level);
            int block = Index(sim, ObjectType.Block);
            sim.Step(TickInput.Press);
            sim.Step(TickInput.None);
            Assert.That(sim.IsHidden(block), Is.True);
        }

        [Test]
        public void Touch_DualMode_Needs_Dual()
        {
            var level = TestUtil.Flat();
            Probe(level);
            level.Objects.Add(Obj(ObjectType.TriggerTouch, 12f, 0f, null, P(("target", 1), ("on", false), ("dualMode", true))));
            level.Add(ObjectType.PortalDualOn, 8.5f, 1.5f);
            var sim = TestUtil.Sim(level);
            int block = Index(sim, ObjectType.Block);
            sim.Step(TickInput.Press);
            Assert.That(sim.IsHidden(block), Is.False, "chưa dual: bỏ qua");
            ToX(sim, 11f);
            Assert.That(sim.Dual, Is.True);
            sim.Step(TickInput.Press);
            Assert.That(sim.IsHidden(block), Is.True);
        }

        [Test]
        public void Touch_Restore_Keeps_Held_State()
        {
            var level = TestUtil.Flat();
            Probe(level);
            level.Objects.Add(Obj(ObjectType.TriggerTouch, 5f, 0f, null, P(("target", 1), ("on", false), ("holdMode", true))));
            var sim = TestUtil.Sim(level);
            int block = Index(sim, ObjectType.Block);
            sim.Step(TickInput.Press);
            sim.Step(TickInput.Hold);
            var snap = sim.Capture();
            sim.Step(TickInput.None);
            Assert.That(sim.IsHidden(block), Is.False);
            sim.Restore(snap);
            Assert.That(sim.IsHidden(block), Is.True);
            sim.Step(TickInput.None);
            Assert.That(sim.IsHidden(block), Is.False, "thả nút sau khi khôi phục vẫn đảo lại");
        }

        // ---- Collision ----

        static LevelData PlayerHitsBlock(Dictionary<string, object> trigger)
        {
            var level = TestUtil.Flat();
            Probe(level);
            level.Objects.Add(Obj(ObjectType.CollisionBlock, 10.5f, 0.5f, null, P(("blockId", 1))));
            level.Objects.Add(Obj(ObjectType.TriggerCollision, 0f, 0f, null, trigger));
            return level;
        }

        [Test]
        public void Collision_Player_Enter_Fires_Once_And_Does_Not_Kill()
        {
            var sim = TestUtil.Sim(PlayerHitsBlock(P(("blockA", 0), ("blockB", 1), ("target", 1), ("on", false))));
            int probe = Index(sim, ObjectType.Block);
            ToX(sim, 8f);
            Assert.That(sim.IsHidden(probe), Is.False, "chưa chạm");
            int fired = CountTo(sim, 14f, SimEventType.Script);
            Assert.That(fired, Is.EqualTo(1), "chỉ kích hoạt lúc bắt đầu chạm");
            Assert.That(sim.IsHidden(probe), Is.True);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running), "Collision Block không gây chết");
        }

        [Test]
        public void Collision_OnExit_Fires_When_Leaving()
        {
            var sim = TestUtil.Sim(PlayerHitsBlock(P(("blockA", 0), ("blockB", 1), ("target", 1), ("on", false), ("onExit", true))));
            int probe = Index(sim, ObjectType.Block);
            ToX(sim, 10.5f);
            Assert.That(sim.IsHidden(probe), Is.False, "đang ở trong khối");
            ToX(sim, 13f);
            Assert.That(sim.IsHidden(probe), Is.True, "đã ra khỏi khối");
        }

        [Test]
        public void Collision_Spawn_Mode_Queues_Spawn()
        {
            var level = PlayerHitsBlock(P(("blockA", 0), ("blockB", 1), ("target", 5), ("mode", "spawn"), ("delay", 0.25)));
            level.Objects.Add(Obj(ObjectType.TriggerToggle, 4000f, 0f, new[] { 5 }, P(("target", 1), ("on", false), ("spawnOnly", true))));
            var sim = TestUtil.Sim(level);
            int probe = Index(sim, ObjectType.Block);
            ToX(sim, 14f);
            Assert.That(sim.IsHidden(probe), Is.True);
        }

        [Test]
        public void Collision_Block_Versus_Block()
        {
            var level = TestUtil.Flat();
            Probe(level);
            level.Objects.Add(Obj(ObjectType.CollisionBlock, 20.5f, 5.5f, null, P(("blockId", 1))));
            level.Objects.Add(Obj(ObjectType.CollisionBlock, 20.9f, 5.5f, null, P(("blockId", 2))));
            level.Objects.Add(Obj(ObjectType.TriggerCollision, 0f, 0f, null, P(("blockA", 1), ("blockB", 2), ("target", 1), ("on", false))));
            var sim = TestUtil.Sim(level);
            int probe = Index(sim, ObjectType.Block);
            sim.Step(TickInput.None);
            Assert.That(sim.IsHidden(probe), Is.True);
        }

        [Test]
        public void Collision_Separate_Blocks_Do_Not_Fire()
        {
            var level = TestUtil.Flat();
            Probe(level);
            level.Objects.Add(Obj(ObjectType.CollisionBlock, 20.5f, 5.5f, null, P(("blockId", 1))));
            level.Objects.Add(Obj(ObjectType.CollisionBlock, 25.5f, 5.5f, null, P(("blockId", 2))));
            level.Objects.Add(Obj(ObjectType.TriggerCollision, 0f, 0f, null, P(("blockA", 1), ("blockB", 2), ("target", 1), ("on", false))));
            var sim = TestUtil.Sim(level);
            int probe = Index(sim, ObjectType.Block);
            TestUtil.Run(sim, TestUtil.Seconds(1f), TickInput.None);
            Assert.That(sim.IsHidden(probe), Is.False);
        }

        [Test]
        public void Collision_Hidden_Block_Does_Not_Count()
        {
            var level = TestUtil.Flat();
            Probe(level);
            level.Objects.Add(Obj(ObjectType.CollisionBlock, 20.5f, 5.5f, null, P(("blockId", 1))));
            level.Objects.Add(Obj(ObjectType.CollisionBlock, 20.9f, 5.5f, null, P(("blockId", 2), ("hidden", true))));
            level.Objects.Add(Obj(ObjectType.TriggerCollision, 0f, 0f, null, P(("blockA", 1), ("blockB", 2), ("target", 1), ("on", false))));
            var sim = TestUtil.Sim(level);
            int probe = Index(sim, ObjectType.Block);
            sim.Step(TickInput.None);
            Assert.That(sim.IsHidden(probe), Is.False);
        }

        [Test]
        public void Collision_Same_Id_Never_Fires()
        {
            var level = PlayerHitsBlock(P(("blockA", 1), ("blockB", 1), ("target", 1), ("on", false)));
            var sim = TestUtil.Sim(level);
            int probe = Index(sim, ObjectType.Block);
            ToX(sim, 14f);
            Assert.That(sim.IsHidden(probe), Is.False);
        }

        [Test]
        public void Collision_Restore_Keeps_Inside_State()
        {
            var sim = TestUtil.Sim(PlayerHitsBlock(P(("blockA", 0), ("blockB", 1), ("target", 1), ("on", false))));
            int probe = Index(sim, ObjectType.Block);
            ToX(sim, 10.5f);
            Assert.That(sim.IsHidden(probe), Is.True);
            var snap = sim.Capture();
            ToX(sim, 14f);
            sim.Restore(snap);
            Assert.That(sim.IsHidden(probe), Is.True);
            Assert.That(CountTo(sim, 11f, SimEventType.Script), Is.EqualTo(0), "vẫn đang ở trong: không kích hoạt lại");
        }

        // ---- Xu ----

        static LevelData CoinLevel()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.Coin, 6.5f, 0.5f));
            level.Objects.Add(Obj(ObjectType.CoinUser, 12.5f, 0.5f));
            level.Objects.Add(Obj(ObjectType.Coin, 20.5f, 8.5f));
            return level;
        }

        [Test]
        public void Coins_Are_Collected_On_Touch()
        {
            var sim = TestUtil.Sim(CoinLevel());
            Assert.That(sim.Level.Coins.Length, Is.EqualTo(3));
            Assert.That(sim.CoinsCollected, Is.EqualTo(0));
            int events = CountTo(sim, 14f, SimEventType.Coin);
            Assert.That(events, Is.EqualTo(2));
            Assert.That(sim.CoinsCollected, Is.EqualTo(2));
            Assert.That(sim.SecretCoinsCollected, Is.EqualTo(1), "xu người dùng không tính vào xu bí mật");
            var unreachable = sim.Level.Coins.Single(c => sim.Level.Objects[c].Y > 8f);
            Assert.That(sim.IsCollected(unreachable), Is.False);
        }

        [Test]
        public void Coin_Is_Collected_Only_Once()
        {
            var sim = TestUtil.Sim(CoinLevel());
            Assert.That(CountTo(sim, 14f, SimEventType.Coin), Is.EqualTo(2));
            Assert.That(sim.CoinsCollected, Is.EqualTo(2));
        }

        [Test]
        public void Coins_Are_Restored_From_Checkpoint()
        {
            var sim = TestUtil.Sim(CoinLevel());
            ToX(sim, 8f);
            var snap = sim.Capture();
            Assert.That(sim.CoinsCollected, Is.EqualTo(1));
            ToX(sim, 14f);
            Assert.That(sim.CoinsCollected, Is.EqualTo(2));
            sim.Restore(snap);
            Assert.That(sim.CoinsCollected, Is.EqualTo(1), "xu nhặt sau checkpoint bị trả lại");
            ToX(sim, 14f);
            Assert.That(sim.CoinsCollected, Is.EqualTo(2));
        }

        [Test]
        public void Coin_Has_No_NoTouch_Param()
        {
            Assert.That(ParamSchema.SupportsNoTouch(ObjectType.Coin), Is.False);
            Assert.That(ParamSchema.SupportsNoTouch(ObjectType.CoinUser), Is.False);
        }

        // ---- Schema, validator, lưu ----

        [Test]
        public void Schema_Has_Expected_Params()
        {
            Assert.That(ParamSchema.For(ObjectType.TriggerStop).Select(d => d.Key), Is.EquivalentTo(new[] { "target", "mode", "touch" }));
            var touch = ParamSchema.For(ObjectType.TriggerTouch).Select(d => d.Key).ToList();
            Assert.That(touch, Is.SupersetOf(new[] { "target", "mode", "on", "delay", "holdMode", "dualMode" }));
            var col = ParamSchema.For(ObjectType.TriggerCollision).Select(d => d.Key).ToList();
            Assert.That(col, Is.SupersetOf(new[] { "blockA", "blockB", "target", "mode", "on", "delay", "onExit" }));
            Assert.That(ParamSchema.For(ObjectType.CollisionBlock).Select(d => d.Key), Does.Contain("blockId"));
            Assert.That(ParamSchema.Find(ObjectType.TriggerCollision, "blockA").Default, Is.EqualTo(1.0));
            Assert.That(ParamSchema.Find(ObjectType.TriggerTouch, "on").Default, Is.EqualTo(true));
            Assert.That(ParamSchema.Help(ObjectType.TriggerStop), Is.Not.Empty);
        }

        [Test]
        public void Validator_Targets_Include_Stop_Touch_Collision()
        {
            foreach (var t in new[] { ObjectType.TriggerStop, ObjectType.TriggerTouch, ObjectType.TriggerCollision })
            {
                Assert.That(EditorQueries.TargetsGroup(t), Is.True);
                var level = TestUtil.Flat();
                level.Objects.Add(Obj(t, 5f, 0f, null, P(("blockA", 0), ("blockB", 1))));
                int idx = level.Objects.Count - 1;
                Assert.That(LevelValidator.Check(level).Any(i => i.ObjectIndex == idx && i.Message.Contains("target")), Is.True, t.ToString());
            }
        }

        [Test]
        public void Validator_Warns_On_Collision_Without_Matching_Block()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.Block, 5.5f, 5.5f, new[] { 1 }));
            level.Objects.Add(Obj(ObjectType.TriggerCollision, 0f, 0f, null, P(("blockA", 0), ("blockB", 3), ("target", 1))));
            int idx = level.Objects.Count - 1;
            var warn = LevelValidator.Check(level).Where(i => i.ObjectIndex == idx).ToList();
            Assert.That(warn.Any(i => i.Severity == IssueSeverity.Warning && i.Message.Contains("blockB")), Is.True);
            Assert.That(warn.Any(i => i.Message.Contains("blockA")), Is.False, "0 = người chơi, hợp lệ");

            level.Objects.Add(Obj(ObjectType.CollisionBlock, 10.5f, 0.5f, null, P(("blockId", 3))));
            Assert.That(LevelValidator.Check(level).Any(i => i.ObjectIndex == idx), Is.False);
        }

        [Test]
        public void Validator_Warns_On_Same_Block_Ids_And_Too_Many_Secret_Coins()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.Block, 5.5f, 5.5f, new[] { 1 }));
            level.Objects.Add(Obj(ObjectType.CollisionBlock, 10.5f, 0.5f, null, P(("blockId", 2))));
            level.Objects.Add(Obj(ObjectType.TriggerCollision, 0f, 0f, null, P(("blockA", 2), ("blockB", 2), ("target", 1))));
            Assert.That(LevelValidator.Check(level).Any(i => i.Message.Contains("blockA = blockB")), Is.True);

            for (int k = 0; k < LevelValidator.MaxSecretCoins; k++) level.Objects.Add(Obj(ObjectType.Coin, 12.5f + k * 2, 0.5f));
            Assert.That(LevelValidator.Check(level).Any(i => i.Message.Contains("xu bí mật")), Is.False);
            level.Objects.Add(Obj(ObjectType.Coin, 30.5f, 0.5f));
            Assert.That(LevelValidator.Check(level).Any(i => i.Message.Contains("xu bí mật")), Is.True);
        }

        [Test]
        public void Serializer_RoundTrip_Keeps_Params()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(Obj(ObjectType.TriggerCollision, 0f, 0f, null, P(("blockA", 4), ("blockB", 0), ("target", 6), ("onExit", true), ("mode", "spawn"), ("delay", 0.25))));
            level.Objects.Add(Obj(ObjectType.TriggerTouch, 5f, 0f, null, P(("target", 2), ("holdMode", true), ("dualMode", true))));
            level.Objects.Add(Obj(ObjectType.CollisionBlock, 7.5f, 0.5f, null, P(("blockId", 4))));
            level.Objects.Add(Obj(ObjectType.TriggerStop, 9f, 0f, null, P(("target", 2))));
            level.Objects.Add(Obj(ObjectType.Coin, 11.5f, 0.5f));
            level.Objects.Add(Obj(ObjectType.CoinUser, 13.5f, 0.5f));
            var back = LevelSerializer.FromJson(LevelSerializer.ToJson(level));

            var col = back.Objects.Single(o => o.Type == ObjectType.TriggerCollision);
            Assert.That(col.GetFloat("blockA", 0f), Is.EqualTo(4f));
            Assert.That(col.GetString("mode", "toggle"), Is.EqualTo("spawn"));
            Assert.That(col.GetFloat("delay", 0f), Is.EqualTo(0.25f));
            Assert.That(col.HasParam("onExit"), Is.True);
            var touch = back.Objects.Single(o => o.Type == ObjectType.TriggerTouch);
            Assert.That(touch.GetFloat("target", 0f), Is.EqualTo(2f));
            Assert.That(back.Objects.Single(o => o.Type == ObjectType.CollisionBlock).GetFloat("blockId", 0f), Is.EqualTo(4f));
            Assert.That(back.Objects.Any(o => o.Type == ObjectType.TriggerStop), Is.True);
            Assert.That(back.Objects.Any(o => o.Type == ObjectType.Coin), Is.True);
            Assert.That(back.Objects.Any(o => o.Type == ObjectType.CoinUser), Is.True);
        }

        [Test]
        public void Run_Is_Deterministic()
        {
            var level = PlayerHitsBlock(P(("blockA", 0), ("blockB", 1), ("target", 1), ("on", false)));
            level.Objects.Add(Obj(ObjectType.Coin, 6.5f, 0.5f));
            level.Objects.Add(Obj(ObjectType.TriggerTouch, 5f, 0f, null, P(("target", 1), ("on", true))));
            var a = TestUtil.Sim(level);
            var b = TestUtil.Sim(level);
            for (int t = 1; t <= TestUtil.Seconds(2f); t++)
            {
                var input = t % 50 == 1 ? TickInput.Press : t % 50 < 10 ? TickInput.Hold : TickInput.None;
                a.Step(input);
                b.Step(input);
                a.Events.Clear();
                b.Events.Clear();
            }
            Assert.That(a.Players[0].X, Is.EqualTo(b.Players[0].X));
            Assert.That(a.Players[0].Y, Is.EqualTo(b.Players[0].Y));
            Assert.That(a.CoinsCollected, Is.EqualTo(b.CoinsCollected));
            for (int i = 0; i < a.Level.Objects.Length; i++)
                Assert.That(a.IsHidden(i), Is.EqualTo(b.IsHidden(i)));
        }
    }
}
