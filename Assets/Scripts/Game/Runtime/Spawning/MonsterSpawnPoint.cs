using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A place on the map that brings monsters: it picks a kind by weight (<see cref="Kinds"/>; empty: the world's Monster
    /// Settings kinds), puts it on open ground somewhere in its rectangle (<see cref="Area"/>: <see cref="Size"/> round the
    /// object, turned with it), and keeps to its <see cref="SpawnSchedule"/>: a few at once, then one every interval while
    /// fewer than its maximum live, up to a total, and only while the player is within its activation radius.
    /// <para>
    /// It joins the scene's world's <see cref="SpawnManager"/> on Start (<see cref="Join"/> for tests), which ticks it. Its
    /// monsters are its own: when one dies the world does not bring it back; the point does, by its schedule, reusing the
    /// body once its wreck is gone (a wreck still standing does not count as alive). Spawn points are the only source of
    /// monsters: a scene without one has none.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MonsterSpawnPoint : MonoBehaviour, IMonsterSpawner
    {
        private const int PlaceAttempts = 12;

        [Header("What")]
        [SerializeField, Tooltip("Kinds this point brings, picked by weight. Empty: the Game World's Monster Settings kinds.")]
        private SpawnKind[] kinds = new SpawnKind[0];
        [Header("Where")]
        [SerializeField, Tooltip("Meters: the rectangle round this object (x across, y along its forward) where monsters appear. "
            + "Drag its edges in the Scene view.")]
        private Vector2 size = new Vector2(6, 6);
        [Header("How often")]
        [SerializeField, Min(0), Tooltip("Monsters brought at once when the point first becomes active (no more than Max Alive).")]
        private int initialCount = 2;
        [SerializeField, Min(0.1f), Tooltip("Seconds between monsters while fewer than Max Alive live. The clock starts when a place opens.")]
        private float interval = 5;
        [SerializeField, Min(1), Tooltip("Most of this point's monsters alive at once.")]
        private int maxAlive = 4;
        [SerializeField, Min(0), Tooltip("Most monsters this point ever brings. 0: no limit.")]
        private int totalLimit;
        [SerializeField, Min(0), Tooltip("Meters: the point only brings monsters (and its clock only runs) while the player is this "
            + "close. 0: always.")]
        private float activationRadius;

        private readonly List<Monster> monsters = new List<Monster>();
        private SpawnSchedule schedule;
        private GameWorld world;

        public IReadOnlyList<SpawnKind> Kinds => kinds;
        public Vector2 Size => size;
        public int InitialCount => initialCount;
        public float Interval => interval;
        public int MaxAlive => maxAlive;
        public int TotalLimit => totalLimit;
        public float ActivationRadius => activationRadius;
        /// <summary>Where monsters appear, as the object stands now.</summary>
        public SpawnArea Area => new SpawnArea(transform.position, size, transform.eulerAngles.y);
        /// <summary>Every monster this point has brought (dead ones wait to be brought back).</summary>
        public IReadOnlyList<Monster> Monsters => monsters;
        public int AliveCount
        {
            get
            {
                int alive = 0;
                foreach (var monster in monsters)
                    if (monster != null && monster.Alive)
                        alive++;
                return alive;
            }
        }
        /// <summary>Monsters brought so far (respawns included).</summary>
        public int TotalSpawned => schedule?.Spawned ?? 0;

        /// <summary>Sets every option at once (setup code, tests) and starts the schedule over.</summary>
        internal void Configure(SpawnKind[] newKinds, Vector2 newSize, int initial, float seconds, int most, int limit = 0, float radius = 0)
        {
            kinds = newKinds ?? new SpawnKind[0];
            size = newSize;
            initialCount = initial;
            interval = seconds;
            maxAlive = most;
            totalLimit = limit;
            activationRadius = radius;
            OnValidate();
            schedule = null;
        }

        /// <summary>Puts the point in <paramref name="target"/>'s spawns (leaving any other world's).</summary>
        public void Join(GameWorld target)
        {
            if (world == target)
                return;
            Leave();
            world = target;
            world?.Spawns?.Add(this);
        }

        private void Leave()
        {
            if (world != null && world.Spawns != null)
                world.Spawns.Remove(this);
            world = null;
        }

        private void Start()
        {
            if (world == null)
                Join(GameWorld.Find());
        }

        private void OnDestroy() => Leave();

        private void OnValidate()
        {
            size = new Vector2(Mathf.Max(0.5f, Mathf.Abs(size.x)), Mathf.Max(0.5f, Mathf.Abs(size.y)));
            initialCount = Mathf.Max(0, initialCount);
            interval = Mathf.Max(0.1f, interval);
            maxAlive = Mathf.Max(1, maxAlive);
            totalLimit = Mathf.Max(0, totalLimit);
            activationRadius = Mathf.Max(0, activationRadius);
        }

        /// <summary>Brings what the schedule says is due (called by <see cref="SpawnManager"/>).</summary>
        internal void Tick(float dt)
        {
            if (world == null || world.IsShutDown)
                return;
            schedule ??= new SpawnSchedule(initialCount, interval, maxAlive, totalLimit);
            monsters.RemoveAll(monster => monster == null);
            int due = schedule.Tick(dt, AliveCount, PlayerIsNear());
            int brought = 0;
            for (int i = 0; i < due; i++)
                if (SpawnOne())
                    brought++;
            schedule.Record(brought);
        }

        private bool PlayerIsNear()
        {
            if (activationRadius <= 0)
                return true;
            Transform player = world.Characters?.Anchor;
            if (player == null)
                return false;
            Vector3 offset = player.position - transform.position;
            return offset.x * offset.x + offset.z * offset.z <= activationRadius * activationRadius;
        }

        private bool SpawnOne()
        {
            MonsterDefinition kind = SpawnKind.Pick(kinds, Random.value) ?? world.Monsters.PickKind();
            if (!TryPlace(out Vector3 position))
                return false;
            // Bring back one of ours that died and whose wreck is gone, when it is the same kind; else a new one.
            foreach (var monster in monsters)
                if (monster != null && monster.AwaitingRespawn && monster.Definition == kind)
                {
                    world.Monsters.Respawn(monster, position);
                    return true;
                }
            monsters.Add(world.Monsters.SpawnAt(kind, position, this));
            return true;
        }

        // A random open spot in the area, on the ground.
        private bool TryPlace(out Vector3 position)
        {
            SpawnArea area = Area;
            WorldGround ground = world.Ground;
            for (int attempt = 0; attempt < PlaceAttempts; attempt++)
            {
                Vector3 point = area.Point(Random.value, Random.value);
                if (!ground.IsWalkable(point))
                    continue;
                point.y = ground.Height(point, transform.position.y);
                position = point;
                return true;
            }
            position = default;
            return false;
        }
    }
}
