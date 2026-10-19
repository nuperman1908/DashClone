using DashClone.Core;
using UnityEngine;

namespace DashClone.Game
{
    /// <summary>
    /// Bọc <see cref="PhysicsConfig"/> để chỉnh số vật lý trong Inspector mà không biên dịch lại (TECH_PLAN 1 #4).
    /// Mô phỏng nhận một bản sao khi bắt đầu lượt, nên chỉnh trong Play mode có hiệu lực từ lượt sau.
    /// </summary>
    [CreateAssetMenu(menuName = "DashClone/Physics Config", fileName = "PhysicsConfig")]
    public sealed class PhysicsConfigAsset : ScriptableObject
    {
        public PhysicsConfig config = new PhysicsConfig();

        public PhysicsConfig CreateRuntimeCopy() => config.Clone();
    }
}
