using UnityEngine;
using UnityEngine.Rendering;

namespace PWTA.MapTool
{
    /// <summary>
    /// A fixed gun for the play tester's shooting gallery. It picks the nearest <see cref="MapTestEnemy"/> within
    /// <see cref="range"/> that it can see, turns its head (yaw) and barrel (pitch) toward where the enemy will be when the
    /// bullet arrives, and fires the play tester's bullets (<see cref="MapPlayTesterCombat.Fire"/>) once it is on target.
    /// A <see cref="MapNavActor"/> on the root puts it on the navigation grid in Play, so bodies walk around it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapTestTurret : MonoBehaviour
    {
        [SerializeField, Tooltip("Turns left and right (yaw).")] private Transform head;
        [SerializeField, Tooltip("Tilts up and down (pitch); a child of the head.")] private Transform barrel;
        [SerializeField, Tooltip("Where bullets leave; a child of the barrel, just past its tip.")] private Transform muzzle;
        [Min(1), Tooltip("Meters, measured on the ground from the turret to the enemy.")]
        public float range = 50;
        [Min(0.02f)] public float fireInterval = 0.3f;
        [Min(1), Tooltip("Degrees per second, for both yaw and pitch.")]
        public float turnSpeed = 180;
        [Tooltip("Lowest and highest barrel pitch, degrees.")]
        public Vector2 pitchLimits = new Vector2(-10, 45);
        [Min(0.1f), Tooltip("Fires when the barrel points within this many degrees of the aim point.")]
        public float aimTolerance = 2;
        [Min(0), Tooltip("Degrees per second the head sweeps while it has no target.")]
        public float idleSweepSpeed = 20;

        private static readonly RaycastHit[] hits = new RaycastHit[16];
        private MapPlayTesterCombat combat;
        private float yaw, pitch, cooldown;
        private bool initialised;

        /// <summary>The enemy it is tracking, or null.</summary>
        public MapTestEnemy Target { get; private set; }
        public int Shots { get; private set; }
        /// <summary>Enemies its own bullets killed.</summary>
        public int Kills { get; private set; }
        /// <summary>True when the barrel points at the target's lead point within <see cref="aimTolerance"/>.</summary>
        public bool OnTarget { get; private set; }
        public Transform Muzzle => muzzle;
        public MapPlayTesterCombat Combat => combat;

        /// <summary>Uses this combat for enemies and bullets (found in the scene when not set).</summary>
        public void Bind(MapPlayTesterCombat target)
        {
            if (combat == target)
                return;
            if (combat != null)
                combat.EnemyKilled -= OnEnemyKilled;
            combat = target;
            Target = null;
            if (combat != null)
                combat.EnemyKilled += OnEnemyKilled;
        }

        private void OnEnemyKilled(MapTestEnemy enemy, Transform killer)
        {
            if (killer == transform)
                Kills++;
        }

        private void OnDestroy() => Bind(null);

        private void Update()
        {
            if (Application.isPlaying)
                Tick(Mathf.Min(Time.deltaTime, 0.1f));
        }

        public void Tick(float dt)
        {
            if (head == null || barrel == null || muzzle == null)
                return;
            if (!initialised)
            {
                yaw = head.eulerAngles.y;
                pitch = 0;
                initialised = true;
            }
            if (combat == null)
            {
                var found = FindAnyObjectByType<MapPlayTesterCombat>();
                if (found != null)
                    Bind(found);
            }
            cooldown -= dt;
            OnTarget = false;
            if (combat != null && !CanEngage(Target))
                Target = FindTarget();
            if (Target != null)
            {
                Vector3 point = LeadPoint(Target);
                Vector3 dir = point - barrel.position;
                float wantYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                float wantPitch = Mathf.Clamp(Mathf.Atan2(dir.y, new Vector2(dir.x, dir.z).magnitude) * Mathf.Rad2Deg, pitchLimits.x, pitchLimits.y);
                yaw = Mathf.MoveTowardsAngle(yaw, wantYaw, turnSpeed * dt);
                pitch = Mathf.MoveTowards(pitch, wantPitch, turnSpeed * dt);
                Apply();
                Vector3 shot = point - muzzle.position;
                OnTarget = Vector3.Angle(barrel.forward, shot) <= aimTolerance;
                if (OnTarget && cooldown <= 0)
                {
                    combat.Fire(muzzle.position, shot, transform);
                    Shots++;
                    cooldown = fireInterval;
                }
            }
            else
            {
                yaw += idleSweepSpeed * dt;
                pitch = Mathf.MoveTowards(pitch, 0, turnSpeed * 0.25f * dt);
                Apply();
            }
        }

        private void Apply()
        {
            head.rotation = Quaternion.Euler(0, yaw, 0);
            barrel.localRotation = Quaternion.Euler(-pitch, 0, 0);
        }

        // Alive, within range on the ground, and the first thing (not the turret itself) on the line to its middle.
        private bool CanEngage(MapTestEnemy enemy)
        {
            if (enemy == null || !enemy.Alive || !enemy.gameObject.activeInHierarchy)
                return false;
            Vector3 offset = enemy.transform.position - transform.position;
            if (offset.x * offset.x + offset.z * offset.z > range * range)
                return false;
            return FirstHit(muzzle.position, enemy.Center, out RaycastHit hit) && hit.collider.GetComponentInParent<MapTestEnemy>() == enemy;
        }

        private MapTestEnemy FindTarget()
        {
            MapTestEnemy best = null;
            float bestDistance = float.MaxValue;
            foreach (var enemy in combat.Enemies)
            {
                if (enemy == null || !enemy.Alive)
                    continue;
                float distance = (enemy.transform.position - transform.position).sqrMagnitude;
                if (distance < bestDistance && CanEngage(enemy))
                {
                    best = enemy;
                    bestDistance = distance;
                }
            }
            return best;
        }

        // Where the enemy will be when a bullet from the muzzle gets there, if it keeps its velocity.
        private Vector3 LeadPoint(MapTestEnemy enemy)
        {
            Vector3 point = enemy.Center;
            float speed = Mathf.Max(combat.bulletSpeed, 1);
            for (int i = 0; i < 2; i++)
                point = enemy.Center + enemy.Velocity * (Vector3.Distance(muzzle.position, point) / speed);
            return point;
        }

        // Nearest hit on the segment, skipping the turret's own colliders.
        private bool FirstHit(Vector3 from, Vector3 to, out RaycastHit nearest)
        {
            nearest = default;
            Vector3 dir = to - from;
            float length = dir.magnitude;
            if (length < 1e-4f)
                return false;
            int count = Physics.RaycastNonAlloc(from, dir / length, hits, length + 0.5f, ~0, QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider.transform.IsChildOf(transform))
                    continue;
                if (!found || hits[i].distance < nearest.distance)
                {
                    nearest = hits[i];
                    found = true;
                }
            }
            return found;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.8f);
            const int segments = 64;
            Vector3 center = transform.position + Vector3.up * 0.2f, previous = center + Vector3.forward * range;
            for (int i = 1; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                Vector3 next = center + new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)) * range;
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }

        // ------------------------------------------------------------------------------------------------- building

        /// <summary>
        /// Builds a turret from primitives at <paramref name="position"/> (on the ground) facing <paramref name="facing"/>
        /// degrees: a base, a pillar up to <paramref name="mountHeight"/> when that is above the base, a head that turns, a
        /// barrel that tilts and a muzzle point. Raise the mount to see over a crest. Colliders stay on. In the editor the two
        /// materials are saved with the scene.
        /// </summary>
        public static MapTestTurret Create(Vector3 position, float facing, Transform parent = null, string name = "Turret",
            float mountHeight = 0.8f)
        {
            var root = new GameObject(name);
            if (parent != null)
                root.transform.SetParent(parent, true);
            root.transform.SetPositionAndRotation(position, Quaternion.Euler(0, facing, 0));
            Material body = NewMaterial("Turret Body", new Color(0.33f, 0.38f, 0.24f));
            Material dark = NewMaterial("Turret Metal", new Color(0.1f, 0.1f, 0.11f));

            const float baseHeight = 0.8f;
            mountHeight = Mathf.Max(mountHeight, baseHeight);
            Part("Base", PrimitiveType.Cylinder, root.transform, new Vector3(0, baseHeight / 2, 0), new Vector3(1.4f, baseHeight / 2, 1.4f), body);
            if (mountHeight > baseHeight + 0.05f)
                Part("Pillar", PrimitiveType.Cylinder, root.transform, new Vector3(0, (baseHeight + mountHeight) / 2, 0),
                    new Vector3(0.6f, (mountHeight - baseHeight) / 2, 0.6f), dark);
            var head = new GameObject("Head").transform;
            head.SetParent(root.transform, false);
            head.localPosition = new Vector3(0, mountHeight, 0);
            Part("Housing", PrimitiveType.Cube, head, new Vector3(0, 0.3f, -0.05f), new Vector3(1.0f, 0.6f, 1.1f), body);
            var barrel = new GameObject("Barrel").transform;
            barrel.SetParent(head, false);
            barrel.localPosition = new Vector3(0, 0.35f, 0.45f);
            Part("Gun", PrimitiveType.Cylinder, barrel, new Vector3(0, 0, 0.6f), new Vector3(0.16f, 0.6f, 0.16f), dark, new Vector3(90, 0, 0));
            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(barrel, false);
            muzzle.localPosition = new Vector3(0, 0, 1.3f);

            var turret = root.AddComponent<MapTestTurret>();
            turret.head = head;
            turret.barrel = barrel;
            turret.muzzle = muzzle;
            var actor = root.AddComponent<MapNavActor>();
            actor.Kind = MapNavKind.Prop;
            actor.Shape = MapNavShape.Box;
            actor.Size = new Vector2(1.6f, 1.6f);
            actor.Height = mountHeight + 0.7f;
            return turret;
        }

        private static Material NewMaterial(string name, Color color)
        {
            Material source = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultMaterial : null;
            var material = source != null ? new Material(source) : new Material(Shader.Find("Standard"));
            material.name = name;
            material.color = color;
            return material;
        }

        private static void Part(string name, PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material, Vector3 euler = default)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = Quaternion.Euler(euler);
            part.transform.localScale = scale;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
