using System.Collections.Generic;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Dấu vết của lượt chơi thử gần nhất (FDD 5.4, F23): đường đi, điểm bấm, điểm chết. Editor vẽ mờ sau khi quay về
    /// để người làm thấy chỗ khó. Cấp sẵn sức chứa để lúc chơi không cấp phát (G4).
    /// </summary>
    public sealed class PlaytestTrace
    {
        public const int Capacity = 8192;
        /// <summary>Ghi một điểm đường đi mỗi bấy nhiêu tick (240 Hz → 30 điểm/giây).</summary>
        public const int PathEveryTicks = 8;

        public readonly List<Vector2> Path = new List<Vector2>(Capacity);
        public readonly List<Vector2> Clicks = new List<Vector2>(1024);
        public bool HasDeath;
        public Vector2 Death;
        public bool Completed;

        public void Clear()
        {
            Path.Clear();
            Clicks.Clear();
            HasDeath = false;
            Completed = false;
        }

        public void AddPoint(Vector2 p)
        {
            if (Path.Count < Capacity) Path.Add(p);
        }

        public void AddClick(Vector2 p)
        {
            if (Clicks.Count < Clicks.Capacity) Clicks.Add(p);
        }

        public bool IsEmpty => Path.Count == 0 && !HasDeath;
    }
}
