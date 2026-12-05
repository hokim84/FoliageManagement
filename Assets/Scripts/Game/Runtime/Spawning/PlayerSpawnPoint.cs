using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Where the local player comes into the world: when Play starts, the world's <see cref="CharacterManager"/> makes a copy
    /// of <see cref="Prefab"/> here, facing this object's forward, and adds it as the local player. The copy goes under this
    /// object's parent, so it stands on the same map. The player's own spawn (where R takes it back) is then this point.
    /// A scene that still has a player placed in it keeps that one and brings none (older maps).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerSpawnPoint : MonoBehaviour
    {
        [SerializeField, Tooltip("The player prefab brought in here when Play starts (its body, weapon and settings).")]
        private Player player;

        /// <summary>The player prefab this point brings.</summary>
        public Player Prefab => player;

        /// <summary>Sets the prefab (setup code, tests).</summary>
        internal void Configure(Player prefab) => player = prefab;

        /// <summary>
        /// A copy of <see cref="Prefab"/> at this point, facing its forward (yaw only), under the point's parent, added to
        /// <paramref name="world"/>'s characters. Null, with a warning, when the point has no prefab.
        /// </summary>
        public Player Spawn(GameWorld world)
        {
            if (player == null)
            {
                Debug.LogWarning($"Player Spawn Point '{name}' has no player prefab: no player was brought in.", this);
                return null;
            }
            Quaternion facing = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            Player spawned = Instantiate(player, transform.position, facing, transform.parent);
            spawned.name = player.name;
            world.Characters.Add(spawned);
            return spawned;
        }

        private void OnDrawGizmos()
        {
            // A body-sized column and an arrow along the way the player will face.
            Vector3 feet = transform.position;
            Vector3 ahead = Quaternion.Euler(0, transform.eulerAngles.y, 0) * Vector3.forward;
            Gizmos.color = new Color(0.25f, 0.8f, 1f, 0.9f);
            Gizmos.DrawWireCube(feet + Vector3.up * 0.9f, new Vector3(0.6f, 1.8f, 0.6f));
            Gizmos.DrawLine(feet + Vector3.up * 0.05f, feet + Vector3.up * 0.05f + ahead * 1.2f);
            Gizmos.DrawLine(feet + Vector3.up * 0.05f + ahead * 1.2f, feet + Vector3.up * 0.05f + Quaternion.Euler(0, 150, 0) * ahead * 0.4f + ahead * 1.2f);
            Gizmos.DrawLine(feet + Vector3.up * 0.05f + ahead * 1.2f, feet + Vector3.up * 0.05f + Quaternion.Euler(0, -150, 0) * ahead * 0.4f + ahead * 1.2f);
        }
    }
}
