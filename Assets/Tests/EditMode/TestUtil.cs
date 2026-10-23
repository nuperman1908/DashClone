using DashClone.Core;

namespace DashClone.Tests
{
    /// <summary>Tiện ích dựng level cho test.</summary>
    static class TestUtil
    {
        public static PhysicsConfig Config() => new PhysicsConfig();

        /// <summary>Level phẳng, không chướng ngại, cột kết thúc rất xa.</summary>
        public static LevelData Flat(FormKind form = FormKind.Cube, bool mini = false, int speed = 1)
        {
            var l = new LevelData { Name = "test", StartForm = form, StartMini = mini, StartSpeed = speed };
            l.Objects.Add(new LevelObject(ObjectType.FinishLine, 5000f, 0f));
            return l;
        }

        public static LevelData Add(this LevelData l, ObjectType t, float x, float y, float rot = 0f)
        {
            l.Objects.Add(new LevelObject(t, x, y, rot));
            return l;
        }
    }
}
