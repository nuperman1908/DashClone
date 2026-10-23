using UnityEngine;

namespace DashClone.Game
{
    /// <summary>Danh sách level phát hành, kèm replay thắng (dùng cho smoke test và chế độ xem tự chơi).</summary>
    [CreateAssetMenu(menuName = "DashClone/Level Catalog", fileName = "LevelCatalog")]
    public sealed class LevelCatalog : ScriptableObject
    {
        public TextAsset[] levels = new TextAsset[0];
        public TextAsset[] replays = new TextAsset[0];

        public TextAsset ReplayFor(int index) => index >= 0 && index < replays.Length ? replays[index] : null;
    }
}
