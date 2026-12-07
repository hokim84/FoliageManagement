using PWTA.MapTool;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A monster of a <see cref="MonsterDefinition"/>: a plain shape (cube, sphere, cylinder or capsule) that wanders at
    /// random for the player to shoot at. It walks only where the world's ground lets it (the grid's Character profile).
    /// When hit it flashes, squashes, is knocked back and runs away from the shooter; a round landing close by also makes
    /// it run. Spawned and ticked by <see cref="MonsterManager"/>, which it tells when it dies. Dead, it lies where it fell
    /// as a <see cref="MonsterWreck"/> until the wreck goes (<see cref="Vanish"/>); then it waits for its spawn point.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Monster : GameEntity, ITarget, INaviActor
    {
        [SerializeField, Min(0.1f)] private float maxHealth = 4;

        private Transform shape;
        private Material material;
        private Color color;
        private Vector3 baseScale;
        private float halfHeight;
        private MonsterBehavior behavior;
        private MapObjectIndex navigationObjects;
        private Vector2 navigationHalfExtents;
        private float navigationHeight;

        private Vector3 target;
        private bool hasTarget;
        private float waitUntil;
        private Vector3 fleeFrom;
        private float fleeUntil;
        private Vector3 knockback;
        private float knockbackStunUntil, actionLockUntil, knockbackLift, knockbackLiftVel, knockbackTilt;
        private Vector3 knockbackAxis = Vector3.right;
        private float flash, punch, spin, bobPhase;
        private const float KnockbackGravity = 22f;

        /// <summary>Hit points; rounds that passed through another enemy deal less than a whole point.</summary>
        public float Health { get; private set; }
        public float MaxHealth => maxHealth;
        public bool Alive => Health > 0;
        /// <summary>True while it runs from a shot.</summary>
        public bool Fleeing => World != null && World.Now < fleeUntil;
        /// <summary>True while movement and attacks are locked (e.g., during a synchronized melee kick wind-up).</summary>
        public bool IsActionLocked => Alive && World != null && World.Now < actionLockUntil;
        /// <summary>True while being pushed or stunned by <see cref="Knockback"/>.</summary>
        public bool IsKnockedBack => Alive && ((World != null && World.Now < knockbackStunUntil) || knockback.sqrMagnitude > 0.25f || knockbackLift > 0.005f);
        /// <summary>Current horizontal knockback velocity (m/s).</summary>
        public Vector3 KnockbackVelocity => knockback;
        /// <summary>The shape that carries the collider bullets hit.</summary>
        public Transform Shape => shape;
        public override Vector3 Center => behavior != null ? behavior.Center : shape != null ? shape.position : transform.position;
        public override Team Team => Team.Monster;
        /// <summary>Its kind: speeds and drops (null before it is built).</summary>
        public MonsterDefinition Definition { get; private set; }
        /// <summary>Ground velocity over the last tick (turrets lead their shots with it).</summary>
        public Vector3 Velocity { get; private set; }
        public Transform Body => transform;
        /// <summary>The spawn point that brought it (null: made directly, as tests do). Only it brings the monster back after it dies.</summary>
        public IMonsterSpawner Spawner { get; internal set; }
        /// <summary>What it leaves when it dies (set by <see cref="MonsterManager"/> when it makes the monster).</summary>
        public MonsterWreck Wreck { get; internal set; }
        /// <summary>Dead and its wreck gone: a spawn point may bring it back.</summary>
        public bool AwaitingRespawn => !Alive && !gameObject.activeSelf;

        MapNavKind INaviActor.NavKind => MapNavKind.Prop;
        MapNavShape INaviActor.NavShape => MapNavShape.Circle;
        Vector2 INaviActor.NavHalfExtents => navigationHalfExtents;
        float INaviActor.NavHeight => navigationHeight;
        Vector3 INaviActor.NavPosition => behavior != null ? behavior.Center : transform.position;
        float INaviActor.NavYaw => 0;

        internal void Build(MonsterDefinition kind, float health, Material template)
        {
            Definition = kind;
            maxHealth = Mathf.Max(0.1f, health);
            if (kind.BehaviorPrefab != null)
            {
                behavior = Instantiate(kind.BehaviorPrefab, transform, false);
                shape = behavior.transform;
                behavior.Bind(this);
                BindNavigationMarker();
                Revive();
                return;
            }
            PrimitiveType type = kind.PickShape();
            color = kind.PickTint();
            material = new Material(template) { color = color, hideFlags = HideFlags.DontSave };
            var part = GameObject.CreatePrimitive(type);
            part.name = type.ToString();
            shape = part.transform;
            shape.SetParent(transform, false);
            float size = Random.Range(kind.Size.x, Mathf.Max(kind.Size.x, kind.Size.y));
            baseScale = type == PrimitiveType.Capsule || type == PrimitiveType.Cylinder
                ? new Vector3(size * 0.8f, size * 0.6f, size * 0.8f) : Vector3.one * size;
            halfHeight = type == PrimitiveType.Capsule || type == PrimitiveType.Cylinder ? baseScale.y : baseScale.y * 0.5f;
            shape.localScale = baseScale;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            bobPhase = Random.value * 10;
            BindNavigationMarker();
            Revive();
        }

        private void BindNavigationMarker()
        {
            navigationObjects = World.Ground.Grid?.Objects;
            if (navigationObjects == null)
                return;
            // Keep the footprint stable as the primitive bobs or the robot animates.
            var collider = shape.GetComponentInChildren<Collider>();
            Vector3 extents = collider != null ? collider.bounds.extents : Vector3.zero;
            navigationHalfExtents = new Vector2(Mathf.Max(extents.x, extents.z), 0);
            navigationHeight = extents.y * 2;
        }

        private void UpdateNavigationMarker()
        {
            if (navigationObjects != null && Alive && isActiveAndEnabled)
                navigationObjects.UpdatePosition(this, blocksMovement: false);
        }

        private void OnEnable() => UpdateNavigationMarker();

        private void OnDisable() => RemoveNavigationMarker();

        private void RemoveNavigationMarker()
        {
            if (navigationObjects != null)
                navigationObjects.RemoveActor(this);
        }

        /// <summary>Full health, standing still, no reaction pending.</summary>
        internal void Revive()
        {
            Health = maxHealth;
            hasTarget = false;
            waitUntil = 0;
            fleeUntil = 0;
            knockback = Vector3.zero;
            knockbackStunUntil = 0;
            actionLockUntil = 0;
            knockbackLift = knockbackLiftVel = knockbackTilt = 0;
            Velocity = Vector3.zero;
            flash = punch = 0;
            if (Wreck != null)
                Wreck.Fall();
            gameObject.SetActive(true);
            Place(transform.position);
            if (behavior != null)
            {
                if (shape != null)
                {
                    shape.localPosition = Vector3.zero;
                    shape.localRotation = Quaternion.identity;
                }
                behavior.Revive();
            }
            else
                UpdateLook();
            UpdateNavigationMarker();
        }

        /// <summary>
        /// A round hit: damage, flash, squash, knockback along the shot, then run away from the shooter. At no health left it
        /// dies (its manager leaves it as a wreck holding loot).
        /// </summary>
        public void TakeDamage(in DamageInfo damage)
        {
            if (!Alive)
                return;
            ShowHit(damage);
            Health = Mathf.Max(0, Health - Mathf.Max(0, damage.Amount));
            if (Health < 1e-4f)
                Health = 0;
            flash = 1;
            punch = 1;
            var push = new Vector3(damage.Direction.x, 0, damage.Direction.z);
            knockback += (push.sqrMagnitude > 1e-6f ? push.normalized : Vector3.zero) * 7;
            Startle(damage.SourcePosition, 2.2f);
            if (!Alive)
            {
                RemoveNavigationMarker();
                if (World != null)
                    World.Monsters.Died(this, damage.Source);
            }
        }

        // The hitter's look on its kind's surface, where it was hit (out of the body if the hit has neither direction nor normal).
        private void ShowHit(in DamageInfo damage)
        {
            if (World == null)
                return;
            Impact impact = damage.Direction.sqrMagnitude > 1e-8f || damage.Normal.sqrMagnitude > 1e-8f
                ? damage.Impact
                : new Impact(damage.Point, damage.Point - Center, Vector3.zero);
            ImpactSet.Show(damage.Impacts, Definition != null ? Definition.Surface : null, World.Effects.Impacts, impact);
        }

        /// <summary>Dead: it falls broken where it is and stops (the wreck's look; the loot is the wreck's).</summary>
        internal void ShowWreck()
        {
            knockback = Vector3.zero;
            knockbackLift = knockbackLiftVel = knockbackTilt = 0;
            Velocity = Vector3.zero;
            hasTarget = false;
            if (behavior != null)
            {
                behavior.ShowWreck();
                return;
            }
            if (shape == null)
                return;
            // Toppled over on a random side, a little crushed, burnt dark.
            Vector3 side = Quaternion.Euler(0, Random.Range(0f, 360f), 0) * Vector3.right;
            shape.localRotation = Quaternion.AngleAxis(Random.Range(70f, 90f), side) * Quaternion.Euler(0, spin, 0);
            shape.localScale = Vector3.Scale(baseScale, new Vector3(1.1f, 0.8f, 1.1f));
            shape.localPosition = new Vector3(0, Mathf.Min(baseScale.x, baseScale.z) * 0.4f, 0);
            Color burnt = color * 0.22f;
            burnt.a = 1;
            material.color = burnt;
        }

        /// <summary>Its wreck went: it leaves the world until its spawn point brings it back (<see cref="Revive"/>).</summary>
        internal void Vanish()
        {
            if (!Alive)
                gameObject.SetActive(false);
        }

        /// <summary>
        /// Locks the monster's movement and actions for <paramref name="seconds"/> so synchronized animations (such as a
        /// melee kick wind-up) land cleanly before knockback triggers.
        /// </summary>
        public void LockAction(float seconds)
        {
            if (!Alive || World == null || seconds <= 0f)
                return;
            actionLockUntil = Mathf.Max(actionLockUntil, World.Now + seconds);
            hasTarget = false;
        }

        /// <summary>
        /// Knocks the monster back along <paramref name="direction"/> (ground plane) with initial speed
        /// <paramref name="force"/>, brief stun (<paramref name="stunSeconds"/>), and a visual arc lift
        /// (<paramref name="lift"/>). Reusable from melee kicks, explosions, or any knockback source.
        /// </summary>
        public void Knockback(Vector3 direction, float force, float stunSeconds = 0.35f, float lift = 0.35f)
        {
            if (!Alive || force <= 0f)
                return;
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            if (flat.sqrMagnitude <= 1e-6f)
                return;
            Vector3 dir = flat.normalized;
            knockback = Vector3.ClampMagnitude(knockback + dir * force, Mathf.Max(force, 20f));
            if (World != null && stunSeconds > 0f)
                knockbackStunUntil = Mathf.Max(knockbackStunUntil, World.Now + stunSeconds);
            if (lift > 0f)
                knockbackLiftVel = Mathf.Max(knockbackLiftVel, Mathf.Sqrt(2f * KnockbackGravity * lift));
            Vector3 axis = Vector3.Cross(Vector3.up, dir);
            if (axis.sqrMagnitude > 1e-6f)
                knockbackAxis = axis.normalized;
            knockbackTilt = Mathf.Clamp(knockbackTilt + Mathf.Min(28f, force * 2f), 0f, 32f);
            flash = 1f;
            punch = 1f;
            hasTarget = false;
        }

        /// <summary>Runs away from a point for a while (a shot that hit it or landed close by).</summary>
        public void Startle(Vector3 from, float seconds = 1.5f)
        {
            if (!Alive || World == null || behavior != null)
                return;
            fleeFrom = from;
            fleeUntil = Mathf.Max(fleeUntil, World.Now + seconds);
            hasTarget = false;
        }

        internal void Tick(float dt)
        {
            if (!Alive || World == null)
                return;
            WorldGround ground = World.Ground;
            Vector3 position = transform.position;
            Vector3 before = position;
            float now = World.Now;

            // Knockback first: it slides along the ground but never into blocked cells.
            if (knockback.sqrMagnitude > 0.01f)
            {
                Vector3 next = position + knockback * dt;
                if (ground.CanMove(position, next))
                    position = next;
                else
                    knockback = Vector3.zero;
                knockback *= Mathf.Exp(-5.5f * dt);
            }
            else
                knockback = Vector3.zero;

            if (knockbackLift > 0f || knockbackLiftVel > 0f)
            {
                knockbackLift += knockbackLiftVel * dt;
                knockbackLiftVel -= KnockbackGravity * dt;
                if (knockbackLift <= 0f)
                {
                    knockbackLift = 0f;
                    knockbackLiftVel = 0f;
                }
            }
            if (knockbackTilt > 0f)
                knockbackTilt = Mathf.MoveTowards(knockbackTilt, 0f, dt * 85f);

            bool stunned = now < knockbackStunUntil || now < actionLockUntil;

            if (behavior != null)
            {
                Place(position);
                if (!stunned)
                    behavior.Move(dt);
                Place(transform.position);
                ApplyBehaviorKnockbackVisual();
                Velocity = dt > 0 ? (transform.position - before) / dt : Vector3.zero;
                UpdateNavigationMarker();
                if (!stunned)
                    behavior.Act(dt);
                return;
            }

            bool fleeing = now < fleeUntil;
            if (!stunned)
            {
                if (!hasTarget && (fleeing || now >= waitUntil))
                    hasTarget = PickTarget(position, fleeing, out target);
                if (hasTarget)
                {
                    var flat = new Vector3(target.x - position.x, 0, target.z - position.z);
                    float distance = flat.magnitude;
                    float step = (fleeing ? Definition.FleeSpeed : Definition.WanderSpeed) * dt;
                    if (distance <= step || distance < 0.05f)
                    {
                        position = new Vector3(target.x, position.y, target.z);
                        hasTarget = false;
                        waitUntil = now + (fleeing ? 0 : Random.Range(0.4f, 2f));
                    }
                    else
                    {
                        Vector3 next = position + flat / distance * step;
                        if (ground.CanMove(position, next))
                            position = next;
                        else
                            hasTarget = false;
                        spin = Mathf.MoveTowardsAngle(spin, Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg, 360 * dt);
                    }
                }
            }
            Place(position);
            Velocity = dt > 0 ? (transform.position - before) / dt : Vector3.zero;
            flash = Mathf.MoveTowards(flash, 0, dt * 5);
            punch = Mathf.MoveTowards(punch, 0, dt * 4);
            bobPhase += dt * (fleeing ? 14 : 6);
            UpdateLook();
            UpdateNavigationMarker();
        }

        private void ApplyBehaviorKnockbackVisual()
        {
            if (shape == null)
                return;
            shape.localPosition = new Vector3(0f, knockbackLift, 0f);
            if (knockbackTilt > 0.05f)
            {
                Vector3 localAxis = transform.InverseTransformDirection(knockbackAxis);
                shape.localRotation = localAxis.sqrMagnitude > 1e-6f
                    ? Quaternion.AngleAxis(knockbackTilt, localAxis.normalized)
                    : Quaternion.identity;
            }
            else
                shape.localRotation = Quaternion.identity;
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
                if (World.Ground.CanMove(from, point))
                    return true;
            }
            point = from;
            return false;
        }

        private void Place(Vector3 position)
        {
            position.y = World != null ? World.Ground.Height(position) : position.y;
            transform.position = position;
        }

        private void UpdateLook()
        {
            if (shape == null)
                return;
            float bob = knockbackLift > 0.005f ? 0f : Mathf.Abs(Mathf.Sin(bobPhase)) * 0.12f;
            shape.localPosition = new Vector3(0, halfHeight + bob + knockbackLift, 0);
            Quaternion yawRot = Quaternion.Euler(0, spin, 0);
            if (knockbackTilt > 0.05f)
            {
                Vector3 localAxis = transform.InverseTransformDirection(knockbackAxis);
                shape.localRotation = (localAxis.sqrMagnitude > 1e-6f
                    ? Quaternion.AngleAxis(knockbackTilt, localAxis.normalized)
                    : Quaternion.identity) * yawRot;
            }
            else
                shape.localRotation = yawRot;
            // Squash on impact: wider and flatter, springing back.
            float squash = punch * Mathf.Cos(punch * 12) * 0.3f;
            shape.localScale = Vector3.Scale(baseScale, new Vector3(1 + squash, 1 - squash, 1 + squash));
            // Darker as health drops, white flash on a hit.
            Color hurt = Color.Lerp(color * 0.35f, color, Health / maxHealth);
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
