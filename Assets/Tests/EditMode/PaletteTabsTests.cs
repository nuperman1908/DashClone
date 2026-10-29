using System.Linq;
using DashClone.Core;
using NUnit.Framework;

namespace DashClone.Tests
{
    /// <summary>Tab của palette: mỗi nhóm một tab ngắn gọn, mỗi loại nằm đúng một nhóm.</summary>
    public class PaletteTabsTests
    {
        [Test]
        public void Every_Group_Has_A_Short_Unique_Tab_Label()
        {
            var tabs = EditorPalette.Groups.Select(g => g.Tab).ToArray();
            foreach (var g in EditorPalette.Groups)
            {
                Assert.That(g.Tab, Is.Not.Null.And.Not.Empty, g.Name);
                Assert.That(g.Tab.Length, Is.LessThanOrEqualTo(11), $"{g.Name}: nhãn tab phải vừa nút 84 px");
                Assert.That(g.Types, Is.Not.Empty, g.Name);
            }
            Assert.That(tabs.Distinct().Count(), Is.EqualTo(tabs.Length), "nhãn tab trùng nhau");
        }

        [Test]
        public void Every_Type_Is_In_Exactly_One_Group_And_Has_No_Duplicates()
        {
            var all = EditorPalette.Groups.SelectMany(g => g.Types).ToArray();
            Assert.That(all.Distinct().Count(), Is.EqualTo(all.Length), "một loại nằm ở nhiều nhóm");
            Assert.That(EditorPalette.All, Is.EqualTo(all));
        }

        [Test]
        public void Script_Triggers_Are_Split_Into_Motion_Effect_And_Logic_Tabs()
        {
            int Tab(ObjectType t) => EditorPalette.GroupOf(t);
            var triggers = EditorPalette.All.Where(t => ObjectRegistry.CategoryOf(t) == ObjectCategory.Script).ToArray();
            Assert.That(triggers.Length, Is.EqualTo(17));
            Assert.That(triggers.Select(Tab).Distinct().Count(), Is.EqualTo(3));
            Assert.That(Tab(ObjectType.TriggerMove), Is.EqualTo(Tab(ObjectType.TriggerRotate)));
            Assert.That(Tab(ObjectType.TriggerColor), Is.EqualTo(Tab(ObjectType.TriggerShake)));
            Assert.That(Tab(ObjectType.TriggerRandom), Is.EqualTo(Tab(ObjectType.TriggerToggle)));
            Assert.That(Tab(ObjectType.TriggerMove), Is.Not.EqualTo(Tab(ObjectType.TriggerColor)));
            Assert.That(Tab(ObjectType.TriggerColor), Is.Not.EqualTo(Tab(ObjectType.TriggerToggle)));
        }

        [Test]
        public void Search_Trigger_Still_Finds_All_Triggers_Across_Tabs()
        {
            Assert.That(EditorPalette.Search("trigger").Count, Is.EqualTo(17));
        }
    }
}
