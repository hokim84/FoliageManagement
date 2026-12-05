using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>How the world spawns monsters. Set in the Game World prefab; the game only reads it.</summary>
    [Serializable]
    public sealed class MonsterSettings
    {
        [SerializeField, Tooltip("Kinds spawned at random. Empty: a default test shape.")] private MonsterDefinition[] kinds = new MonsterDefinition[0];
        [SerializeField, Min(0), Tooltip("Monsters spawned when Play starts.")] private int count = 8;
        [SerializeField, Tooltip("Meters from the player (min, max) where monsters spawn and respawn.")] private Vector2 spawnDistance = new Vector2(10, 30);
        [SerializeField, Min(0), Tooltip("Seconds before a killed monster comes back.")] private float respawnDelay = 3;
        [SerializeField, Tooltip("Name of the scene's map placement that moving robot enemies approach.")]
        private string homePlacement = "Foremans Cottage";

        public IReadOnlyList<MonsterDefinition> Kinds => kinds;
        public int Count => count;
        public string HomePlacement => homePlacement;
        /// <summary>Meters from the player (min, max) where monsters spawn and respawn.</summary>
        public Vector2 SpawnDistance { get => spawnDistance; internal set => spawnDistance = value; }
        /// <summary>Seconds before a killed monster comes back.</summary>
        public float RespawnDelay { get => respawnDelay; internal set => respawnDelay = value; }

        /// <summary>Replaces the kinds spawned at random (setup code).</summary>
        internal void SetKinds(params MonsterDefinition[] newKinds) => kinds = newKinds ?? new MonsterDefinition[0];
    }

    /// <summary>How dropped items behave. Set in the Game World prefab; the game only reads it.</summary>
    [Serializable]
    public sealed class ItemSettings
    {
        [SerializeField, Min(0), Tooltip("Seconds after the drop before the magnet can take an item, so the burst is seen first.")]
        private float pickupDelay = 0.5f;
        [SerializeField, Min(0.1f), Tooltip("Meters per second gained each second while an item flies to its collector.")]
        private float magnetAcceleration = 30;
        [SerializeField, Min(0.1f), Tooltip("Fastest an item flies to its collector, in meters per second.")]
        private float magnetMaxSpeed = 18;

        public float PickupDelay { get => pickupDelay; internal set => pickupDelay = value; }
        public float MagnetAcceleration => magnetAcceleration;
        public float MagnetMaxSpeed => magnetMaxSpeed;
    }

    /// <summary>Limits on effects. Set in the Game World prefab; the game only reads it.</summary>
    [Serializable]
    public sealed class EffectSettings
    {
        [SerializeField, Min(0), Tooltip("Fewest seconds between impact waves on foliage (every shot still starts its own).")]
        private float minWaveInterval = 0.25f;

        public float MinWaveInterval { get => minWaveInterval; internal set => minWaveInterval = value; }
    }

    /// <summary>
    /// The game running in a scene: it owns one manager per kind of object and advances them all each frame. Managers are
    /// created, initialised and ticked in this order, and shut down in reverse:
    /// <see cref="Characters"/> → <see cref="Projectiles"/> → <see cref="Monsters"/> → <see cref="Turrets"/> →
    /// <see cref="Items"/> → <see cref="Effects"/> → <see cref="Covers"/>. There is one world per scene and nothing static: find it with
    /// <see cref="Find"/>, reach managers through it. Tests build one with <see cref="Create"/> and call <see cref="Tick"/>.
    /// See docs/game-framework.md.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public sealed class GameWorld : MonoBehaviour
    {
        [SerializeField] private MonsterSettings monsterSettings = new MonsterSettings();
        [SerializeField] private ItemSettings itemSettings = new ItemSettings();
        [SerializeField] private EffectSettings effectSettings = new EffectSettings();
        [SerializeField, Tooltip("Spawn Monster Settings' count on the first frame of Play.")] private bool spawnMonstersOnStart = true;

        private readonly List<GameManager> managers = new List<GameManager>();
        private WorldGround ground;
        private bool initialised, shutDown, started;

        public MonsterSettings MonsterSettings => monsterSettings;
        public ItemSettings ItemSettings => itemSettings;
        public EffectSettings EffectSettings => effectSettings;
        /// <summary>True when the world spawns its monsters on the first frame of Play.</summary>
        public bool SpawnsMonstersOnStart => spawnMonstersOnStart;

        public CharacterManager Characters { get; private set; }
        public ProjectileManager Projectiles { get; private set; }
        public MonsterManager Monsters { get; private set; }
        public TurretManager Turrets { get; private set; }
        public ItemManager Items { get; private set; }
        public EffectManager Effects { get; private set; }
        /// <summary>Low walls bodies crouch behind.</summary>
        public CoverManager Covers { get; private set; }
        public IReadOnlyList<GameManager> Managers => managers;
        /// <summary>Any target died; the transform is the shooter that killed it (null for nobody in particular).</summary>
        public event Action<ITarget, Transform> Killed;

        /// <summary>Seconds of game time (the sum of every <see cref="Tick"/>).</summary>
        public float Now { get; private set; }
        /// <summary>The map's ground (found in the scene on first use unless given to <see cref="Create"/>).</summary>
        public WorldGround Ground => ground ??= WorldGround.FromScene();
        public bool IsShutDown => shutDown;

        /// <summary>The manager of type <typeparamref name="T"/> (null when there is none).</summary>
        public T Get<T>() where T : GameManager
        {
            foreach (var manager in managers)
                if (manager is T found)
                    return found;
            return null;
        }

        /// <summary>The world in the scene, or null.</summary>
        public static GameWorld Find() => FindAnyObjectByType<GameWorld>();

        /// <summary>
        /// A new world on <paramref name="worldGround"/> (flat ground when null, whatever map the scene has), initialised and
        /// ready to <see cref="Tick"/>.
        /// It spawns monsters on the first frame of Play only when <paramref name="spawnMonsters"/> is set. Used by tests,
        /// and by a player that finds no world in its scene.
        /// </summary>
        public static GameWorld Create(WorldGround worldGround = null, string name = "Game World", bool spawnMonsters = false)
        {
            var world = new GameObject(name).AddComponent<GameWorld>();
            world.spawnMonstersOnStart = spawnMonsters;
            world.Initialise(worldGround ?? WorldGround.Flat);
            return world;
        }

        private void Awake() => Initialise(null);

        private void Initialise(WorldGround worldGround)
        {
            if (worldGround != null)
                ground = worldGround;
            if (initialised)
                return;
            initialised = true;
            Characters = Add(new CharacterManager());
            Projectiles = Add(new ProjectileManager());
            Monsters = Add(new MonsterManager());
            Turrets = Add(new TurretManager());
            Items = Add(new ItemManager());
            Effects = Add(new EffectManager());
            Covers = Add(new CoverManager());
            foreach (var manager in managers)
                manager.Initialize();
            Monsters.Killed += OnMonsterKilled;
        }

        private T Add<T>(T manager) where T : GameManager
        {
            manager.Attach(this);
            managers.Add(manager);
            return manager;
        }

        /// <summary>
        /// Adds every living, active target hostile to <paramref name="attacker"/> from all <see cref="ITargetSource"/>
        /// managers to <paramref name="into"/> (cleared first).
        /// </summary>
        public void CollectTargets(Team attacker, List<ITarget> into)
        {
            into.Clear();
            foreach (var manager in managers)
                if (manager is ITargetSource source)
                    source.CollectTargets(into);
            into.RemoveAll(target => !Teams.Hostile(attacker, target.Team));
        }

        /// <summary>Something died: <see cref="Killed"/> is raised and the shooter, if it keeps count, is credited.</summary>
        public void ReportKill(ITarget victim, Transform killer)
        {
            Killed?.Invoke(victim, killer);
            if (killer != null && killer.GetComponentInParent<IKillCredit>() is IKillCredit credit)
                credit.CreditKill(victim);
        }

        // A kill bursts the body into debris and drops its loot; then the monster leaves until it respawns.
        private void OnMonsterKilled(Monster monster, Transform killer)
        {
            Effects.Burst(monster);
            Items.DropFrom(monster);
        }

        private void Update()
        {
            if (!Application.isPlaying || shutDown)
                return;
            if (!started)
            {
                // After every Start, so the player has registered and monsters spawn around it.
                started = true;
                if (spawnMonstersOnStart && monsterSettings.Count > 0)
                    Monsters.Spawn(monsterSettings.Count);
            }
            Tick(Mathf.Min(Time.deltaTime, 0.1f));
        }

        /// <summary>Advances the clock and every manager by <paramref name="dt"/> seconds, in order.</summary>
        public void Tick(float dt)
        {
            if (shutDown)
                return;
            Now += dt;
            foreach (var manager in managers)
                manager.Tick(dt);
        }

        /// <summary>Shuts every manager down (reverse order): what they made is destroyed. Also runs when the world is destroyed.</summary>
        public void Shutdown()
        {
            if (shutDown || !initialised)
                return;
            shutDown = true;
            Monsters.Killed -= OnMonsterKilled;
            for (int i = managers.Count - 1; i >= 0; i--)
                managers[i].Shutdown();
        }

        private void OnDestroy() => Shutdown();

        // ------------------------------------------------------------------------------------------------- helpers

        /// <summary>A child object of the world that holds one manager's objects.</summary>
        internal Transform CreateRoot(string name)
        {
            var root = new GameObject(name).transform;
            root.SetParent(transform, false);
            return root;
        }

        internal static void Remove(Object target)
        {
            if (target == null)
                return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
    }
}
