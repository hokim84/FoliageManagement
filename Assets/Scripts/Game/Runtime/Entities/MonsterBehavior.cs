using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Movement and presentation supplied by a monster prefab.</summary>
    public abstract class MonsterBehavior : MonoBehaviour
    {
        internal abstract Vector3 Center { get; }
        internal abstract void Bind(Monster monster);
        internal abstract void Revive();
        internal abstract void Move(float dt);
        internal abstract void Act(float dt);
    }
}
