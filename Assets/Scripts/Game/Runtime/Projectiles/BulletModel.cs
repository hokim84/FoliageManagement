using UnityEngine;
using UnityEngine.Rendering;

namespace PWTA.Game
{
    /// <summary>
    /// The root of a bullet prefab: how a round looks (its <see cref="Body"/> and <see cref="Trail"/>, with the materials and
    /// sizes set on them, and the colour of its impact <see cref="SparkColor"/>) and what it does (<see cref="Definition"/>:
    /// damage, flight, impact). The prefab faces +Z, the way the round flies, and has no colliders. Carriers choose the bullet
    /// prefab they fire (<see cref="HeldGun"/>, <see cref="Turret"/>, the robot); <see cref="ProjectileManager"/> pools copies
    /// of it, each flown by a <see cref="Bullet"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BulletModel : MonoBehaviour
    {
        [SerializeField, Tooltip("Damage, penetration, speed, range and impact. Empty: a default 1-damage round.")]
        private ProjectileDefinition definition;
        [SerializeField, Tooltip("The round's visible body: hidden when it lands, while its trail fades. Optional.")]
        private Renderer body;
        [SerializeField, Tooltip("Streak behind the round; its Time is how long the streak lingers. Optional.")]
        private TrailRenderer trail;
        [SerializeField, ColorUsage(false, true), Tooltip("HDR colour of the sparks where a round hits.")]
        private Color sparkColor = new Color(1f, 0.45f, 0.1f) * 4.5f;

        private ProjectileDefinition fallback;

        /// <summary>The round's specs, or a default round when none is set.</summary>
        public ProjectileDefinition Definition =>
            definition != null ? definition : fallback != null ? fallback : fallback = ProjectileDefinition.CreateDefault();
        public Renderer Body => body;
        public TrailRenderer Trail => trail;
        public Color SparkColor => sparkColor;
        /// <summary>Seconds the trail lingers after the round lands (0 without a trail).</summary>
        public float TrailTime => trail != null ? trail.time : 0;

        /// <summary>Sets every part at once (setup code, tests).</summary>
        internal void Configure(ProjectileDefinition newDefinition, Renderer newBody, TrailRenderer newTrail, Color newSparkColor)
        {
            definition = newDefinition;
            body = newBody;
            trail = newTrail;
            sparkColor = newSparkColor;
        }

        /// <summary>
        /// Builds a bullet: a capsule body <paramref name="bodyWidth"/> across and <paramref name="bodyLength"/> long along +Z,
        /// and a trail <paramref name="trailWidth"/> wide that lasts <paramref name="trailTime"/> seconds (none at 0). For the
        /// default bullet and for making bullet prefabs.
        /// </summary>
        public static BulletModel Create(string name, ProjectileDefinition definition, Material bodyMaterial, Material trailMaterial,
            Color sparkColor, float bodyWidth = 0.035f, float bodyLength = 0.6f, float trailTime = 0.06f, float trailWidth = 0.028f,
            Transform parent = null)
        {
            var root = new GameObject(name);
            if (parent != null)
                root.transform.SetParent(parent, false);
            var shape = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            shape.name = "Body";
            GameWorld.Remove(shape.GetComponent<Collider>());
            shape.transform.SetParent(root.transform, false);
            shape.transform.localRotation = Quaternion.Euler(90, 0, 0); // the capsule's axis along +Z
            shape.transform.localScale = new Vector3(bodyWidth, bodyLength / 2, bodyWidth); // the mesh is 1 m across, 2 m long
            var renderer = shape.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = bodyMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            TrailRenderer streak = null;
            if (trailTime > 0)
            {
                streak = root.AddComponent<TrailRenderer>();
                streak.sharedMaterial = trailMaterial;
                streak.time = trailTime;
                streak.widthMultiplier = trailWidth;
                streak.minVertexDistance = 0.1f;
                streak.widthCurve = AnimationCurve.Linear(0, 1, 1, 0);
                streak.colorGradient = new Gradient
                {
                    colorKeys = new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                    alphaKeys = new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) },
                };
                streak.shadowCastingMode = ShadowCastingMode.Off;
                streak.receiveShadows = false;
                streak.autodestruct = false;
            }

            var model = root.AddComponent<BulletModel>();
            model.Configure(definition, renderer, streak, sparkColor);
            return model;
        }

        private void OnDestroy()
        {
            if (fallback != null)
                GameWorld.Remove(fallback);
        }
    }
}
