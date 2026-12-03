using UnityEngine;
using PWTA.MapTool;

namespace PWTA.Game
{
    /// <summary>
    /// Anything that carries a <see cref="Gun"/>: the play tester, a turret, later an enemy. Any MonoBehaviour already has
    /// <see cref="transform"/>; rounds skip colliders under it, kills are credited to it, enemies run from where it stands.
    /// </summary>
    public interface IGunHolder
    {
        Transform transform { get; }

        /// <summary>The gun kicked: a horizontal push in meters per second (a fixed turret ignores it).</summary>
        void ApplyRecoil(Vector3 push);
    }
}
