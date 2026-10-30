using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Nhập level Geometry Dash (.gmd) và hitbox ghi đè qua tham số.</summary>
    public class GdImporterTests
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

        static string Gmd(string raw, string name = "Test")
            => "<?xml version=\"1.0\"?><plist><d><k>kCEK</k><i>4</i><k>k2</k><s>" + name + "</s><k>k4</k><s>" + Encode(raw) +
               "</s><k>k5</k><s>Someone</s><k>k45</k><i>123</i></d></plist>";

        static LevelData Import(string objects, out GdImportReport report, string header = Header)
            => GdImporter.ImportGmd(Gmd(header + ";" + objects), out report);

        static LevelObject One(LevelData l, ObjectType t) => l.Objects.Single(o => o.Type == t);

        [Test]
        public void Reads_Gmd_Header_And_Metadata()
        {
            var l = GdImporter.ImportGmd(Gmd("kS38,1_10_2_20_3_30_6_1000|1_40_2_50_3_60_6_1001|,kA2,1,kA4,1,kA11,1;1,1,2,15,3,15;", "Hello &amp; Co"), out var r);
            Assert.That(l.Name, Is.EqualTo("Hello & Co"));
            Assert.That(l.Author, Is.EqualTo("Someone"));
            Assert.That(l.BackgroundColor, Is.EqualTo("#0A141E"));
            Assert.That(l.GroundColor, Is.EqualTo("#28323C"));
            Assert.That(l.StartForm, Is.EqualTo(FormKind.Ship));
            Assert.That(l.StartSpeed, Is.EqualTo(0), "GD kA4 = 1 là tốc độ chậm (0.5x)");
            Assert.That(l.StartGravityFlipped, Is.True);
            Assert.That(r.Song, Does.Contain("123"));
        }

        [Test]
        public void Accepts_Uncompressed_Level_String()
        {
            var l = GdImporter.ImportLevelString(Header + ";1,1,2,45,3,15;", "Raw", out var r);
            Assert.That(r.Converted, Is.EqualTo(1));
            Assert.That(One(l, ObjectType.Block).X, Is.EqualTo(1.5f));
        }

        [Test]
        public void Converts_Coordinates_And_Adds_Finish()
        {
            var l = Import("1,1,2,45,3,15,57,3.7;1,1,2,315,3,45,6,90;", out var r);
            var blocks = l.Objects.Where(o => o.Type == ObjectType.Block).ToList();
            Assert.That(blocks[0].X, Is.EqualTo(1.5f));
            Assert.That(blocks[0].Y, Is.EqualTo(0.5f));
            Assert.That(blocks[0].GroupIds, Is.EqualTo(new[] { 3, 7 }));
            Assert.That(blocks[0].Params, Is.Null, "khối 1×1 không cần hitbox ghi đè");
            Assert.That(blocks[1].Rot, Is.EqualTo(90f));
            Assert.That(One(l, ObjectType.FinishLine).X, Is.GreaterThan(10.5f));
            Assert.That(LevelValidator.CountErrors(LevelValidator.Check(l)), Is.EqualTo(0));
        }

        [Test]
        public void Form_Portal_Free_Mode_Key_111_Is_Imported()
        {
            var l = Import("1,47,2,345,3,45,155,1,36,1,111,1;1,47,2,645,3,45,155,1,36,1;", out _);
            var portals = l.Objects.Where(o => o.Type == ObjectType.PortalBall).OrderBy(o => o.X).ToList();
            Assert.That(portals.Count, Is.EqualTo(2));
            Assert.That(portals[0].GetBool("freeMode", false), Is.True);
            Assert.That(portals[1].GetBool("freeMode", false), Is.False);
        }

        [Test]
        public void Thin_Block_Keeps_Gd_Hitbox()
        {
            // 468: thanh viền 30 × 1.5 px.
            var l = Import("1,468,2,15,3,29.25;", out _);
            var b = One(l, ObjectType.Block);
            var baked = LevelBaker.Bake(l, new PhysicsConfig());
            var shape = baked.Objects.Single(o => o.Type == ObjectType.Block).Shape.Bounds;
            Assert.That(shape.Height, Is.EqualTo(0.05f).Within(1e-4));
            Assert.That(shape.Width, Is.EqualTo(1f).Within(1e-4));
            Assert.That(shape.MaxY, Is.EqualTo(1f).Within(1e-3));
            Assert.That(b.GetFloat(LevelBaker.HitboxHeightParam, 0f), Is.EqualTo(0.05f).Within(1e-4));
        }

        [Test]
        public void Spike_And_Saw_Use_Gd_Hitbox_Size()
        {
            var l = Import("1,8,2,45,3,15;1,1705,2,150,3,150;", out _);
            var baked = LevelBaker.Bake(l, new PhysicsConfig());
            var spike = baked.Objects.Single(o => o.Type == ObjectType.Spike).Shape.Bounds;
            Assert.That(spike.Width, Is.EqualTo(6f / 30f).Within(1e-3));
            Assert.That(spike.Height, Is.EqualTo(12f / 30f).Within(1e-3));
            Assert.That(spike.CenterY, Is.EqualTo(0.5f).Within(1e-3), "hitbox gai GD nằm giữa ô");
            var saw = baked.Objects.Single(o => o.Type == ObjectType.Saw).Shape;
            Assert.That(saw.Kind, Is.EqualTo(ShapeKind.Circle));
            Assert.That(saw.Radius, Is.EqualTo(32.3f / 30f).Within(1e-3));
        }

        [Test]
        public void Slopes_Map_Rotation_To_Flips()
        {
            var l = Import("1,1338,2,15,3,15;1,1338,2,45,3,15,6,90;1,1338,2,75,3,15,6,180;1,1338,2,105,3,15,4,1;1,1339,2,150,3,30,6,90;", out var r);
            var slopes = l.Objects.Where(o => o.Type == ObjectType.Slope).OrderBy(o => o.X).ToList();
            Assert.That(slopes.Select(s => (s.FlipX, s.FlipY)), Is.EqualTo(new[] { (false, false), (true, false), (true, true), (true, false) }));
            Assert.That(slopes.All(s => s.Rot == 0f));
            // Dốc 2×1 dựng đứng: SlopeWide xoay 90°, tam giác rộng 1 cao 2, góc vuông dưới-trái (dốc đi xuống sang phải).
            var tall = One(l, ObjectType.SlopeWide);
            Assert.That(tall.Rot, Is.EqualTo(90f));
            var tri = LevelBaker.SlopeOf(tall);
            Assert.That(tri.Width, Is.EqualTo(1f).Within(1e-4));
            Assert.That(tri.Height, Is.EqualTo(2f).Within(1e-4));
            Assert.That(tri.Rising, Is.False);
            Assert.That(tri.SolidBelow, Is.True);
            Assert.That(r.Approximated.Keys, Has.None.Contains("dốc 2×1"));
        }

        [Test]
        public void Spider_Pad_And_Orb_Map_To_Types()
        {
            var l = Import("1,3005,2,15,3,15;1,3004,2,45,3,15;", out var r);
            Assert.That(One(l, ObjectType.PadSpider).X, Is.EqualTo(0.5f));
            Assert.That(One(l, ObjectType.OrbSpider).X, Is.EqualTo(1.5f));
            Assert.That(r.Converted, Is.EqualTo(2));
        }

        [Test]
        public void Portals_Pads_Orbs_Map_To_Types()
        {
            var l = Import("1,12,2,15,3,45;1,203,2,45,3,15;1,35,2,75,3,2;1,36,2,105,3,45;1,1704,2,135,3,45,6,45;", out _);
            Assert.That(One(l, ObjectType.PortalCube).Y, Is.EqualTo(1.5f));
            Assert.That(One(l, ObjectType.Speed3x), Is.Not.Null);
            var pad = One(l, ObjectType.PadYellow);
            Assert.That(pad.Y, Is.EqualTo(0.5f).Within(1e-4), "pad GD tâm ở mặt đỡ + 2 px → tâm ô của game");
            var baked = LevelBaker.Bake(l, new PhysicsConfig());
            var padBox = baked.Objects.Single(o => o.Type == ObjectType.PadYellow).Shape.Bounds;
            Assert.That(padBox.MinY, Is.EqualTo(0f).Within(1e-3));
            Assert.That(padBox.MaxY, Is.EqualTo(4f / 30f).Within(1e-3));
            Assert.That(One(l, ObjectType.OrbYellow).Y, Is.EqualTo(1.5f));
            Assert.That(One(l, ObjectType.OrbDashGreen).Rot, Is.EqualTo(45f));
        }

        [Test]
        public void Converts_Supported_Triggers_And_Skips_Others()
        {
            var l = Import(
                "1,901,2,15,3,15,51,4,28,60,29,-30,10,0.5,30,1;" +  // Move
                "1,1049,2,15,3,45,51,4,56,1;" +                       // Toggle bật
                "1,1268,2,15,3,75,51,9,63,0.25;" +                    // Spawn
                "1,899,2,15,3,105,23,1000,7,255,8,0,9,0,10,1;" +      // Color nền
                "1,1006,2,15,3,135,51,4,52,1;" +                      // Pulse group → giữ (group=4)
                "1,1585,2,15,3,165;" +                                // Animate → bỏ
                "1,901,2,15,3,195,51,9,28,30,62,1,57,9;" +            // Move chỉ chạy khi Spawn
                "1,1,2,45,3,15,57,4;", out var r);
            var move = l.Objects.First(o => o.Type == ObjectType.TriggerMove);
            Assert.That(move.GetFloat("target", 0f), Is.EqualTo(4f));
            Assert.That(move.GetFloat("dx", 0f), Is.EqualTo(2f).Within(1e-5), "30 đơn vị GD = 1 block");
            Assert.That(move.GetFloat("dy", 0f), Is.EqualTo(-1f).Within(1e-5));
            Assert.That(move.GetString("easing", ""), Is.EqualTo("inOut"));
            Assert.That(One(l, ObjectType.TriggerToggle).GetBool("on", false), Is.True);
            Assert.That(One(l, ObjectType.TriggerSpawn).GetFloat("delay", 0f), Is.EqualTo(0.25f));
            var color = One(l, ObjectType.TriggerColor);
            Assert.That(color.GetString("channel", ""), Is.EqualTo("bg"));
            Assert.That(color.GetString("color", ""), Is.EqualTo("#FF0000"));
            Assert.That(l.Objects.Last(o => o.Type == ObjectType.TriggerMove).GetBool("spawnOnly", false), Is.True);
            Assert.That(One(l, ObjectType.TriggerPulse).GetFloat("group", 0f), Is.EqualTo(4f));
            Assert.That(r.Skipped.Keys, Has.None.Contains("Pulse"));
            Assert.That(r.Skipped.Keys, Has.Some.Contains("Animate"));
        }

        [Test]
        public void Converts_Rotate_Scale_Follow_Shake_Stop()
        {
            var l = Import(
                "1,1346,2,15,3,15,51,5,68,90,69,1,10,2,30,2,85,3,71,6,70,1;" + // Rotate 90° + 1 vòng, in, tâm group 6
                "1,2067,2,45,3,15,51,5,150,4,151,1,10,1;" +                    // Scale X 4, Y 1 → 2
                "1,1347,2,75,3,15,51,5,71,6,72,0.5,73,2,10,3;" +               // Follow group 6
                "1,1520,2,105,3,15,75,3,84,0.2,10,4;" +                        // Shake
                "1,1616,2,135,3,15,51,5;" +                                    // Stop
                "1,1,2,45,3,45,57,5;1,1,2,75,3,45,57,6;", out var r);
            var rot = One(l, ObjectType.TriggerRotate);
            Assert.That(rot.GetFloat("target", 0f), Is.EqualTo(5f));
            Assert.That(rot.GetFloat("degrees", 0f), Is.EqualTo(450f));
            Assert.That(rot.GetString("easing", ""), Is.EqualTo("easeIn"));
            Assert.That(rot.GetFloat("rate", 0f), Is.EqualTo(3f));
            Assert.That(rot.GetFloat("center", 0f), Is.EqualTo(6f));
            Assert.That(rot.GetBool("lockRot", false), Is.True);
            Assert.That(One(l, ObjectType.TriggerScale).GetFloat("factor", 0f), Is.EqualTo(2f).Within(1e-4));
            Assert.That(r.Approximated.Keys, Has.Some.Contains("Scale"));
            var follow = One(l, ObjectType.TriggerFollow);
            Assert.That(follow.GetFloat("follow", 0f), Is.EqualTo(6f));
            Assert.That(follow.GetFloat("xMod", 0f), Is.EqualTo(0.5f));
            Assert.That(follow.GetFloat("yMod", 0f), Is.EqualTo(2f));
            var shake = One(l, ObjectType.TriggerShake);
            Assert.That(shake.GetFloat("strength", 0f), Is.EqualTo(3f));
            Assert.That(shake.GetFloat("interval", 0f), Is.EqualTo(0.2f).Within(1e-5));
            Assert.That(One(l, ObjectType.TriggerStop).GetFloat("target", 0f), Is.EqualTo(5f));
            Assert.That(LevelValidator.CountErrors(LevelValidator.Check(l)), Is.EqualTo(0));
        }

        [Test]
        public void Converts_Event_Triggers_Without_Position_Flags()
        {
            // Trigger theo sự kiện không nhận spawnOnly và không báo "kích hoạt khi chạm".
            var l = Import(
                "1,1595,2,15,3,15,51,5,56,1,81,1,82,1,62,1;" +             // Touch giữ nút, chỉ dual
                "1,1815,2,45,3,15,51,5,80,2,95,3,93,1,56,1;" +             // Collision A=2 B=3 khi thôi chạm
                "1,1611,2,75,3,15,51,5,80,7,77,4,56,1;" +                  // Count item 7 đạt 4
                "1,1812,2,105,3,15,51,5,56,1;" +                           // On Death
                "1,1912,2,135,3,15,10,0.25,51,5,71,6;" +                   // Random 25% (tỉ lệ ≤ 1)
                "1,1816,2,165,3,30,80,2;" +                                // Collision block 2
                "1,1816,2,195,3,30,80,3;" +                                // Collision block 3
                "1,1614,2,225,3,15,80,7,77,2;" +                           // Item 7 ×2
                "1,1,2,45,3,45,57,5;1,1,2,75,3,45,57,6;", out var r);
            var touch = One(l, ObjectType.TriggerTouch);
            Assert.That(touch.GetString("mode", ""), Is.EqualTo("toggle"));
            Assert.That(touch.GetBool("on", false), Is.True);
            Assert.That(touch.GetBool("holdMode", false), Is.True);
            Assert.That(touch.GetBool("dualMode", false), Is.True);
            Assert.That(touch.HasParam("spawnOnly"), Is.False);
            var col = One(l, ObjectType.TriggerCollision);
            Assert.That(col.GetFloat("blockA", 0f), Is.EqualTo(2f));
            Assert.That(col.GetFloat("blockB", 0f), Is.EqualTo(3f));
            Assert.That(col.GetBool("onExit", false), Is.True);
            var count = One(l, ObjectType.TriggerCount);
            Assert.That(count.GetFloat("item", 0f), Is.EqualTo(7f));
            Assert.That(count.GetFloat("count", 0f), Is.EqualTo(4f));
            Assert.That(count.GetBool("activate", false), Is.True);
            Assert.That(One(l, ObjectType.TriggerOnDeath).GetBool("on", false), Is.True);
            var rnd = One(l, ObjectType.TriggerRandom);
            Assert.That(rnd.GetFloat("chance", 0f), Is.EqualTo(25f).Within(1e-4));
            Assert.That(rnd.GetFloat("target2", 0f), Is.EqualTo(6f));
            Assert.That(l.Objects.Count(o => o.Type == ObjectType.CollisionBlock), Is.EqualTo(2));
            var item = One(l, ObjectType.ItemPickup);
            Assert.That(item.GetFloat("item", 0f), Is.EqualTo(7f));
            Assert.That(item.GetFloat("amount", 0f), Is.EqualTo(2f));
            Assert.That(r.Skipped.Keys, Has.None.Contains("nhắm group không còn"), "Random chỉ cần một group đích còn sống");
            Assert.That(LevelValidator.CountErrors(LevelValidator.Check(l)), Is.EqualTo(0));
        }

        [Test]
        public void Coins_And_Toggle_Orb_Skip_Gd_Hitbox_Table()
        {
            // GD 142 = xu bí mật, GD 1329 = xu người dùng.
            var l = Import("1,142,2,15,3,45;1,1329,2,45,3,45;1,1594,2,75,3,45,51,5,56,1;1,1,2,75,3,15,57,5;", out var r);
            var coin = One(l, ObjectType.Coin);
            Assert.That(coin.HasParam(LevelBaker.HitboxWidthParam), Is.False, "hộp 40×40 của bảng GD không áp cho xu game");
            One(l, ObjectType.CoinUser);
            var orb = One(l, ObjectType.OrbToggle);
            Assert.That(orb.GetFloat("target", 0f), Is.EqualTo(5f));
            Assert.That(orb.GetBool("on", false), Is.True);
            Assert.That(r.Skipped.Keys, Has.None.Contains("xu"));
        }

        [Test]
        public void Modifier_Blocks_Map_To_Zone_Blocks()
        {
            var l = Import("1,1755,2,15,3,15;1,1813,2,45,3,15;1,1829,2,75,3,15;1,1859,2,105,3,15;1,2866,2,135,3,15;", out var r);
            One(l, ObjectType.BlockD);
            One(l, ObjectType.BlockJ);
            One(l, ObjectType.BlockS);
            One(l, ObjectType.BlockH);
            One(l, ObjectType.BlockF);
            Assert.That(r.UnknownIds.Count, Is.EqualTo(0));
        }

        [Test]
        public void Functional_Blocks_Map_To_New_Types()
        {
            var l = Import("1,143,2,15,3,15;1,2069,2,45,3,15;1,3645,2,75,3,15;1,3610,2,105,3,15;1,3611,2,135,3,15;" +
                            "1,3643,2,165,3,15,51,5,56,1;1,3640,2,195,3,15,80,4;1,1,2,45,3,45,57,5;", out var r);
            One(l, ObjectType.BreakableBlock);
            One(l, ObjectType.ForceBlock);
            One(l, ObjectType.ForceCircle);
            One(l, ObjectType.DamageBlock);
            One(l, ObjectType.DamageCircle);
            var toggle = One(l, ObjectType.ToggleBlock);
            Assert.That(toggle.GetFloat("target", 0f), Is.EqualTo(5f));
            Assert.That(toggle.GetBool("on", false), Is.True);
            Assert.That(One(l, ObjectType.CollisionBlock).GetFloat("blockId", 0f), Is.EqualTo(4f));
            Assert.That(r.UnknownIds.Count, Is.EqualTo(0));
            Assert.That(r.Skipped.Keys, Has.None.Contains("Damage"));
        }

        [Test]
        public void Player_Control_Triggers_And_Instant_Variants_Map()
        {
            var l = Import("1,1932,2,15,3,15;1,2066,2,45,3,15,148,0.5;1,1935,2,75,3,15,120,2;1,1814,2,105,3,15,51,5,10,2;" +
                            "1,1811,2,135,3,15,51,5,80,3,77,2;1,3609,2,165,3,15,51,5,80,1,95,2;" +
                            "1,1616,2,195,3,15,51,5,580,1;1,1,2,45,3,45,57,5;", out var r);
            Assert.That(One(l, ObjectType.TriggerPlayerControl).GetBool("stopJump", false), Is.True);
            Assert.That(One(l, ObjectType.TriggerGravity).GetFloat("factor", 0f), Is.EqualTo(0.5f).Within(1e-4));
            Assert.That(One(l, ObjectType.TriggerTimeWarp).GetFloat("factor", 0f), Is.EqualTo(2f).Within(1e-4));
            var follow = One(l, ObjectType.TriggerFollowPlayerY);
            Assert.That(follow.GetFloat("target", 0f), Is.EqualTo(5f));
            Assert.That(follow.GetFloat("duration", 0f), Is.EqualTo(2f));
            var count = One(l, ObjectType.TriggerCount);
            Assert.That(count.GetBool("instant", false), Is.True);
            Assert.That(count.GetFloat("item", 0f), Is.EqualTo(3f));
            Assert.That(One(l, ObjectType.TriggerCollision).GetBool("instant", false), Is.True);
            Assert.That(One(l, ObjectType.TriggerStop).GetString("mode", ""), Is.EqualTo("pause"));
            Assert.That(r.Skipped.Keys, Has.None.Contains("Time Warp"));
        }

        [Test]
        public void Item_Triggers_Map_To_Item_Edit_Compare_Persistent_And_Reset()
        {
            var l = Import("1,1817,2,15,3,15,80,3,77,4;1,3619,2,45,3,15,80,2,77,6;1,3620,2,75,3,15,80,3,95,4,51,5,71,6;" +
                            "1,3641,2,105,3,15,80,3;1,3618,2,135,3,15,51,5;1,1,2,45,3,45,57,5;1,1,2,75,3,45,57,6;", out var r);
            var edits = l.Objects.FindAll(o => o.Type == ObjectType.TriggerItemEdit);
            Assert.That(edits.Count, Is.EqualTo(2));
            Assert.That(edits[0].GetFloat("item", 0f), Is.EqualTo(3f));
            Assert.That(edits[0].GetFloat("value", 0f), Is.EqualTo(4f));
            Assert.That(edits[0].GetString("op", ""), Is.EqualTo("add"));
            var cmp = One(l, ObjectType.TriggerItemCompare);
            Assert.That(cmp.GetFloat("itemB", 0f), Is.EqualTo(4f));
            Assert.That(cmp.GetFloat("target1", 0f), Is.EqualTo(5f));
            Assert.That(cmp.GetFloat("target2", 0f), Is.EqualTo(6f));
            Assert.That(One(l, ObjectType.TriggerItemPersistent).GetFloat("item", 0f), Is.EqualTo(3f));
            Assert.That(One(l, ObjectType.TriggerResetGroup).GetFloat("target", 0f), Is.EqualTo(5f));
            Assert.That(r.Skipped.Keys, Has.None.Contains("Pickup"));
        }

        [Test]
        public void Time_Triggers_Map_Timer_Start_Mult_Stop_Event_And_Control()
        {
            var l = Import("1,3614,2,15,3,15,80,2,467,1.5,469,2,473,6,474,1;1,3615,2,45,3,15,80,2,473,3,51,5,56,1;" +
                            "1,3617,2,75,3,15,80,2,472,1;1,3617,2,105,3,15,80,2;1,1,2,45,3,45,57,5;", out var r);
            var time = One(l, ObjectType.TriggerTime);
            Assert.That(time.GetFloat("timer", 0f), Is.EqualTo(2f));
            Assert.That(time.GetFloat("start", 0f), Is.EqualTo(1.5f).Within(1e-4));
            Assert.That(time.GetFloat("mult", 0f), Is.EqualTo(2f).Within(1e-4));
            Assert.That(time.GetFloat("stop", 0f), Is.EqualTo(6f).Within(1e-4));
            var ev = One(l, ObjectType.TriggerTimeEvent);
            Assert.That(ev.GetFloat("timer", 0f), Is.EqualTo(2f));
            Assert.That(ev.GetFloat("time", 0f), Is.EqualTo(3f).Within(1e-4));
            Assert.That(ev.GetFloat("target", 0f), Is.EqualTo(5f));
            Assert.That(ev.GetBool("activate", false), Is.True);
            var controls = l.Objects.FindAll(o => o.Type == ObjectType.TriggerTimeControl);
            Assert.That(controls.Count, Is.EqualTo(2));
            Assert.That(controls[0].GetBool("pause", false), Is.True);
            Assert.That(controls[1].GetBool("pause", true), Is.False);
            Assert.That(r.Skipped.Keys, Has.None.Contains("Time"));
        }

        [Test]
        public void Sequence_And_Advanced_Random_Map_Group_Lists()
        {
            var l = Import("1,3607,2,15,3,15,436,5.1.6.1.7.1,437,1;1,2068,2,45,3,15,152,5.3.6.1;1,1,2,45,3,45,57,5;", out var r);
            var seq = One(l, ObjectType.TriggerSequence);
            Assert.That(seq.GetFloat("g1", 0f), Is.EqualTo(5f));
            Assert.That(seq.GetFloat("g2", 0f), Is.EqualTo(6f));
            Assert.That(seq.GetFloat("g3", 0f), Is.EqualTo(7f));
            Assert.That(seq.GetString("mode", ""), Is.EqualTo("loop"));
            var rnd = One(l, ObjectType.TriggerAdvancedRandom);
            Assert.That(rnd.GetFloat("g1", 0f), Is.EqualTo(5f));
            Assert.That(rnd.GetFloat("w1", 0f), Is.EqualTo(3f).Within(1e-4));
            Assert.That(rnd.GetFloat("g2", 0f), Is.EqualTo(6f));
            Assert.That(rnd.GetFloat("w2", 0f), Is.EqualTo(1f).Within(1e-4));
            Assert.That(r.Skipped.Keys, Has.None.Contains("Advanced Random"));
        }

        [Test]
        public void Area_Motion_And_Advanced_Follow_Map_And_Keyframe_Is_Skipped()
        {
            var l = Import("1,3006,2,15,3,15,51,5,28,60,29,-30;1,3007,2,45,3,15,51,5,68,90,71,6;1,3016,2,75,3,15,51,5,71,7,72,4;1,3033,2,105,3,15,51,5;1,1,2,45,3,45,57,5;", out var r);
            var move = One(l, ObjectType.TriggerAreaMove);
            Assert.That(move.GetFloat("target", 0f), Is.EqualTo(5f));
            Assert.That(move.GetFloat("dx", 0f), Is.EqualTo(2f).Within(1e-4));
            Assert.That(move.GetFloat("dy", 0f), Is.EqualTo(-1f).Within(1e-4));
            var rot = One(l, ObjectType.TriggerAreaRotate);
            Assert.That(rot.GetFloat("speed", 0f), Is.EqualTo(90f).Within(1e-4));
            Assert.That(rot.GetFloat("center", 0f), Is.EqualTo(6f));
            var fol = One(l, ObjectType.TriggerAdvancedFollow);
            Assert.That(fol.GetFloat("follow", 0f), Is.EqualTo(7f));
            Assert.That(fol.GetFloat("speed", 0f), Is.EqualTo(4f).Within(1e-4));
            Assert.That(l.Objects.Any(o => o.Type == ObjectType.TriggerKeyframe), Is.False);
            Assert.That(r.Skipped.Keys, Has.Some.Contains("Keyframe"));
        }

        [Test]
        public void Teleport_Orb_Maps_With_Target_And_Multi()
        {
            var l = Import("1,3027,2,15,3,45,51,5,99,1;1,1,2,45,3,45,57,5;", out var r);
            var orb = One(l, ObjectType.OrbTeleport);
            Assert.That(orb.GetFloat("target", 0f), Is.EqualTo(5f));
            Assert.That(orb.GetBool("multi", false), Is.True);
            Assert.That(r.Skipped.Keys, Has.None.Contains("Teleport"));
        }

        [Test]
        public void Teleport_Portals_Map_In_And_Out()
        {
            var l = Import("1,2902,2,15,3,15;1,2064,2,105,3,75;1,747,2,135,3,15,54,60;1,749,2,165,3,45;", out var r);
            Assert.That(l.Objects.Count(o => o.Type == ObjectType.PortalTeleportIn), Is.EqualTo(2));
            Assert.That(l.Objects.Count(o => o.Type == ObjectType.PortalTeleportOut), Is.EqualTo(2));
            var linked = l.Objects.First(o => o.Type == ObjectType.PortalTeleportIn && o.HasParam("dy"));
            Assert.That(linked.GetFloat("dy", 0f), Is.EqualTo(2f).Within(1e-4), "747 giữ độ lệch Y từ khóa 54");
            var unlinked = l.Objects.First(o => o.Type == ObjectType.PortalTeleportIn && !o.HasParam("dy"));
            Assert.That(unlinked.X, Is.EqualTo(0.5f).Within(1e-4), "2902 là portal vào không liên kết");
        }

        [Test]
        public void Collectible_Pickups_Map_To_Item_Pickup()
        {
            var l = Import("1,1275,2,15,3,15,80,3,77,2;1,1587,2,45,3,15,80,4;1,1589,2,75,3,15;1,1598,2,105,3,15;1,3601,2,135,3,15;", out var r);
            Assert.That(l.Objects.Count(o => o.Type == ObjectType.ItemPickup), Is.EqualTo(5));
            var key = l.Objects.First(o => o.Type == ObjectType.ItemPickup);
            Assert.That(key.GetFloat("item", 0f), Is.EqualTo(3f));
            Assert.That(key.GetFloat("amount", 0f), Is.EqualTo(2f));
            Assert.That(r.Skipped.Keys, Has.None.Contains("vật nhặt"));
        }

        [Test]
        public void Color_And_Pulse_Map_User_Channels_And_Fill_Base_Colors()
        {
            // Kênh 7 khai báo màu đỏ; Color + Pulse nhắm kênh 7, một khối trang trí dùng kênh 7.
            const string header = "kS38,1_10_2_20_3_30_6_1000|1_40_2_50_3_60_6_1001|1_255_2_0_3_0_6_7|,kA2,0,kA4,0";
            var l = Import(
                "1,899,2,15,3,15,23,7,7,0,8,255,9,0,10,1;" +
                "1,1006,2,45,3,15,51,7,52,0,7,255,8,255,9,255,45,0.1,46,0.2,47,0.3;" +
                "1,916,2,105,3,15,21,7;", out var r, header);
            var color = One(l, ObjectType.TriggerColor);
            Assert.That(ColorChannel.TryRead(color, out int ch), Is.True);
            Assert.That(ch, Is.EqualTo(7));
            Assert.That(color.GetString("color", ""), Is.EqualTo("#00FF00"));
            var pulse = One(l, ObjectType.TriggerPulse);
            Assert.That(ColorChannel.TryRead(pulse, out ch), Is.True);
            Assert.That(ch, Is.EqualTo(7));
            Assert.That(pulse.GetFloat("hold", 0f), Is.EqualTo(0.2f).Within(1e-5));
            Assert.That(ColorChannel.TryRead(One(l, ObjectType.DecoSquare), out ch), Is.True);
            Assert.That(ch, Is.EqualTo(7));
            Assert.That(l.BaseColorOf(7), Is.EqualTo("#FF0000"), "màu gốc kênh 7 theo header GD");
            Assert.That(LevelValidator.CountErrors(LevelValidator.Check(l)), Is.EqualTo(0));
        }

        [Test]
        public void Dead_Triggers_Are_Cleaned_But_Random_With_One_Live_Target_Stays()
        {
            var l = Import("1,1912,2,15,3,15,10,50,51,8,71,5;1,1,2,45,3,45,57,5;1,901,2,75,3,15,51,99,28,30;", out var r);
            Assert.That(l.Objects.Any(o => o.Type == ObjectType.TriggerRandom), Is.True);
            Assert.That(l.Objects.Any(o => o.Type == ObjectType.TriggerMove), Is.False, "Move nhắm group 99 trống");
            Assert.That(r.Skipped.Keys, Has.Some.Contains("nhắm group không còn"));
        }

        [Test]
        public void Decoration_Can_Be_Dropped_And_Counted()
        {
            var l = GdImporter.ImportGmd(Gmd(Header + ";1,955,2,15,3,15;1,916,2,45,3,15;1,1,2,75,3,15;"), out var r, decoration: false);
            Assert.That(r.Total, Is.EqualTo(3));
            Assert.That(r.Decoration, Is.EqualTo(2));
            Assert.That(r.DecorationKept, Is.EqualTo(0));
            Assert.That(r.Converted, Is.EqualTo(1));
            Assert.That(l.Objects.Count(o => o.Type != ObjectType.FinishLine), Is.EqualTo(1));
        }

        [Test]
        public void Decoration_Is_Converted_With_Channel_Color_Opacity_And_Layer()
        {
            // Kênh 1 đỏ, độ mờ 0.5; kênh 2 chép kênh 1000 (nền).
            const string header = "kS38,1_10_2_20_3_30_6_1000|1_40_2_50_3_60_6_1001|1_255_2_0_3_0_6_1_7_0.5|1_9_2_9_3_9_6_2_9_1000|,kA2,0,kA4,0";
            var l = Import(
                "1,916,2,15,3,15;" +             // ô vuông màu, kênh mặc định 1, lớp mặc định B1
                "1,85,2,45,3,15,21,1005,24,5;" + // bánh răng, kênh P1, lớp T1
                "1,41,2,75,3,15,6,0,21,2;" +     // xích: thanh dọc, kênh 2 chép màu nền
                "1,955,2,105,3,15,32,2;" +       // khối trang trí scale 2
                "1,98765,2,135,3,15;", out var r, header); // ID lạ: vẫn bỏ
            Assert.That(r.DecorationKept, Is.EqualTo(4));
            Assert.That(r.Decoration, Is.EqualTo(1));
            Assert.That(r.UnknownIds.ContainsKey(98765));

            var sq = One(l, ObjectType.DecoSquare);
            Assert.That(sq.GetString("color", ""), Is.EqualTo("#FF0000"));
            Assert.That(sq.GetFloat("opacity", 1f), Is.EqualTo(0.5f).Within(1e-4));
            Assert.That(sq.GetString("z", ""), Is.EqualTo("B1"));

            var gear = One(l, ObjectType.DecoGear);
            Assert.That(gear.GetString("color", ""), Is.EqualTo("#7CFF4F"));
            Assert.That(gear.GetString("z", ""), Is.EqualTo("T1"));
            Assert.That(gear.HasParam("opacity"), Is.False);

            var line = One(l, ObjectType.DecoLine);
            Assert.That(line.Rot, Is.EqualTo(90f));
            Assert.That(line.GetString("color", ""), Is.EqualTo("#0A141E"), "kênh chép kênh nền");

            var block = One(l, ObjectType.DecoBlock);
            Assert.That(block.Scale, Is.EqualTo(2f));
            Assert.That(block.GetString("color", ""), Is.EqualTo("#FFFFFF"), "kênh Obj chưa khai báo = trắng");

            Assert.That(LevelValidator.CountErrors(LevelValidator.Check(l)), Is.EqualTo(0));
            var back = LevelSerializer.FromJson(LevelSerializer.ToJson(l));
            Assert.That(back.Objects.Count(o => ObjectRegistry.IsDecoration(o.Type)), Is.EqualTo(4));
        }

        [Test]
        public void Passable_Block_And_NoTouch_Spike_Become_Decoration()
        {
            var l = Import("1,1,2,15,3,15,134,1;1,8,2,45,3,15,121,1;", out var r);
            Assert.That(r.DecorationKept, Is.EqualTo(2));
            Assert.That(One(l, ObjectType.DecoBlock).GetString("z", ""), Is.EqualTo("T1"));
            One(l, ObjectType.DecoTriangle);
            Assert.That(l.Objects.Any(o => o.Type == ObjectType.Block || o.Type == ObjectType.Spike), Is.False);
        }

        [Test]
        public void Trigger_Targeting_Decoration_Group_Is_Kept()
        {
            var l = Import("1,916,2,15,3,15,57,7;1,1007,2,45,3,15,51,7,35,0.2;", out var r);
            Assert.That(One(l, ObjectType.TriggerAlpha).GetFloat("target", 0f), Is.EqualTo(7f));
            CollectionAssert.AreEqual(new[] { 7 }, One(l, ObjectType.DecoSquare).GroupIds);
        }

        [Test]
        public void Spawn_Loop_Is_Broken()
        {
            // Spawn A (group 1) gọi group 2, Spawn B (group 2) gọi group 1.
            var l = Import("1,1268,2,15,3,15,51,2,57,1,62,1;1,1268,2,45,3,15,51,1,57,2,62,1;", out var r);
            Assert.That(LevelValidator.FindSpawnCycle(l), Is.EqualTo(-1));
            Assert.That(r.Skipped.Keys, Has.Some.Contains("vòng lặp"));
        }

        [Test]
        public void Hitbox_Override_Params_Change_Baked_Shape()
        {
            var o = new LevelObject(ObjectType.Block, 2f, 3f)
            {
                Params = new System.Collections.Generic.Dictionary<string, object> { { "hbW", 2d }, { "hbH", 0.5d }, { "hbY", 0.25d } },
            };
            var box = LevelBaker.WorldShape(o, LevelBaker.LocalHitboxOf(o, new HitboxConfig())).Bounds;
            Assert.That(box.MinX, Is.EqualTo(1f).Within(1e-5));
            Assert.That(box.MaxX, Is.EqualTo(3f).Within(1e-5));
            Assert.That(box.MinY, Is.EqualTo(3f).Within(1e-5));
            Assert.That(box.MaxY, Is.EqualTo(3.5f).Within(1e-5));
            o.Params = new System.Collections.Generic.Dictionary<string, object> { { "hbR", 0.3d } };
            var c = LevelBaker.WorldShape(o, LevelBaker.LocalHitboxOf(o, new HitboxConfig()));
            Assert.That(c.Kind, Is.EqualTo(ShapeKind.Circle));
            Assert.That(c.Radius, Is.EqualTo(0.3f).Within(1e-5));
        }
    }
}
