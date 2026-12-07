using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>
    /// The world's monster defaults. Set in the Game World prefab; the game only reads it. The world does not spawn monsters
    /// itself: Monster Spawn Points do (<see cref="MonsterSpawnPoint"/>).
    /// </summary>
    [Serializable]
    public sealed class MonsterSettings
    {
        [SerializeField, Tooltip("Kinds a spawn point without its own kinds picks from. Empty: a default test shape.")]
        private MonsterDefinition[] kinds = new MonsterDefinition[0];
        [SerializeField, Tooltip("Name of the scene's map placement that moving robot enemies approach.")]
        private string homePlacement = "Foremans Cottage";

        public IReadOnlyList<MonsterDefinition> Kinds => kinds;
        public string HomePlacement => homePlacement;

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

    /// <summary>
    /// What a killed monster leaves: its wreck, with a few random stacks of the pool to take, which goes once emptied or
    /// after its lifetime. Set in the Game World prefab; the game only reads it.
    /// </summary>
    [Serializable]
    public sealed class LootSettings
    {
        [SerializeField, Tooltip("Items a wreck's loot is rolled from, by drop weight. Empty: the monster kind's drops.")]
        private ItemDefinition[] pool = new ItemDefinition[0];
        [SerializeField, Min(1), Tooltip("Slots of a wreck's loot window.")]
        private int slots = 8;
        [SerializeField, Tooltip("Stacks a wreck holds: at least x, at most y (no more than its slots).")]
        private Vector2Int stacks = new Vector2Int(2, 6);
        [SerializeField, Min(1), Tooltip("Most items in one rolled stack (no more than the item stacks).")]
        private int maxPerStack = 5;
        [SerializeField, Min(0), Tooltip("Seconds a wreck stays when nobody empties it. 0: until emptied.")]
        private float wreckLifetime = 180;
        [SerializeField, Min(1), Tooltip("Most wrecks standing at once: a new one makes the oldest go (turrets kill a lot).")]
        private int maxWrecks = 20;
        [SerializeField, Min(0.5f), Tooltip("Meters from a wreck within which the player opens it without walking.")]
        private float reach = 2.2f;

        public IReadOnlyList<ItemDefinition> Pool => pool;
        public int Slots { get => slots; internal set => slots = Mathf.Max(1, value); }
        public Vector2Int Stacks { get => stacks; internal set => stacks = value; }
        public int MaxPerStack => maxPerStack;
        public float WreckLifetime { get => wreckLifetime; internal set => wreckLifetime = Mathf.Max(0, value); }
        public int MaxWrecks { get => Mathf.Max(1, maxWrecks); internal set => maxWrecks = Mathf.Max(1, value); }
        public float Reach => reach;

        /// <summary>Replaces the pool (setup code).</summary>
        internal void SetPool(params ItemDefinition[] items) => pool = items ?? new ItemDefinition[0];
    }

    /// <summary>Limits on effects. Set in the Game World prefab; the game only reads it.</summary>
    [Serializable]
    public sealed class EffectSettings
    {
        [SerializeField, Min(0), Tooltip("Fewest seconds between impact waves on foliage (every shot still starts its own).")]
        private float minWaveInterval = 0.25f;
        [SerializeField, Tooltip("The procedural grass shock wave a kill (and the debug key F) sends: EffectManager.GrassShock's default.")]
        private PWTA.MapTool.GrassShockSettings grassShock = PWTA.MapTool.GrassShockSettings.Default;
        [SerializeField, Tooltip("The small grass wave where a round lands (with the impact wave, so at most one per Min Wave Interval). "
            + "Strength 0 turns it off.")]
        private PWTA.MapTool.GrassShockSettings impactGrassShock = new PWTA.MapTool.GrassShockSettings(0.5f, 10, 0.8f, 4);
        [SerializeField, Tooltip("Material of the muzzle shock (shader Planting Day/Muzzle Distortion). Empty: shots show none. "
            + "It needs the pipeline's Opaque Texture.")]
        private Material muzzleDistortion;
        [SerializeField, Tooltip("What the ground and props are made of, for impact effects (terrain layers, physics "
            + "materials, terrain trees). Empty: only Surface Markers tell.")]
        private SurfaceCatalog surfaces;

        public float MinWaveInterval { get => minWaveInterval; internal set => minWaveInterval = value; }
        public PWTA.MapTool.GrassShockSettings GrassShock => grassShock;
        public PWTA.MapTool.GrassShockSettings ImpactGrassShock => impactGrassShock;
        public Material MuzzleDistortion { get => muzzleDistortion; internal set => muzzleDistortion = value; }
        public SurfaceCatalog Surfaces { get => surfaces; internal set => surfaces = value; }
    }

    /// <summary>
    /// The graphics options the world starts with. Set in the Game World prefab; change them while playing through
    /// <see cref="GraphicsOptionsManager"/> (an options menu would).
    /// </summary>
    [Serializable]
    public sealed class GraphicsOptions
    {
        [SerializeField, Tooltip("Terrain grass density, draw distance and grass shadows. Presets: Low, Medium, High.")]
        private PWTA.MapTool.GrassQuality grass = PWTA.MapTool.GrassQuality.High;

        public PWTA.MapTool.GrassQuality Grass => grass;
    }

    /// <summary>Tile-based farming defaults. Set in the Game World prefab; empty crops uses built-in MVP defaults.</summary>
    [Serializable]
    public sealed class FarmSettings
    {
        [SerializeField, Min(0.5f), Tooltip("Width and depth of one farm tile in meters (1.5 m = 3x3 nav cells).")]
        private float tileSize = 1.5f;
        [SerializeField, Range(0f, 45f), Tooltip("Maximum terrain slope (degrees) allowed for farming.")]
        private float maxSlope = 20f;
        [SerializeField, Min(2f), Tooltip("Radius around the player (meters) where the farming tile overlay is shown.")]
        private float overlayRadius = 9f;
        [SerializeField, Min(0.8f), Tooltip("Maximum distance (meters) from which the player can act on a tile without walking.")]
        private float interactReach = 2.2f;
        [SerializeField, Tooltip("Crops available in farming mode. Empty: built-in MVP defaults (Turnip, Corn, Berry Tree).")]
        private CropDefinition[] crops = new CropDefinition[0];
        [SerializeField, Tooltip("Save and restore cleared tiles, removed objects, and crops between Play sessions (JSON under persistentDataPath).")]
        private bool persistState = true;

        public float TileSize { get => tileSize; internal set => tileSize = Mathf.Max(0.5f, value); }
        public float MaxSlope { get => maxSlope; internal set => maxSlope = Mathf.Clamp(value, 0f, 45f); }
        public float OverlayRadius => overlayRadius;
        public float InteractReach => interactReach;
        public IReadOnlyList<CropDefinition> Crops => crops;
        public bool PersistState { get => persistState; internal set => persistState = value; }

        internal void SetCrops(params CropDefinition[] newCrops) => crops = newCrops ?? new CropDefinition[0];
    }

    /// <summary>
    /// The game running in a scene: it owns one manager per kind of object and advances them all each frame. Managers are
    /// created, initialised and ticked in this order, and shut down in reverse:
    /// <see cref="Characters"/> → <see cref="Projectiles"/> → <see cref="Monsters"/> → <see cref="Turrets"/> →
    /// <see cref="Items"/> → <see cref="Loot"/> → <see cref="Effects"/> → <see cref="Covers"/> → <see cref="Spawns"/> → <see cref="Graphics"/>. There is one world per scene and
    /// nothing static: find it with
    /// <see cref="Find"/>, reach managers through it. Tests build one with <see cref="Create"/> and call <see cref="Tick"/>.
    /// See docs/game-framework.md.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public sealed class GameWorld : MonoBehaviour
    {
        [SerializeField] private MonsterSettings monsterSettings = new MonsterSettings();
        [SerializeField] private ItemSettings itemSettings = new ItemSettings();
        [SerializeField] private LootSettings lootSettings = new LootSettings();
        [SerializeField] private EffectSettings effectSettings = new EffectSettings();
        [SerializeField] private GraphicsOptions graphicsOptions = new GraphicsOptions();
        [SerializeField] private FarmSettings farmSettings = new FarmSettings();

        private readonly List<GameManager> managers = new List<GameManager>();
        private WorldGround ground;
        private WorldSurfaces surfaces;
        private bool initialised, shutDown;

        public MonsterSettings MonsterSettings => monsterSettings;
        public ItemSettings ItemSettings => itemSettings;
        public LootSettings LootSettings => lootSettings;
        public EffectSettings EffectSettings => effectSettings;
        public GraphicsOptions GraphicsOptions => graphicsOptions;
        public FarmSettings FarmSettings => farmSettings;

        public CharacterManager Characters { get; private set; }
        public ProjectileManager Projectiles { get; private set; }
        public MonsterManager Monsters { get; private set; }
        public TurretManager Turrets { get; private set; }
        public ItemManager Items { get; private set; }
        /// <summary>Killed monsters' wrecks and their loot.</summary>
        public LootManager Loot { get; private set; }
        public EffectManager Effects { get; private set; }
        /// <summary>Low walls bodies crouch behind.</summary>
        public CoverManager Covers { get; private set; }
        /// <summary>The scene's monster spawn points.</summary>
        public SpawnManager Spawns { get; private set; }
        /// <summary>Graphics options that change while playing (terrain grass quality).</summary>
        public GraphicsOptionsManager Graphics { get; private set; }
        /// <summary>Tile-based farm plots and crops.</summary>
        public FarmManager Farm { get; private set; }
        public IReadOnlyList<GameManager> Managers => managers;
        /// <summary>Any target died; the transform is the shooter that killed it (null for nobody in particular).</summary>
        public event Action<ITarget, Transform> Killed;

        /// <summary>Seconds of game time (the sum of every <see cref="Tick"/>).</summary>
        public float Now { get; private set; }
        /// <summary>The map's ground (found in the scene on first use unless given to <see cref="Create"/>).</summary>
        public WorldGround Ground => ground ??= WorldGround.FromScene();
        /// <summary>What the ground and props are made of (<see cref="EffectSettings.Surfaces"/>; follows a changed catalog).</summary>
        public ISurfaceProbe Surfaces =>
            surfaces != null && surfaces.Catalog == effectSettings.Surfaces ? surfaces : surfaces = new WorldSurfaces(effectSettings.Surfaces);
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
        /// Used by tests,
        /// and by a player that finds no world in its scene.
        /// </summary>
        public static GameWorld Create(WorldGround worldGround = null, string name = "Game World")
        {
            var world = new GameObject(name).AddComponent<GameWorld>();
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
            Loot = Add(new LootManager());
            Effects = Add(new EffectManager());
            Covers = Add(new CoverManager());
            Spawns = Add(new SpawnManager());
            Graphics = Add(new GraphicsOptionsManager());
            Farm = Add(new FarmManager());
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

        // A kill breaks the body (a few bits fly off) and leaves it as a wreck holding loot; once emptied (or after its
        // lifetime) the monster leaves until its spawn point brings it back.
        private void OnMonsterKilled(Monster monster, Transform killer)
        {
            Effects.Burst(monster, EffectManager.WreckPieces, 0.9f);
            Effects.GrassShock(monster.Center);
            Loot.Wreck(monster);
        }

        private void Update()
        {
            if (!Application.isPlaying || shutDown)
                return;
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
