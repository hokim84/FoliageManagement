using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A kind of monster: how tough and fast it is, what it looks like, and what it drops when killed. The
    /// <see cref="GameWorld"/> spawns its kinds at random (Monster Settings). The game only reads it; setup code (editor,
    /// tests) may change it through the internal setters.
    /// </summary>
    [CreateAssetMenu(menuName = "Planting Day/Monster", fileName = "Monster")]
    public sealed class MonsterDefinition : ScriptableObject
    {
        [SerializeField, Min(0.1f)] private float health = 4;
        [SerializeField, Min(0), Tooltip("Meters per second while it wanders.")] private float wanderSpeed = 2.4f;
        [SerializeField, Min(0), Tooltip("Meters per second while it runs from a shot.")] private float fleeSpeed = 5.5f;
        [SerializeField, Tooltip("Optional prefab with its own movement and appearance. Empty: a test shape.")]
        private MonsterBehavior behaviorPrefab;
        [SerializeField, Tooltip("Shapes picked at random for each monster.")]
        private PrimitiveType[] shapes = { PrimitiveType.Cube, PrimitiveType.Sphere, PrimitiveType.Cylinder, PrimitiveType.Capsule };
        [SerializeField, Tooltip("Smallest and largest size (1: a 1 m cube).")] private Vector2 size = new Vector2(0.8f, 1.2f);
        [SerializeField, Range(0, 1), Tooltip("Saturation of the random tint (0: grey).")] private float tintSaturation = 0.65f;
        [SerializeField, Range(0, 1), Tooltip("Brightness of the random tint.")] private float tintValue = 0.9f;
        [Header("Hit")]
        [SerializeField, Tooltip("What its body is made of: a hit shows the hitter's look on this surface (a kick: the "
            + "surface's default). Empty: the hitter's default look.")]
        private SurfaceDefinition surface;
        [Header("Drops")]
        [SerializeField, Tooltip("Kinds a kill drops, by their drop weight. Empty: a default coin.")] private ItemDefinition[] drops = new ItemDefinition[0];
        [SerializeField, Tooltip("Items per kill: at least x, at most y (0, 0: none).")] private Vector2Int dropsPerKill = new Vector2Int(2, 4);

        public float Health { get => health; internal set => health = value; }
        public float WanderSpeed => wanderSpeed;
        public float FleeSpeed => fleeSpeed;
        public MonsterBehavior BehaviorPrefab => behaviorPrefab;
        /// <summary>What its body is made of (<see cref="ImpactSet.Show"/>), or null.</summary>
        public SurfaceDefinition Surface { get => surface; internal set => surface = value; }
        /// <summary>Smallest and largest size.</summary>
        public Vector2 Size => size;
        /// <summary>Kinds a kill drops, by their drop weight.</summary>
        public IReadOnlyList<ItemDefinition> Drops => drops;
        /// <summary>Items per kill: at least x, at most y.</summary>
        public Vector2Int DropsPerKill { get => dropsPerKill; internal set => dropsPerKill = value; }

        /// <summary>Replaces the drop table (setup code).</summary>
        internal void SetDrops(params ItemDefinition[] kinds) => drops = kinds ?? new ItemDefinition[0];

        /// <summary>How many items one kill drops (random within <see cref="DropsPerKill"/>).</summary>
        public int RollDrops() =>
            dropsPerKill.y > 0 ? Random.Range(Mathf.Max(0, dropsPerKill.x), Mathf.Max(dropsPerKill.x, dropsPerKill.y) + 1) : 0;

        public PrimitiveType PickShape() => shapes != null && shapes.Length > 0 ? shapes[Random.Range(0, shapes.Length)] : PrimitiveType.Cube;

        public Color PickTint() => Color.HSVToRGB(Random.value, tintSaturation, tintValue);

        /// <summary>A runtime monster kind with the defaults (not saved).</summary>
        public static MonsterDefinition CreateDefault()
        {
            var kind = CreateInstance<MonsterDefinition>();
            kind.name = "Test Shape";
            kind.hideFlags = HideFlags.DontSave;
            return kind;
        }
    }
}
