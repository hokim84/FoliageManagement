using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// What a <see cref="GunDefinition"/> fires: damage, how many enemies a round goes through, flight and look.
    /// Shared by every gun that uses the asset; each round in flight is a <see cref="Bullet"/>. The game only reads it;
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

        [Header("Look")]
        [SerializeField, ColorUsage(false, true), Tooltip("HDR emission of the round; values above 1 bloom.")]
        private Color emission = new Color(1f, 0.55f, 0.15f) * 8;
        [SerializeField, ColorUsage(false, true), Tooltip("HDR colour of the trail (additive) and of impact sparks.")]
        private Color trailColor = new Color(1f, 0.45f, 0.1f) * 3;
        [SerializeField, Min(0), Tooltip("Seconds a trail point lasts (0 turns trails off).")] private float trailTime = 0.06f;
        [SerializeField, Min(0.001f)] private float trailWidth = 0.028f;
        [SerializeField, Min(0.1f), Tooltip("Scale of the round's capsule (1 = Body Width wide, 60 cm long) and of its trail's width.")] private float size = 1;
        [SerializeField, Min(0.005f), Tooltip("Meters across the round's capsule at size 1 (its length stays 60 cm).")] private float bodyWidth = 0.035f;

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
        public Color Emission => emission;
        public Color TrailColor => trailColor;
        public float TrailTime { get => trailTime; internal set => trailTime = value; }
        public float TrailWidth => trailWidth;
        public float Size => size;
        public float BodyWidth => bodyWidth;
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
