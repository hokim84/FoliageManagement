using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// A plain shape (cube, sphere, cylinder or capsule) that wanders at random for the play tester to shoot at. It walks
    /// only where the navigation grid lets the Character profile go. When hit it flashes, squashes, is knocked back and runs
    /// away from the shooter; a bullet landing close by also makes it run. Driven by <see cref="MapPlayTesterCombat"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapTestEnemy : MonoBehaviour
    {
        public const float WanderSpeed = 2.4f, FleeSpeed = 5.5f;

        [SerializeField, Min(1)] private int maxHealth = 4;

        private MapPlayTesterCombat owner;
        private Transform shape;
        private Material material;
        private Color color;
        private Vector3 baseScale;
        private float halfHeight;

        private Vector3 target;
        private bool hasTarget;
        private float waitUntil;
        private Vector3 fleeFrom;
        private float fleeUntil;
        private Vector3 knockback;
        private float flash, punch, spin, bobPhase;

        public int Health { get; private set; }
        public int MaxHealth => maxHealth;
        public bool Alive => Health > 0;
        /// <summary>True while it runs from a shot.</summary>
        public bool Fleeing => owner != null && owner.Now < fleeUntil;
        /// <summary>The shape that carries the collider bullets hit.</summary>
        public Transform Shape => shape;
        public Vector3 Center => shape != null ? shape.position : transform.position;
        /// <summary>Ground velocity over the last tick (turrets lead their shots with it).</summary>
        public Vector3 Velocity { get; private set; }

        internal void Build(MapPlayTesterCombat combat, PrimitiveType type, Color tint, Material template, int health)
        {
            owner = combat;
            maxHealth = Mathf.Max(1, health);
            color = tint;
            material = new Material(template) { color = tint, hideFlags = HideFlags.DontSave };
            var part = GameObject.CreatePrimitive(type);
            part.name = type.ToString();
            shape = part.transform;
            shape.SetParent(transform, false);
            float size = Random.Range(0.8f, 1.2f);
            baseScale = type == PrimitiveType.Capsule || type == PrimitiveType.Cylinder
                ? new Vector3(size * 0.8f, size * 0.6f, size * 0.8f) : Vector3.one * size;
            halfHeight = type == PrimitiveType.Capsule || type == PrimitiveType.Cylinder ? baseScale.y : baseScale.y * 0.5f;
            shape.localScale = baseScale;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            bobPhase = Random.value * 10;
            Revive();
        }

        /// <summary>Full health, standing still, no reaction pending.</summary>
        internal void Revive()
        {
            Health = maxHealth;
            hasTarget = false;
            waitUntil = 0;
            fleeUntil = 0;
            knockback = Vector3.zero;
            Velocity = Vector3.zero;
            flash = punch = 0;
            gameObject.SetActive(true);
            Place(transform.position);
            UpdateLook();
        }

        /// <summary>A bullet hit: damage, flash, squash, knockback along the shot, then run away from the shooter.</summary>
        public void Hit(Vector3 direction, int damage, Vector3 shooter)
        {
            if (!Alive)
                return;
            Health = Mathf.Max(0, Health - Mathf.Max(1, damage));
            flash = 1;
            punch = 1;
            var push = new Vector3(direction.x, 0, direction.z);
            knockback += (push.sqrMagnitude > 1e-6f ? push.normalized : Vector3.zero) * 7;
            Startle(shooter, 2.2f);
        }

        /// <summary>Runs away from a point for a while (a shot that hit it or landed close by).</summary>
        public void Startle(Vector3 from, float seconds = 1.5f)
        {
            if (!Alive || owner == null)
                return;
            fleeFrom = from;
            fleeUntil = Mathf.Max(fleeUntil, owner.Now + seconds);
            hasTarget = false;
        }

        internal void Tick(float dt)
        {
            if (!Alive || owner == null)
                return;
            Vector3 position = transform.position;
            float now = owner.Now;

            // Knockback first: it slides along the ground but never into blocked cells.
            if (knockback.sqrMagnitude > 0.01f)
            {
                Vector3 next = position + knockback * dt;
                if (owner.CanMove(position, next))
                    position = next;
                else
                    knockback = Vector3.zero;
                knockback *= Mathf.Exp(-6 * dt);
            }

            bool fleeing = now < fleeUntil;
            if (!hasTarget && (fleeing || now >= waitUntil))
                hasTarget = PickTarget(position, fleeing, out target);
            if (hasTarget)
            {
                var flat = new Vector3(target.x - position.x, 0, target.z - position.z);
                float distance = flat.magnitude;
                float step = (fleeing ? FleeSpeed : WanderSpeed) * dt;
                if (distance <= step || distance < 0.05f)
                {
                    position = new Vector3(target.x, position.y, target.z);
                    hasTarget = false;
                    waitUntil = now + (fleeing ? 0 : Random.Range(0.4f, 2f));
                }
                else
                {
                    Vector3 next = position + flat / distance * step;
                    if (owner.CanMove(position, next))
                        position = next;
                    else
                        hasTarget = false;
                    spin = Mathf.MoveTowardsAngle(spin, Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg, 360 * dt);
                }
            }
            Vector3 before = transform.position;
            Place(position);
            Velocity = dt > 0 ? (transform.position - before) / dt : Vector3.zero;
            flash = Mathf.MoveTowards(flash, 0, dt * 5);
            punch = Mathf.MoveTowards(punch, 0, dt * 4);
            bobPhase += dt * (fleeing ? 14 : 6);
            UpdateLook();
        }

        // Wander: a random open point 3–8 m away in a straight line. Flee: away from the threat, turning aside if blocked.
        private bool PickTarget(Vector3 from, bool fleeing, out Vector3 point)
        {
            Vector3 away = new Vector3(from.x - fleeFrom.x, 0, from.z - fleeFrom.z);
            float awayYaw = away.sqrMagnitude > 1e-4f ? Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg : Random.Range(0f, 360f);
            for (int attempt = 0; attempt < 10; attempt++)
            {
                float yaw = fleeing ? awayYaw + Random.Range(-35f, 35f) * (1 + attempt * 0.4f) : Random.Range(0f, 360f);
                float distance = fleeing ? Random.Range(4f, 7f) : Random.Range(3f, 8f);
                point = from + Quaternion.Euler(0, yaw, 0) * Vector3.forward * distance;
                if (owner.CanMove(from, point))
                    return true;
            }
            point = from;
            return false;
        }

        private void Place(Vector3 position)
        {
            position.y = owner != null ? owner.GroundHeight(position) : position.y;
            transform.position = position;
        }

        private void UpdateLook()
        {
            if (shape == null)
                return;
            float bob = Mathf.Abs(Mathf.Sin(bobPhase)) * 0.12f;
            shape.localPosition = new Vector3(0, halfHeight + bob, 0);
            shape.localRotation = Quaternion.Euler(0, spin, 0);
            // Squash on impact: wider and flatter, springing back.
            float squash = punch * Mathf.Cos(punch * 12) * 0.3f;
            shape.localScale = Vector3.Scale(baseScale, new Vector3(1 + squash, 1 - squash, 1 + squash));
            // Darker as health drops, white flash on a hit.
            Color hurt = Color.Lerp(color * 0.35f, color, Health / (float)maxHealth);
            hurt.a = 1;
            material.color = Color.Lerp(hurt, Color.white, flash);
        }

        private void OnDestroy()
        {
            if (material != null)
            {
                if (Application.isPlaying) Destroy(material);
                else DestroyImmediate(material);
            }
        }
    }
}
