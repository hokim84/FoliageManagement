using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace PWTA.MapTool
{
    /// <summary>
    /// Shooting gallery for the play tester: bullets, the <see cref="MapTestEnemy"/> shapes that wander the map, impact
    /// sparks, death debris and respawns. Enemies move where the navigation grid lets the given profile go and spawn in
    /// the player's connected area. Everything advances in <see cref="Tick"/> (called from Update in Play mode, and by tests).
    /// </summary>
    public sealed class MapPlayTesterCombat : MonoBehaviour
    {
        public float bulletSpeed = 45;
        public float bulletRange = 70;
        public int damage = 1;
        [Tooltip("A bullet landing this close to an enemy makes it run.")]
        public float startleRadius = 4;
        public float respawnDelay = 3;
        public Vector2 spawnDistance = new Vector2(10, 30);
        [Header("Bullet look")]
        [ColorUsage(false, true), Tooltip("HDR emission of the bullet; values above 1 bloom.")]
        public Color bulletEmission = new Color(1f, 0.55f, 0.15f) * 8;
        [ColorUsage(false, true), Tooltip("HDR colour of the trail (additive) and of impact sparks.")]
        public Color trailColor = new Color(1f, 0.45f, 0.1f) * 3;
        [Min(0), Tooltip("Seconds a trail point lasts (0 turns trails off).")]
        public float trailTime = 0.12f;
        [Min(0.001f)] public float trailWidth = 0.07f;
        [Header("Foliage shock waves")]
        [Min(0), Tooltip("Every shot sets off a foliage shock wave at the shooter's position, like a middle click there "
            + "(0 turns it off). MapPlayTester copies its middle-click settings here.")]
        public float fireShock = FoliageShockwave.DefaultStrength;
        [Min(0.5f)] public float fireShockRadius = FoliageShockwave.DefaultRadius;
        [Min(0.1f)] public float fireShockSpeed = FoliageShockwave.DefaultSpeed;
        [Min(0), Tooltip("Fewest seconds between impact waves (firing starts one per shot).")]
        public float minWaveInterval = 0.25f;
        [Tooltip("Foliage shock wave strength at bullet impacts (0 turns it off).")]
        public float impactShock = 0.45f;

        private sealed class Bullet
        {
            public Transform view;
            public MeshRenderer mesh;
            public TrailRenderer trail;
            public Vector3 position, velocity;
            public float travelled, fadeUntil;
            // Who fired (null: the player) and where it stood, which enemies run from.
            public Transform shooter;
            public Vector3 shooterPosition;
        }
        private sealed class Debris { public Transform view; public Vector3 velocity, spinAxis; public float age; public Vector3 scale; }
        private sealed class Spark { public Transform view; public float age, size; }

        private readonly List<Bullet> bullets = new List<Bullet>();
        private readonly Stack<Bullet> bulletPool = new Stack<Bullet>();
        // Spent bullets whose trail is still fading out behind the impact.
        private readonly List<Bullet> fading = new List<Bullet>();
        private readonly List<Debris> debris = new List<Debris>();
        private readonly List<Spark> sparks = new List<Spark>();
        private float lastFireWave = float.NegativeInfinity, lastImpactWave = float.NegativeInfinity;
        private readonly List<MapTestEnemy> enemies = new List<MapTestEnemy>();
        private readonly List<(MapTestEnemy enemy, float at)> respawns = new List<(MapTestEnemy, float)>();
        private readonly List<Material> materials = new List<Material>();

        private Transform player;
        private MapNavigationGrid grid;
        private MapNavProfile profile;
        private Terrain terrain;
        private Material litTemplate, bulletMaterial, sparkMaterial, trailMaterial;

        public float Now { get; private set; }
        public int Shots { get; private set; }
        public int Hits { get; private set; }
        public int Kills { get; private set; }
        public IReadOnlyList<MapTestEnemy> Enemies => enemies;
        public int AliveCount { get { int n = 0; foreach (var e in enemies) if (e != null && e.Alive) n++; return n; } }
        public int BulletsInFlight => bullets.Count;
        /// <summary>An enemy died; the transform is the shooter passed to <see cref="Fire"/> (null for the player).</summary>
        public event Action<MapTestEnemy, Transform> EnemyKilled;
        /// <summary>Spent bullets whose trails have not faded yet.</summary>
        public int FadingTrails => fading.Count;
        /// <summary>Foliage shock waves started by shots and impacts (throttled by <see cref="minWaveInterval"/>).</summary>
        public int FoliageWaves { get; private set; }

        /// <summary>The player the enemies keep their distance from, and the grid and profile they walk by (both may be null).</summary>
        public void Setup(Transform playerTransform, MapNavigationGrid navigationGrid, MapNavProfile walkProfile, Terrain ground)
        {
            player = playerTransform;
            grid = navigationGrid;
            profile = walkProfile;
            terrain = ground;
            Material source = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultMaterial : null;
            litTemplate = Keep(source != null ? new Material(source) : new Material(Shader.Find("Standard")));
            bulletMaterial = Keep(new Material(litTemplate));
            bulletMaterial.color = new Color(1f, 0.8f, 0.4f);
            bulletMaterial.EnableKeyword("_EMISSION");
            bulletMaterial.SetColor("_EmissionColor", bulletEmission);
            bulletMaterial.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            trailMaterial = Keep(Additive(trailColor));
            sparkMaterial = Keep(Additive(trailColor * 1.5f));
        }

        // URP particle unlit shader set to additive blending, tinted with an HDR colour (vertex colours fade it).
        private static Material Additive(Color hdr)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null)
                return new Material(Shader.Find("Sprites/Default")) { color = hdr };
            var material = new Material(shader);
            material.SetFloat("_Surface", 1);
            material.SetFloat("_Blend", 2);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_ZWrite", 0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetColor("_BaseColor", hdr);
            return material;
        }

        /// <summary>Spawns enemies at random open spots of the player's area, <see cref="spawnDistance"/> away.</summary>
        public void SpawnEnemies(int count, int health = 4)
        {
            var shapes = new[] { PrimitiveType.Cube, PrimitiveType.Sphere, PrimitiveType.Cylinder, PrimitiveType.Capsule };
            for (int i = 0; i < count; i++)
            {
                var enemy = new GameObject($"Enemy {enemies.Count + 1}").AddComponent<MapTestEnemy>();
                enemy.transform.SetParent(transform, false);
                enemy.transform.position = SpawnPoint();
                Color tint = Color.HSVToRGB(Random.value, 0.65f, 0.9f);
                enemy.Build(this, shapes[Random.Range(0, shapes.Length)], tint, litTemplate, health);
                enemies.Add(enemy);
            }
        }

        /// <summary>
        /// Fires a bullet from <paramref name="origin"/> along <paramref name="direction"/>. <paramref name="shooter"/> is who
        /// fires (a turret); null means the player. Enemies run from the shooter, and the foliage wave starts where it stands.
        /// </summary>
        public void Fire(Vector3 origin, Vector3 direction, Transform shooter = null)
        {
            if (direction.sqrMagnitude < 1e-8f)
                return;
            Shots++;
            Bullet bullet = bulletPool.Count > 0 ? bulletPool.Pop() : NewBullet();
            Vector3 velocity = direction.normalized * bulletSpeed;
            bullet.view.SetPositionAndRotation(origin, Quaternion.LookRotation(velocity) * Quaternion.Euler(90, 0, 0));
            bullet.position = origin;
            bullet.velocity = velocity;
            bullet.travelled = 0;
            bullet.shooter = shooter;
            Transform source = shooter != null ? shooter : player;
            bullet.shooterPosition = source != null ? source.position : origin;
            bullet.mesh.enabled = true;
            bullet.view.gameObject.SetActive(true);
            bullet.trail.Clear(); // a pooled bullet must not streak from where it last landed
            bullet.trail.emitting = trailTime > 0;
            bullets.Add(bullet);
            FireWave(bullet.shooterPosition);
        }

        // The same wave as a middle click, centred where the shooter stands (below the muzzle when nobody does).
        private void FireWave(Vector3 at)
        {
            at.y = GroundHeight(at) + 0.5f;
            if (TryWave(ref lastFireWave, 0, at, fireShock, fireShockRadius, fireShockSpeed, FoliageShockwave.DefaultDecay))
                FoliageWaves++;
        }

        private bool TryWave(ref float last, float interval, Vector3 origin, float strength, float radius, float speed, float decay)
        {
            if (strength <= 0 || Now - last < interval)
                return false;
            last = Now;
            if (Application.isPlaying)
                FoliageShockwave.Trigger(origin, strength, radius, speed, decay);
            return true;
        }

        private Bullet NewBullet()
        {
            Transform view = MakeShape("Bullet", PrimitiveType.Capsule, bulletMaterial);
            view.localScale = new Vector3(0.09f, 0.3f, 0.09f);
            var trail = view.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = trailMaterial;
            trail.time = trailTime;
            trail.minVertexDistance = 0.1f;
            trail.widthMultiplier = trailWidth;
            trail.widthCurve = AnimationCurve.Linear(0, 1, 1, 0);
            trail.colorGradient = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                alphaKeys = new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) },
            };
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.autodestruct = false;
            return new Bullet { view = view, mesh = view.GetComponent<MeshRenderer>(), trail = trail };
        }

        // ------------------------------------------------------------------------------------------------- update

        private void Update()
        {
            if (Application.isPlaying)
                Tick(Mathf.Min(Time.deltaTime, 0.1f));
        }

        public void Tick(float dt)
        {
            Now += dt;
            Physics.SyncTransforms();
            StepBullets(dt);
            foreach (var enemy in enemies)
                if (enemy != null) enemy.Tick(dt);
            StepDebris(dt);
            StepSparks(dt);
            for (int i = fading.Count - 1; i >= 0; i--)
            {
                if (Now < fading[i].fadeUntil)
                    continue;
                fading[i].view.gameObject.SetActive(false);
                bulletPool.Push(fading[i]);
                fading.RemoveAt(i);
            }
            for (int i = respawns.Count - 1; i >= 0; i--)
            {
                if (Now < respawns[i].at)
                    continue;
                var enemy = respawns[i].enemy;
                respawns.RemoveAt(i);
                if (enemy == null)
                    continue;
                enemy.transform.position = SpawnPoint();
                enemy.Revive();
            }
        }

        private void StepBullets(float dt)
        {
            for (int i = bullets.Count - 1; i >= 0; i--)
            {
                var bullet = bullets[i];
                float step = bulletSpeed * dt;
                Vector3 direction = bullet.velocity / bulletSpeed;
                if (Physics.Raycast(bullet.position, direction, out RaycastHit hit, step, ~0, QueryTriggerInteraction.Ignore))
                {
                    bullet.view.position = hit.point; // the trail ends at the impact
                    Impact(bullet, hit);
                    Retire(i);
                    continue;
                }
                bullet.position += direction * step;
                bullet.travelled += step;
                bullet.view.position = bullet.position;
                if (bullet.travelled >= bulletRange)
                    Retire(i);
            }
        }

        private void Impact(Bullet bullet, RaycastHit hit)
        {
            Vector3 shooter = bullet.shooterPosition;
            var enemy = hit.collider.GetComponentInParent<MapTestEnemy>();
            AddSpark(hit.point, enemy != null ? 0.6f : 0.4f);
            if (enemy != null && enemy.Alive)
            {
                Hits++;
                enemy.Hit(bullet.velocity, damage, shooter);
                if (!enemy.Alive)
                    Die(enemy, bullet.shooter);
                return;
            }
            // A miss: enemies close to the impact run, and the foliage around it ripples.
            foreach (var other in enemies)
                if (other != null && other.Alive && (other.transform.position - hit.point).sqrMagnitude <= startleRadius * startleRadius)
                    other.Startle(shooter);
            if (TryWave(ref lastImpactWave, minWaveInterval, hit.point + Vector3.up * 0.3f, impactShock, 4, 18, 4))
                FoliageWaves++;
        }

        private void Die(MapTestEnemy enemy, Transform killer)
        {
            Kills++;
            EnemyKilled?.Invoke(enemy, killer);
            var renderer = enemy.Shape != null ? enemy.Shape.GetComponent<Renderer>() : null;
            Material material = renderer != null ? renderer.sharedMaterial : litTemplate;
            Vector3 center = enemy.Center;
            for (int i = 0; i < 10; i++)
            {
                var view = MakeShape("Debris", PrimitiveType.Cube, material);
                var scale = Vector3.one * Random.Range(0.12f, 0.28f);
                view.localScale = scale;
                view.position = center + Random.insideUnitSphere * 0.3f;
                var velocity = Random.insideUnitSphere * 4 + Vector3.up * Random.Range(3f, 6f);
                debris.Add(new Debris { view = view, velocity = velocity, spinAxis = Random.onUnitSphere, scale = scale });
            }
            AddSpark(center, 1.2f);
            enemy.gameObject.SetActive(false);
            respawns.Add((enemy, Now + respawnDelay));
        }

        private void StepDebris(float dt)
        {
            for (int i = debris.Count - 1; i >= 0; i--)
            {
                var piece = debris[i];
                piece.age += dt;
                piece.velocity += Physics.gravity * dt;
                Vector3 position = piece.view.position + piece.velocity * dt;
                float ground = GroundHeight(position) + piece.scale.y * 0.5f;
                if (position.y < ground)
                {
                    position.y = ground;
                    piece.velocity = new Vector3(piece.velocity.x * 0.5f, -piece.velocity.y * 0.3f, piece.velocity.z * 0.5f);
                }
                piece.view.position = position;
                piece.view.Rotate(piece.spinAxis, 540 * dt, Space.World);
                piece.view.localScale = piece.scale * Mathf.Clamp01((1.6f - piece.age) / 0.6f);
                if (piece.age >= 1.6f)
                {
                    Remove(piece.view.gameObject);
                    debris.RemoveAt(i);
                }
            }
        }

        private void AddSpark(Vector3 point, float size)
        {
            var view = MakeShape("Spark", PrimitiveType.Sphere, sparkMaterial);
            view.position = point;
            view.localScale = Vector3.one * 0.05f;
            sparks.Add(new Spark { view = view, size = size });
        }

        private void StepSparks(float dt)
        {
            for (int i = sparks.Count - 1; i >= 0; i--)
            {
                var spark = sparks[i];
                spark.age += dt;
                spark.view.localScale = Vector3.one * Mathf.Lerp(0.05f, spark.size, spark.age / 0.15f);
                if (spark.age >= 0.15f)
                {
                    Remove(spark.view.gameObject);
                    sparks.RemoveAt(i);
                }
            }
        }

        private void Retire(int index)
        {
            // The bullet disappears but stays active until its trail has faded behind it.
            var bullet = bullets[index];
            bullets.RemoveAt(index);
            bullet.mesh.enabled = false;
            bullet.trail.emitting = false;
            bullet.fadeUntil = Now + trailTime;
            fading.Add(bullet);
        }

        // ------------------------------------------------------------------------------------------------- ground

        /// <summary>A straight walk the enemies' profile allows (anything goes without a grid).</summary>
        public bool CanMove(Vector3 from, Vector3 to) => grid == null || grid.CanTraverse(profile, from, to);

        public float GroundHeight(Vector3 world)
        {
            if (grid != null)
                return grid.SampleHeight(world);
            return terrain != null ? terrain.SampleHeight(world) + terrain.GetPosition().y : world.y;
        }

        // A random open spot in the player's connected area, spawnDistance away from the player.
        private Vector3 SpawnPoint()
        {
            Vector3 center = player != null ? player.position : transform.position;
            Vector3 fallback = center;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                float yaw = Random.Range(0f, 360f), distance = Random.Range(spawnDistance.x, spawnDistance.y);
                Vector3 point = center + Quaternion.Euler(0, yaw, 0) * Vector3.forward * distance;
                if (grid == null)
                    return point;
                if (!grid.IsWalkable(profile, point))
                    continue;
                fallback = point;
                if (grid.AreaAt(profile, center) == 0 || grid.AreConnected(profile, center, point))
                    return point;
            }
            return fallback;
        }

        // ------------------------------------------------------------------------------------------------- objects

        private Transform MakeShape(string name, PrimitiveType type, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var collider = go.GetComponent<Collider>();
            if (Application.isPlaying) Destroy(collider); else DestroyImmediate(collider);
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        private Material Keep(Material material)
        {
            material.hideFlags = HideFlags.DontSave;
            materials.Add(material);
            return material;
        }

        private static void Remove(Object target)
        {
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        private void OnDestroy()
        {
            foreach (var material in materials)
                if (material != null) Remove(material);
        }
    }
}
