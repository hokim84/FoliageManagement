using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Base of everything the <see cref="GameWorld"/> keeps track of (players, monsters, turrets). Its manager sets
    /// <see cref="World"/> when the entity is added; rounds read <see cref="Team"/> to decide who they hurt.
    /// </summary>
    public abstract class GameEntity : MonoBehaviour
    {
        /// <summary>The world that runs this entity (null until a manager adds it).</summary>
        public GameWorld World { get; internal set; }

        public abstract Team Team { get; }

        /// <summary>Middle of the body: where turrets aim and items fly to.</summary>
        public virtual Vector3 Center => transform.position;

        /// <summary>The team of whatever owns <paramref name="t"/> (<see cref="Team.Neutral"/> for none).</summary>
        public static Team TeamOf(Transform t)
        {
            var entity = t != null ? t.GetComponentInParent<GameEntity>() : null;
            return entity != null ? entity.Team : Team.Neutral;
        }
    }
}
