using UnityEngine;

namespace DashClone.Game
{
    /// <summary>Danh sách level phát hành.</summary>
    [CreateAssetMenu(menuName = "DashClone/Level Catalog", fileName = "LevelCatalog")]
    public sealed class LevelCatalog : ScriptableObject
    {
        public TextAsset[] levels = new TextAsset[0];
    }
}
