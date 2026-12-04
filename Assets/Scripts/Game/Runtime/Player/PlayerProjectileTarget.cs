using UnityEngine;

namespace PWTA.Game
{
    /// <summary>A projectile hitbox that leaves cursor picking and movement to the player's existing ground queries.</summary>
    [RequireComponent(typeof(CapsuleCollider))]
    internal sealed class PlayerProjectileTarget : MonoBehaviour, IDamageable
    {
        private Player player;
        public Team Team => player.Team;
        public bool Alive => player != null && player.isActiveAndEnabled;
        public Vector3 Center => player.Center;

        internal static void AddTo(Player player)
        {
            var target = new GameObject("Projectile Hitbox").AddComponent<PlayerProjectileTarget>();
            target.transform.SetParent(player.transform, false);
            target.player = player;
            var collider = target.GetComponent<CapsuleCollider>();
            collider.isTrigger = true;
            collider.height = 1.65f;
            collider.radius = 0.36f;
            collider.center = Vector3.up * 0.9f;
        }

        public void TakeDamage(in DamageInfo damage)
        {
            // ProjectileManager handles the impact effect for this hitbox.
        }
    }
}
