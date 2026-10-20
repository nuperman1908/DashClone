namespace DashClone.Core
{
    public enum LevelTemplate { Blank, Ship, Wave }

    /// <summary>Mẫu level khởi đầu (FDD F18): trống, dành cho ship, dành cho wave.</summary>
    public static class LevelTemplates
    {
        public static string DisplayName(LevelTemplate t)
        {
            switch (t)
            {
                case LevelTemplate.Ship: return "Ship (có trần)";
                case LevelTemplate.Wave: return "Wave (hành lang hẹp)";
                default: return "Trống";
            }
        }

        public static LevelData Create(LevelTemplate t)
        {
            var l = LevelEditModel.NewLevel();
            switch (t)
            {
                case LevelTemplate.Ship:
                    l.Name = "Level ship";
                    l.StartForm = FormKind.Ship;
                    l.BackgroundColor = "#B4307A";
                    l.GroundColor = "#5A1240";
                    // Trần liền một dải: ship có hành lang 9 block để bay.
                    for (int x = 0; x < 100; x++) l.Objects.Add(new LevelObject(ObjectType.Block, x + 0.5f, 9.5f));
                    break;
                case LevelTemplate.Wave:
                    l.Name = "Level wave";
                    l.StartForm = FormKind.Wave;
                    l.BackgroundColor = "#1E9FB4";
                    l.GroundColor = "#0B4F5A";
                    for (int x = 0; x < 100; x++) l.Objects.Add(new LevelObject(ObjectType.Block, x + 0.5f, 6.5f));
                    break;
            }
            return l;
        }
    }
}
