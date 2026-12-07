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
        [SerializeField, Tooltip("What a hit looks like on each surface (ground, props, targets). Empty: the bullet prefab's "
            + "spark colour everywhere.")]
        private ImpactSet impacts;

        [Header("Ricochet (acute grazing hits bounce off ground and enemies)")]
        [SerializeField, Min(0), Tooltip("Maximum times a round can ricochet (0 disables ricochet).")]
        private int maxRicochets = 2;
        [SerializeField, Range(0, 89), Tooltip("Grazing angle from surface (degrees) below which ricochet can occur. Smaller = more acute.")]
        private float ricochetMaxAngle = 50f;
        [SerializeField, Range(0, 1), Tooltip("Ricochet probability at a 0° grazing hit; falls off quadratically to 0 at Ricochet Max Angle.")]
        private float ricochetMaxChance = 0.425f;
        [SerializeField, Range(0.1f, 1f), Tooltip("Fraction of speed kept after each ricochet.")]
        private float ricochetSpeedKeep = 0.72f;
        [SerializeField, Range(0.1f, 1f), Tooltip("Fraction of damage kept after each ricochet.")]
        private float ricochetDamageKeep = 0.65f;
        [SerializeField, Range(0, 30), Tooltip("Random angular scatter (degrees) added to the reflected direction.")]
        private float ricochetSpread = 8f;

        public float Damage { get => damage; internal set => damage = value; }
        public int Penetration { get => penetration; internal set => penetration = value; }
        public float PenetrationDamageKeep { get => penetrationDamageKeep; internal set => penetrationDamageKeep = value; }
        /// <summary>Meters per second.</summary>
        public float Speed { get => speed; internal set => speed = value; }
        /// <summary>Meters a round flies before it disappears.</summary>
        public float Range { get => range; internal set => range = value; }
        public float ImpactShock { get => impactShock; internal set => impactShock = value; }
        public float StartleRadius { get => startleRadius; internal set => startleRadius = value; }
        /// <summary>What a hit looks like on each surface, or null (the bullet prefab's spark).</summary>
        public ImpactSet Impacts { get => impacts; internal set => impacts = value; }
        public int MaxRicochets { get => maxRicochets; internal set => maxRicochets = Mathf.Max(0, value); }
        public float RicochetMaxAngle { get => ricochetMaxAngle; internal set => ricochetMaxAngle = Mathf.Clamp(value, 0, 89); }
        public float RicochetMaxChance { get => ricochetMaxChance; internal set => ricochetMaxChance = Mathf.Clamp01(value); }
        public float RicochetSpeedKeep { get => ricochetSpeedKeep; internal set => ricochetSpeedKeep = Mathf.Clamp(value, 0.1f, 1f); }
        public float RicochetDamageKeep { get => ricochetDamageKeep; internal set => ricochetDamageKeep = Mathf.Clamp(value, 0.1f, 1f); }
        public float RicochetSpread { get => ricochetSpread; internal set => ricochetSpread = Mathf.Clamp(value, 0, 30); }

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
