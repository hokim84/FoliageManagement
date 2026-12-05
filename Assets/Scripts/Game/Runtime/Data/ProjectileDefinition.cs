using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// What a round does: damage, how many enemies it goes through, its flight and its impact. A bullet prefab
    /// (<see cref="BulletModel"/>) names it and holds the look; each round in flight is a <see cref="Bullet"/>. The game only reads it;
    /// setup code (editor, tests) may change it through the internal setters.
    /// </summary>
    [CreateAssetMenu(menuName = "Planting Day/Projectile", fileName = "Projectile")]
    public sealed class ProjectileDefinition : ScriptableObject
    {
        [Header("Damage")]
        [SerializeField, Min(0)] private float damage = 1;
        [SerializeField, Min(0), Tooltip("Enemies a round passes through after the first (0 stops at the first). Ground, buildings and "
            + "other solid things always stop it.")]
        private int penetration;
        [SerializeField, Range(0, 1), Tooltip("Share of the damage left after each enemy it passes through.")]
        private float penetrationDamageKeep = 0.6f;

        [Header("Flight")]
        [SerializeField, Min(1), Tooltip("Meters per second.")] private float speed = 45;
        [SerializeField, Min(1), Tooltip("Meters a round flies before it disappears.")] private float range = 70;

        [Header("Impact")]
        [SerializeField, Min(0), Tooltip("Foliage shock wave strength where a round hits something that is not an enemy (0: none).")]
        private float impactShock = 0.45f;
        [SerializeField, Min(0), Tooltip("A round landing this close to an enemy makes it run.")]
        private float startleRadius = 4;

        public float Damage { get => damage; internal set => damage = value; }
        public int Penetration { get => penetration; internal set => penetration = value; }
        public float PenetrationDamageKeep { get => penetrationDamageKeep; internal set => penetrationDamageKeep = value; }
        /// <summary>Meters per second.</summary>
        public float Speed { get => speed; internal set => speed = value; }
        /// <summary>Meters a round flies before it disappears.</summary>
        public float Range { get => range; internal set => range = value; }
        public float ImpactShock { get => impactShock; internal set => impactShock = value; }
        public float StartleRadius { get => startleRadius; internal set => startleRadius = value; }

        /// <summary>A runtime round with the defaults above, for guns without an asset (not saved).</summary>
        public static ProjectileDefinition CreateDefault()
        {
            var projectile = CreateInstance<ProjectileDefinition>();
            projectile.name = "Default Bullet";
            projectile.hideFlags = HideFlags.DontSave;
            return projectile;
        }
    }
}
