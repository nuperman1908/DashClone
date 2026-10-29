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
            // Dốc 2×1 dựng đứng: thay bằng khối hẹp.
            var block = One(l, ObjectType.Block);
            Assert.That(block.GetFloat(LevelBaker.HitboxWidthParam, 0f), Is.EqualTo(0.5f).Within(1e-4));
            Assert.That(r.Approximated.Keys, Has.Some.Contains("dốc 2×1"));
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
                "1,1006,2,15,3,135,51,4,52,1;" +                      // Pulse group → bỏ
                "1,1346,2,15,3,165;" +                                // Rotate → bỏ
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
            Assert.That(r.Skipped.Keys, Has.Some.Contains("Pulse"));
            Assert.That(r.Skipped.Keys, Has.Some.Contains("Rotate"));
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
