using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>
    /// Trigger bổ sung cho khớp Geometry Dash: touch-activated, Move khóa theo người chơi, Camera Offset/Static,
    /// Hide/Trail/Reverse/Teleport/End; kèm ánh xạ importer của chúng.
    /// </summary>
    public class GdTriggerParityTests
    {
        const string Header = "kS38,1_10_2_20_3_30_6_1000|1_40_2_50_3_60_6_1001|,kA2,0,kA3,0,kA4,0,kA11,0";

        static string Encode(string raw)
        {
            var ms = new MemoryStream();
            using (var gz = new GZipStream(ms, CompressionMode.Compress, true))
            {
                var b = Encoding.UTF8.GetBytes(raw);
                gz.Write(b, 0, b.Length);
            }
            return Convert.ToBase64String(ms.ToArray()).Replace('+', '-').Replace('/', '_');
        }

        static LevelData Import(string objects, out GdImportReport report)
            => GdImporter.ImportGmd("<?xml version=\"1.0\"?><plist><d><k>kCEK</k><i>4</i><k>k2</k><s>T</s><k>k4</k><s>" +
                                    Encode(Header + ";" + objects) + "</s></d></plist>", out report);

        static LevelObject One(LevelData l, ObjectType t) => l.Objects.Single(o => o.Type == t);

        static Dictionary<string, object> P(params (string k, object v)[] kv)
        {
            var d = new Dictionary<string, object>();
            foreach (var (k, v) in kv) d[k] = v is int i ? (double)i : v is float f ? (double)f : v;
            return d;
        }

        static void Trigger(LevelData level, ObjectType type, float x, float y, params (string k, object v)[] p)
            => level.Objects.Add(new LevelObject(type, x, y) { GroupIds = new int[0], Params = P(p) });

        static void ToX(GameSimulation sim, float x)
        {
            for (int i = 0; i < 4000 && sim.Status == SimStatus.Running && sim.Players[0].X < x; i++)
                sim.Step(TickInput.None);
        }

        // ---- Đăng ký ----

        [Test]
        public void New_Triggers_Are_Script_Category_And_In_Palette()
        {
            foreach (var t in new[]
            {
                ObjectType.TriggerCameraOffset, ObjectType.TriggerCameraStatic, ObjectType.TriggerCameraFollow,
                ObjectType.TriggerEnd, ObjectType.TriggerPlayerVisible, ObjectType.TriggerPlayerTrail,
                ObjectType.TriggerReverse, ObjectType.TriggerTeleport,
            })
            {
                Assert.That(ObjectRegistry.CategoryOf(t), Is.EqualTo(ObjectCategory.Script), t.ToString());
                Assert.That(EditorPalette.All, Does.Contain(t), t.ToString());
            }
        }

        // ---- Importer ----

        [Test]
        public void Import_Camera_Zoom_Keeps_Y_Offset_Untouched()
        {
            var l = Import("1,1913,2,45,3,15,371,2,10,1;", out _);
            var cam = One(l, ObjectType.TriggerCamera);
            Assert.That(cam.GetFloat("zoom", 0f), Is.EqualTo(0.5f).Within(1e-5));
            Assert.That(cam.HasParam("offsetY"), Is.False, "Zoom không còn ép lệch Y về 0");
        }

        [Test]
        public void Import_Camera_Offset_And_Static_And_Follow()
        {
            var l = Import("1,1916,2,45,3,15,28,60,29,-30,10,2;1,1914,2,75,3,15,71,5,101,1;1,1914,2,105,3,15,110,1;", out _);
            var off = One(l, ObjectType.TriggerCameraOffset);
            Assert.That(off.GetFloat("offsetX", 0f), Is.EqualTo(2f).Within(1e-5));
            Assert.That(off.GetFloat("offsetY", 0f), Is.EqualTo(-1f).Within(1e-5));
            Assert.That(off.GetFloat("duration", 0f), Is.EqualTo(2f).Within(1e-5));
            var st = One(l, ObjectType.TriggerCameraStatic);
            Assert.That(st.GetFloat("target", 0f), Is.EqualTo(5f));
            Assert.That(st.GetBool("xOnly", false), Is.True);
            Assert.That(st.GetBool("yOnly", false), Is.False);
            Assert.That(l.Objects.Any(o => o.Type == ObjectType.TriggerCameraFollow), Is.True);
        }

        [Test]
        public void Import_Touch_Activated_Keeps_Y_And_Spawn_Only_Wins()
        {
            var l = Import("1,1,2,300,3,15,57,4;1,1049,2,150,3,6,51,4,56,1,11,1;1,1049,2,180,3,6,51,4,56,1,11,1,62,1;", out var r);
            var toggles = l.Objects.Where(o => o.Type == ObjectType.TriggerToggle).OrderBy(o => o.X).ToList();
            Assert.That(toggles[0].GetBool("touch", false), Is.True);
            Assert.That(toggles[0].Y, Is.EqualTo(0.2f).Within(1e-5), "trigger chạm giữ nguyên y, không bị nâng lên 0.5");
            Assert.That(toggles[1].GetBool("touch", false), Is.False, "spawnOnly thắng touch");
            Assert.That(toggles[1].GetBool("spawnOnly", false), Is.True);
            Assert.That(r.Approximated.Keys, Has.None.Contains("touch"));
        }

        [Test]
        public void Import_Move_Lock_Flags()
        {
            var l = Import("1,1,2,300,3,15,57,4;1,901,2,45,3,15,51,4,28,0,58,1,59,1,10,2;", out _);
            var m = One(l, ObjectType.TriggerMove);
            Assert.That(m.GetBool("lockX", false), Is.True);
            Assert.That(m.GetBool("lockY", false), Is.True);
        }

        [Test]
        public void Import_Pulse_Group_Mode()
        {
            var l = Import("1,1,2,300,3,15,57,4;1,1006,2,45,3,15,51,4,52,1,45,0.1,46,0.2,47,0.3;", out var r);
            var p = One(l, ObjectType.TriggerPulse);
            Assert.That(p.GetFloat("group", 0f), Is.EqualTo(4f));
            Assert.That(p.HasParam("channel"), Is.False);
            Assert.That(r.Skipped.Keys, Has.None.Contains("Pulse"));
        }

        [Test]
        public void Import_Player_State_Triggers()
        {
            var l = Import(
                "1,1,2,300,3,15,57,5;" +
                "1,3600,2,45,3,15;1,1612,2,75,3,15;1,1613,2,105,3,15;1,32,2,135,3,15;1,33,2,165,3,15;" +
                "1,1917,2,195,3,15;1,3022,2,225,3,15,51,5;", out var r);
            Assert.That(l.Objects.Any(o => o.Type == ObjectType.TriggerEnd), Is.True);
            var vis = l.Objects.Where(o => o.Type == ObjectType.TriggerPlayerVisible).OrderBy(o => o.X).ToList();
            Assert.That(vis.Select(o => o.GetBool("on", true)), Is.EqualTo(new[] { false, true }), "1612 ẩn, 1613 hiện");
            var trail = l.Objects.Where(o => o.Type == ObjectType.TriggerPlayerTrail).OrderBy(o => o.X).ToList();
            Assert.That(trail.Select(o => o.GetBool("on", false)), Is.EqualTo(new[] { true, false }), "32 bật, 33 tắt");
            Assert.That(l.Objects.Any(o => o.Type == ObjectType.TriggerReverse), Is.True);
            Assert.That(One(l, ObjectType.TriggerTeleport).GetFloat("target", 0f), Is.EqualTo(5f));
            Assert.That(r.Approximated.Keys, Has.Some.Contains("Teleport"));
            Assert.That(r.Skipped.Keys, Has.None.Contains("Hide Player"));
            Assert.That(r.Skipped.Keys, Has.None.Contains("Trail"));
            Assert.That(r.Skipped.Keys, Has.None.Contains("Reverse"));
            Assert.That(r.Skipped.Keys, Has.None.Contains("End"));
        }

        // ---- Mô phỏng ----

        [Test]
        public void Touch_Activated_Fires_Only_When_Player_Touches_Box()
        {
            var hit = TestUtil.Flat();
            Trigger(hit, ObjectType.TriggerEnd, 20f, 0.5f, ("touch", true));
            var simHit = TestUtil.Sim(hit);
            ToX(simHit, 30f);
            Assert.That(simHit.Status, Is.EqualTo(SimStatus.Completed), "chạm hộp trigger thì nổ");

            var miss = TestUtil.Flat();
            Trigger(miss, ObjectType.TriggerEnd, 20f, 8f, ("touch", true));
            var simMiss = TestUtil.Sim(miss);
            ToX(simMiss, 30f);
            Assert.That(simMiss.Status, Is.EqualTo(SimStatus.Running), "trigger touch ở trên cao không nổ khi người chơi đi dưới");

            var pos = TestUtil.Flat();
            Trigger(pos, ObjectType.TriggerEnd, 20f, 8f);
            var simPos = TestUtil.Sim(pos);
            ToX(simPos, 30f);
            Assert.That(simPos.Status, Is.EqualTo(SimStatus.Completed), "không touch thì nổ theo x, bất kể độ cao");
        }

        [Test]
        public void End_Trigger_Completes_Level_After_Delay()
        {
            var level = TestUtil.Flat();
            Trigger(level, ObjectType.TriggerEnd, 5f, 0.5f, ("delay", 1f));
            var sim = TestUtil.Sim(level);
            ToX(sim, 6f);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Running), "còn đang trễ");
            for (int i = 0; i < TestUtil.Seconds(1f) + 2 && sim.Status == SimStatus.Running; i++)
                sim.Step(TickInput.None);
            Assert.That(sim.Status, Is.EqualTo(SimStatus.Completed));
        }

        [Test]
        public void Reverse_Trigger_Flips_Direction()
        {
            var level = TestUtil.Flat();
            Trigger(level, ObjectType.TriggerReverse, 5f, 0.5f);
            var sim = TestUtil.Sim(level);
            Assert.That(sim.Direction, Is.EqualTo(1));
            ToX(sim, 7f);
            Assert.That(sim.Direction, Is.EqualTo(-1));
        }

        [Test]
        public void Hide_And_Trail_Triggers_Set_Flags_And_Restore()
        {
            var level = TestUtil.Flat();
            Trigger(level, ObjectType.TriggerPlayerVisible, 5f, 0.5f, ("on", false));
            Trigger(level, ObjectType.TriggerPlayerTrail, 5f, 0.5f, ("on", true));
            Trigger(level, ObjectType.TriggerPlayerVisible, 15f, 0.5f, ("on", true));
            Trigger(level, ObjectType.TriggerPlayerTrail, 15f, 0.5f, ("on", false));
            var sim = TestUtil.Sim(level);
            Assert.That(sim.IconHidden, Is.False);
            Assert.That(sim.TrailMode, Is.EqualTo(0));
            ToX(sim, 8f);
            Assert.That(sim.IconHidden, Is.True);
            Assert.That(sim.TrailMode, Is.EqualTo(1));
            var snap = sim.Capture();
            ToX(sim, 18f);
            Assert.That(sim.IconHidden, Is.False);
            Assert.That(sim.TrailMode, Is.EqualTo(2));
            sim.Restore(snap);
            Assert.That(sim.IconHidden, Is.True, "snapshot khôi phục trạng thái ẩn icon");
            Assert.That(sim.TrailMode, Is.EqualTo(1));
            ToX(sim, 18f);
            Assert.That(sim.IconHidden, Is.False, "chạy lại sau khi khôi phục vẫn kích hoạt trigger sau");
        }

        [Test]
        public void Teleport_Trigger_Moves_Player_Y_To_Target_Group()
        {
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.Block, 40.5f, 4.5f) { GroupIds = new[] { 5 } });
            Trigger(level, ObjectType.TriggerTeleport, 5f, 0.5f, ("target", 5));
            var sim = TestUtil.Sim(level);
            ToX(sim, 6f);
            Assert.That(sim.Players[0].Y, Is.GreaterThan(3f), "icon được dịch lên cao độ của group đích");
        }

        [Test]
        public void Move_Locked_To_Player_Follows_Player_X()
        {
            LevelData Make(bool locked)
            {
                var level = TestUtil.Flat();
                level.Objects.Add(new LevelObject(ObjectType.Block, 40.5f, 6.5f) { GroupIds = new[] { 3 } });
                Trigger(level, ObjectType.TriggerMove, 1f, 0.5f, ("target", 3), ("dx", 0f), ("dy", 0f), ("duration", 2f),
                    ("lockX", locked), ("easing", "linear"));
                return level;
            }

            var free = TestUtil.Sim(Make(false));
            var locked = TestUtil.Sim(Make(true));
            int b = Array.FindIndex(locked.Level.Objects, o => o.Type == ObjectType.Block);
            ToX(free, 12f);
            ToX(locked, 12f);
            Assert.That(free.ShapeOf(b).CenterX, Is.EqualTo(40.5f).Within(1e-4));
            Assert.That(locked.ShapeOf(b).CenterX, Is.GreaterThan(45f), "group đi theo độ dời X của người chơi");
        }

        // ---- Move tới group đích ----

        GameSimulation MoveToTargetSim(string axis, out int a)
        {
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.Block, 40.5f, 6.5f) { GroupIds = new[] { 3 } });
            level.Objects.Add(new LevelObject(ObjectType.Block, 50.5f, 9.5f) { GroupIds = new[] { 7 } });
            Trigger(level, ObjectType.TriggerMove, 1f, 0.5f, ("target", 3), ("dest", 7), ("destAxis", axis),
                ("duration", 0.5f), ("easing", "linear"));
            var sim = TestUtil.Sim(level);
            a = Array.FindIndex(sim.Level.Objects, o => o.Type == ObjectType.Block && o.X < 45f);
            ToX(sim, 12f);
            return sim;
        }

        [Test]
        public void Move_To_Target_Moves_Group_Onto_Dest_Position()
        {
            var sim = MoveToTargetSim("both", out int a);
            Assert.That(sim.ShapeOf(a).CenterX, Is.EqualTo(50.5f).Within(1e-3));
            Assert.That(sim.ShapeOf(a).CenterY, Is.EqualTo(9.5f).Within(1e-3));
        }

        [Test]
        public void Move_To_Target_Respects_Axis_Mask()
        {
            var sim = MoveToTargetSim("x", out int a);
            Assert.That(sim.ShapeOf(a).CenterX, Is.EqualTo(50.5f).Within(1e-3));
            Assert.That(sim.ShapeOf(a).CenterY, Is.EqualTo(6.5f).Within(1e-3), "chỉ trục X");
            sim = MoveToTargetSim("y", out a);
            Assert.That(sim.ShapeOf(a).CenterX, Is.EqualTo(40.5f).Within(1e-3), "chỉ trục Y");
            Assert.That(sim.ShapeOf(a).CenterY, Is.EqualTo(9.5f).Within(1e-3));
        }

        [Test]
        public void Import_Move_To_Target_Maps_Dest_Center_And_Axis()
        {
            var l = Import("1,1,2,300,3,15,57,4.5;1,1,2,330,3,15,57,6;1,901,2,45,3,15,51,4,71,6,395,5,100,1,101,2,10,1;", out var r);
            var m = One(l, ObjectType.TriggerMove);
            Assert.That(m.GetFloat("dest", 0f), Is.EqualTo(6f));
            Assert.That(m.GetFloat("center", 0f), Is.EqualTo(5f));
            Assert.That(m.GetString("destAxis", "both"), Is.EqualTo("y"));
            Assert.That(r.Skipped.Keys, Has.None.Contains("Move"));
            Assert.That(r.Approximated.Keys, Has.Some.Contains("group đích"));
        }

        [Test]
        public void Import_Move_To_Target_Without_Dest_Is_Skipped()
        {
            var l = Import("1,1,2,300,3,15,57,4;1,901,2,45,3,15,51,4,100,1;", out var r);
            Assert.That(l.Objects.Any(o => o.Type == ObjectType.TriggerMove), Is.False);
            Assert.That(r.Skipped.Keys, Has.Some.Contains("group đích"));
        }

        [Test]
        public void Query_And_Validator_Know_Dest_Group()
        {
            Assert.That(EditorQueries.GroupKeys(ObjectType.TriggerMove), Is.EquivalentTo(new[] { "target", "dest", "center" }));
            var level = TestUtil.Flat();
            level.Objects.Add(new LevelObject(ObjectType.Block, 40.5f, 6.5f) { GroupIds = new[] { 3 } });
            Trigger(level, ObjectType.TriggerMove, 5f, 0.5f, ("target", 3), ("dest", 9));
            Assert.That(LevelValidator.Check(level).Any(i => i.Message.Contains("9")), Is.True, "dest trỏ tới group rỗng bị cảnh báo");
        }

        // ---- Giữ trigger nhắm group chưa nhập được ----

        // Group 4 chỉ có object GD 914 (text) mà importer không đổi được.
        const string OrphanObjects = "1,1,2,300,3,15,57,3;1,914,2,330,3,15,57,4;1,1049,2,45,3,15,51,4,56,1;";

        [Test]
        public void Orphan_Triggers_Are_Dropped_By_Default()
        {
            var l = Import(OrphanObjects, out _);
            Assert.That(l.Objects.Any(o => o.Type == ObjectType.TriggerToggle), Is.False);
        }

        [Test]
        public void Orphan_Triggers_Are_Kept_When_Requested()
        {
            string gmd = "<?xml version=\"1.0\"?><plist><d><k>kCEK</k><i>4</i><k>k2</k><s>T</s><k>k4</k><s>" +
                         Encode(Header + ";" + OrphanObjects) + "</s></d></plist>";
            var kept = GdImporter.ImportGmd(gmd, out _, true, true);
            Assert.That(kept.Objects.Any(o => o.Type == ObjectType.TriggerToggle), Is.True, "group 4 còn trong file GD");
            Assert.That(LevelValidator.CountErrors(LevelValidator.Check(kept)), Is.EqualTo(0), "chỉ cảnh báo, không lỗi");
        }
    }
}
