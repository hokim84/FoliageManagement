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

        // Standing and crouched (behind cover) hit volumes: height and middle above the feet.
        private const float StandingHeight = 1.65f, StandingCenter = 0.9f, CrouchedHeight = 1.0f, CrouchedCenter = 0.5f;
        private CapsuleCollider capsule;

        internal static PlayerProjectileTarget AddTo(Player player)
        {
            var target = new GameObject("Projectile Hitbox").AddComponent<PlayerProjectileTarget>();
            target.transform.SetParent(player.transform, false);
            target.player = player;
            target.capsule = target.GetComponent<CapsuleCollider>();
            target.capsule.isTrigger = true;
            target.capsule.radius = 0.36f;
            target.Crouch(false);
            return target;
        }

        /// <summary>Shrinks the hit volume to a crouching body (or back to a standing one).</summary>
        internal void Crouch(bool crouched)
        {
            capsule.height = crouched ? CrouchedHeight : StandingHeight;
            capsule.center = Vector3.up * (crouched ? CrouchedCenter : StandingCenter);
        }

        public void TakeDamage(in DamageInfo damage)
        {
            // ProjectileManager handles the impact effect for this hitbox.
        }
    }
}
