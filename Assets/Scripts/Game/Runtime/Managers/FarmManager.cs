using System;
using System.Collections.Generic;
using PWTA.MapTool;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Owns all tilled and planted farm tiles in the world: snaps world points to a tile grid,
    /// enforces scene-authored <see cref="FarmZone"/>s and <see cref="IFarmAreaRule"/>, clears terrain vegetation and
    /// grid-indexed prefab/tree objects (<see cref="MapObjectIndex"/> + <see cref="MapObjectRoot"/>),
    /// ticks crop growth and moisture decay, drops harvested items via <see cref="ItemManager"/>,
    /// and persists cleared/farmed state across Play sessions while restoring the source terrain on shutdown.
    /// </summary>
    public sealed class FarmManager : GameManager, IFarmLookup
    {
        private sealed class CropMaterials
        {
            public CropMaterials(Material seed, Material sprout, Material mature)
            {
                Seed = seed;
                Sprout = sprout;
                Mature = mature;
            }

            public Material Seed { get; }
            public Material Sprout { get; }
            public Material Mature { get; }
        }

        private readonly Dictionary<Vector2Int, FarmTile> tiles = new Dictionary<Vector2Int, FarmTile>();
        private readonly Dictionary<Vector2Int, FarmTileView> views = new Dictionary<Vector2Int, FarmTileView>();
        private readonly Dictionary<CropDefinition, CropMaterials> cropMaterials = new Dictionary<CropDefinition, CropMaterials>();
        private readonly Dictionary<CropDefinition, ItemDefinition> runtimeHarvestItems = new Dictionary<CropDefinition, ItemDefinition>();
        private readonly List<ItemDefinition> dropBuffer = new List<ItemDefinition>(1);
        private readonly List<FarmZone> zones = new List<FarmZone>();
        private readonly HashSet<Vector2Int> clearedCells = new HashSet<Vector2Int>();
        private readonly HashSet<string> removedObjectKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<int> deactivatedObjectIds = new List<int>();
        private readonly List<GameObject> deactivatedSceneObjects = new List<GameObject>();
        private readonly List<int> queryScratch = new List<int>(16);
        private readonly List<int> treeIndexScratch = new List<int>(16);
        private readonly Dictionary<Vector2Int, int> reservations = new Dictionary<Vector2Int, int>();
        private readonly List<Vector2Int> reservationRemovalScratch = new List<Vector2Int>(8);
        private readonly HashSet<Vector2Int> zoneCellScratch = new HashSet<Vector2Int>();

        private CropDefinition[] defaultCrops;
        private IFarmAreaRule areaRule;
        private bool ruleInitialised;
        private TerrainVegetationClearer vegetationClearer;
        private bool clearerInitialised;
        private MapObjectRoot objectRoot;
        private bool objectRootSearched;
        private IFarmSaveStore saveStore;
        private bool stateDirty;
        private bool pendingInitialLoad;
        private Transform root;

        private bool SceneLoaded => World != null && World.gameObject.scene.IsValid() && World.gameObject.scene.isLoaded;
        private Material drySoilMaterial, wetSoilMaterial, waterSparkMaterial, harvestSparkMaterial, clearSparkMaterial, trampleSparkMaterial;

        public float TileSize => Mathf.Max(0.5f, World.FarmSettings.TileSize);
        public float OverlayRadius => Mathf.Max(2f, World.FarmSettings.OverlayRadius);
        public float InteractReach => Mathf.Max(0.8f, World.FarmSettings.InteractReach);

        /// <summary>The crops available to plant (world settings, or the three built-in MVP defaults when empty).</summary>
        public IReadOnlyList<CropDefinition> Crops
        {
            get
            {
                IReadOnlyList<CropDefinition> configured = World.FarmSettings.Crops;
                if (configured != null && configured.Count > 0)
                    return configured;
                return defaultCrops ??= CropDefinition.CreateDefaultSet();
            }
        }

        /// <summary>Scene-authored farmable zones currently registered with this manager.</summary>
        public IReadOnlyList<FarmZone> Zones => zones;
        public bool HasZones => zones.Count > 0;
        public int ClearedCount => clearedCells.Count;
        public IReadOnlyCollection<Vector2Int> ClearedCells => clearedCells;
        public IReadOnlyCollection<string> RemovedObjectKeys => removedObjectKeys;

        /// <summary>Persistence backend (defaults to <see cref="FileFarmSaveStore"/>).</summary>
        public IFarmSaveStore SaveStore
        {
            get => saveStore ??= new FileFarmSaveStore();
            set => saveStore = value;
        }

        /// <summary>Vegetation clearer for the world's terrains (injectable in tests).</summary>
        public TerrainVegetationClearer VegetationClearer
        {
            get
            {
                if (!clearerInitialised)
                {
                    if (!SceneLoaded)
                        return null;
                    clearerInitialised = true;
                    vegetationClearer = TerrainVegetationClearer.ForScene(World.gameObject.scene);
                }
                return vegetationClearer;
            }
            set
            {
                vegetationClearer = value;
                clearerInitialised = true;
            }
        }

        /// <summary>Scene object resolver for <see cref="MapObjectIndex"/> (injectable in tests).</summary>
        public MapObjectRoot ObjectRoot
        {
            get
            {
                if (!objectRootSearched)
                {
                    if (!SceneLoaded)
                        return null;
                    objectRootSearched = true;
                    objectRoot = FindInScene<MapObjectRoot>();
                }
                return objectRoot;
            }
            set
            {
                objectRoot = value;
                objectRootSearched = true;
            }
        }

        /// <summary>Custom or default rule that decides whether a tile is farmable.</summary>
        public IFarmAreaRule AreaRule
        {
            get
            {
                if (!ruleInitialised)
                {
                    ruleInitialised = true;
                    var map = FindInScene<MapTerrainRoot>() ?? UnityEngine.Object.FindAnyObjectByType<MapTerrainRoot>();
                    GroundProbe probe = GroundProbe.ForMap(map);
                    areaRule = new GroundFarmAreaRule(World.Ground, probe, World.Covers, World.FarmSettings.MaxSlope, zones);
                }
                return areaRule;
            }
            set
            {
                areaRule = value;
                ruleInitialised = true;
            }
        }

        public int TileCount => tiles.Count;
        public int PlantedCount { get; private set; }
        public int MatureCount { get; private set; }
        public int HarvestedCount { get; private set; }
        public int TrampledCount { get; private set; }
        public Transform Root => root != null ? root : root = World.CreateRoot("Farm");

        public event Action<IFarmTile> TileChanged;
        public event Action<Vector2Int> TileCleared;
        public event Action<IFarmTile, CropDefinition> CropPlanted;
        public event Action<IFarmTile> CropWatered;
        public event Action<IFarmTile, CropDefinition, int> CropHarvested;
        public event Action<Vector2Int, CropDefinition> CropPulled;
        public event Action<IFarmTile, CropDefinition, Monster> CropDestroyed;

        protected internal override void Initialize()
        {
            if (SceneLoaded)
                RunInitialSceneSetup();
            else
                pendingInitialLoad = true;
        }

        private void RunInitialSceneSetup()
        {
            pendingInitialLoad = false;
            CollectSceneZones();
            if (Application.isPlaying && World.FarmSettings.PersistState)
                TryLoadSavedState();
        }

        public void RegisterZone(FarmZone zone)
        {
            if (zone != null && !zones.Contains(zone))
                zones.Add(zone);
        }

        public void UnregisterZone(FarmZone zone)
        {
            if (zone != null)
                zones.Remove(zone);
        }

        public Vector2Int WorldToCell(Vector3 world)
        {
            float size = TileSize;
            return new Vector2Int(Mathf.FloorToInt(world.x / size), Mathf.FloorToInt(world.z / size));
        }

        public Vector3 CellToWorld(Vector2Int cell)
        {
            float size = TileSize;
            var center = new Vector3((cell.x + 0.5f) * size, 0f, (cell.y + 0.5f) * size);
            center.y = World.Ground.Height(center, 0f);
            return center;
        }

        public Rect TileBounds(Vector2Int cell)
        {
            float size = TileSize;
            return new Rect(cell.x * size, cell.y * size, size, size);
        }

        public bool IsCleared(Vector2Int cell) => clearedCells.Contains(cell);

        public bool TryGetTile(Vector2Int cell, out IFarmTile tile)
        {
            if (tiles.TryGetValue(cell, out FarmTile found))
            {
                tile = found;
                return true;
            }
            tile = null;
            return false;
        }

        /// <summary>Evaluates whether <paramref name="cell"/> can be farmed right now.</summary>
        public FarmabilityReason EvaluateCell(Vector2Int cell)
        {
            if (tiles.ContainsKey(cell))
                return FarmabilityReason.Farmable;
            IFarmAreaRule rule = AreaRule;
            return rule != null ? rule.Evaluate(CellToWorld(cell), TileSize) : FarmabilityReason.Farmable;
        }

        /// <summary>Returns the context-sensitive left-click action for <paramref name="cell"/>.</summary>
        public FarmActionKind ResolvePrimaryAction(Vector2Int cell)
        {
            if (tiles.TryGetValue(cell, out FarmTile existing))
                return existing.DefaultAction;
            if (EvaluateCell(cell) != FarmabilityReason.Farmable)
                return FarmActionKind.None;
            return clearedCells.Contains(cell) ? FarmActionKind.Plant : FarmActionKind.Clear;
        }

        /// <summary>Returns the secondary action (uproot/clear) for <paramref name="cell"/>.</summary>
        public FarmActionKind ResolveSecondaryAction(Vector2Int cell) =>
            tiles.ContainsKey(cell) ? FarmActionKind.Pull : FarmActionKind.None;

        /// <summary>
        /// Clears wild vegetation and clearable grid-indexed objects on <paramref name="cell"/>,
        /// unblocks the navigation grid, and creates an empty tilled plot ready for planting.
        /// </summary>
        public bool TryClear(Vector2Int cell)
        {
            if (EvaluateCell(cell) != FarmabilityReason.Farmable)
                return false;

            Rect bounds = TileBounds(cell);
            Vector3 center = CellToWorld(cell);
            MapNavKind clearableKinds = ClearableKindsAt(center);

            treeIndexScratch.Clear();
            RemoveClearableGridObjects(bounds, clearableKinds, treeIndexScratch);
            VegetationClearer?.ClearArea(bounds, treeIndexScratch, clearGroundCoverTrees: true);

            clearedCells.Add(cell);
            MarkNavFarmland(bounds);
            if (!tiles.TryGetValue(cell, out FarmTile tile))
            {
                tile = new FarmTile(cell, center);
                tiles.Add(cell, tile);
            }

            reservations.Remove(cell);
            SyncTileView(tile);
            Recount();
            World.Effects.Spark(tile.Center + Vector3.up * 0.25f, 0.45f, ClearSparkMaterial());
            World.Effects.GrassShock(tile.Center, new GrassShockSettings(0.45f, 8.5f, 0.8f, 3f));

            MarkStateDirtyAndSave();
            TileCleared?.Invoke(cell);
            TileChanged?.Invoke(tile);
            return true;
        }

        /// <summary>Plants <paramref name="crop"/> at <paramref name="cell"/> (clearing the plot if not yet tilled).</summary>
        public bool TryPlant(Vector2Int cell, CropDefinition crop)
        {
            crop ??= Crops.Count > 0 ? Crops[0] : null;
            if (crop == null)
                return false;

            if (!tiles.TryGetValue(cell, out FarmTile tile))
            {
                if (EvaluateCell(cell) != FarmabilityReason.Farmable)
                    return false;
                if (!clearedCells.Contains(cell))
                {
                    Rect bounds = TileBounds(cell);
                    Vector3 center = CellToWorld(cell);
                    treeIndexScratch.Clear();
                    RemoveClearableGridObjects(bounds, ClearableKindsAt(center), treeIndexScratch);
                    VegetationClearer?.ClearArea(bounds, treeIndexScratch, clearGroundCoverTrees: true);
                    clearedCells.Add(cell);
                    MarkNavFarmland(bounds);
                }
                tile = new FarmTile(cell, CellToWorld(cell));
                tiles.Add(cell, tile);
            }
            else if (tile.HasCrop)
            {
                return false;
            }

            if (!tile.Plant(crop))
                return false;

            reservations.Remove(cell);
            SyncTileView(tile);
            Recount();
            World.Effects.GrassShock(tile.Center, new GrassShockSettings(0.35f, 8f, 0.7f, 2.5f));
            MarkStateDirtyAndSave();
            CropPlanted?.Invoke(tile, crop);
            TileChanged?.Invoke(tile);
            return true;
        }

        /// <summary>Waters the tile at <paramref name="cell"/>.</summary>
        public bool TryWater(Vector2Int cell)
        {
            if (!tiles.TryGetValue(cell, out FarmTile tile))
                return false;
            tile.Water();
            reservations.Remove(cell);
            SyncTileView(tile);
            World.Effects.Spark(tile.Center + Vector3.up * 0.25f, 0.5f, WaterSparkMaterial());
            MarkStateDirtyAndSave();
            CropWatered?.Invoke(tile);
            TileChanged?.Invoke(tile);
            return true;
        }

        /// <summary>Harvests a mature crop at <paramref name="cell"/> and drops its items via <see cref="ItemManager"/>.</summary>
        public bool TryHarvest(Vector2Int cell)
        {
            if (!tiles.TryGetValue(cell, out FarmTile tile) || !tile.IsMature)
                return false;

            CropDefinition crop = tile.Harvest();
            if (crop == null)
                return false;

            HarvestedCount++;
            reservations.Remove(cell);
            SyncTileView(tile);
            Recount();

            dropBuffer.Clear();
            dropBuffer.Add(HarvestItemFor(crop));
            World.Items.Drop(tile.Center + Vector3.up * 0.4f, tile.Center.y, crop.HarvestCount, dropBuffer);
            World.Effects.Spark(tile.Center + Vector3.up * 0.45f, 0.6f, HarvestSparkMaterial());
            World.Effects.GrassShock(tile.Center, new GrassShockSettings(0.5f, 9f, 0.9f, 3.5f));

            MarkStateDirtyAndSave();
            CropHarvested?.Invoke(tile, crop, crop.HarvestCount);
            TileChanged?.Invoke(tile);
            return true;
        }

        /// <summary>Uproots an immature crop, or removes an empty tilled soil plot (cleared vegetation stays remembered).</summary>
        public bool TryPull(Vector2Int cell)
        {
            if (!tiles.TryGetValue(cell, out FarmTile tile))
                return false;

            CropDefinition pulled = tile.Pull();
            reservations.Remove(cell);
            if (pulled != null)
            {
                SyncTileView(tile);
            }
            else
            {
                tiles.Remove(cell);
                if (views.TryGetValue(cell, out FarmTileView view))
                {
                    view.Destroy();
                    views.Remove(cell);
                }
            }

            Recount();
            MarkStateDirtyAndSave();
            CropPulled?.Invoke(cell, pulled);
            if (tiles.TryGetValue(cell, out FarmTile remaining))
                TileChanged?.Invoke(remaining);
            return true;
        }

        /// <summary>Executes <paramref name="action"/> on <paramref name="cell"/>.</summary>
        public bool TryPerform(FarmActionKind action, Vector2Int cell, CropDefinition crop = null)
        {
            switch (action)
            {
                case FarmActionKind.Clear: return TryClear(cell);
                case FarmActionKind.Plant: return TryPlant(cell, crop);
                case FarmActionKind.Water: return TryWater(cell);
                case FarmActionKind.Harvest: return TryHarvest(cell);
                case FarmActionKind.Pull: return TryPull(cell);
                default: return false;
            }
        }

        // ------------------------------------------------------------------------------------------------- persistence

        public string CurrentMapId()
        {
            var map = FindInScene<MapTerrainRoot>() ?? UnityEngine.Object.FindAnyObjectByType<MapTerrainRoot>();
            if (map != null && !string.IsNullOrWhiteSpace(map.MapId))
                return map.MapId;
            return World != null && World.gameObject.scene.IsValid() && !string.IsNullOrEmpty(World.gameObject.scene.name)
                ? World.gameObject.scene.name
                : "default";
        }

        public FarmSaveData ExportSaveData()
        {
            var data = new FarmSaveData
            {
                version = FarmSaveData.CurrentVersion,
                mapId = CurrentMapId(),
                tileSize = TileSize,
            };
            foreach (Vector2Int cell in clearedCells)
                data.clearedCells.Add(cell);
            foreach (string key in removedObjectKeys)
                data.removedObjectKeys.Add(key);
            foreach (FarmTile tile in tiles.Values)
            {
                data.tiles.Add(new FarmTileSaveRecord
                {
                    x = tile.Cell.x,
                    y = tile.Cell.y,
                    cropName = tile.HasCrop ? tile.Crop.DisplayName : "",
                    growth = tile.GrowthProgress,
                    moisture = tile.Moisture,
                });
            }
            return data;
        }

        public void ApplySaveData(FarmSaveData data)
        {
            if (data == null)
                return;

            var areas = new List<Rect>(data.clearedCells != null ? data.clearedCells.Count : 0);
            if (data.clearedCells != null)
            {
                for (int i = 0; i < data.clearedCells.Count; i++)
                {
                    Vector2Int cell = data.clearedCells[i];
                    clearedCells.Add(cell);
                    Rect bounds = TileBounds(cell);
                    areas.Add(bounds);
                    MarkNavFarmland(bounds);
                }
            }

            treeIndexScratch.Clear();
            if (data.removedObjectKeys != null)
            {
                for (int i = 0; i < data.removedObjectKeys.Count; i++)
                    DeactivateObjectByKey(data.removedObjectKeys[i], treeIndexScratch);
            }

            if (areas.Count > 0 || treeIndexScratch.Count > 0)
                VegetationClearer?.ClearBatch(areas, treeIndexScratch, clearGroundCoverTrees: true);

            if (data.tiles != null)
            {
                for (int i = 0; i < data.tiles.Count; i++)
                {
                    FarmTileSaveRecord rec = data.tiles[i];
                    var cell = new Vector2Int(rec.x, rec.y);
                    clearedCells.Add(cell);
                    MarkNavFarmland(TileBounds(cell));
                    if (!tiles.TryGetValue(cell, out FarmTile tile))
                    {
                        tile = new FarmTile(cell, CellToWorld(cell));
                        tiles.Add(cell, tile);
                    }
                    CropDefinition crop = FindCropByName(rec.cropName);
                    tile.RestoreState(crop, rec.growth, rec.moisture);
                    SyncTileView(tile);
                }
            }
            Recount();
            stateDirty = false;
        }

        public bool TryLoadSavedState()
        {
            if (SaveStore == null || !SaveStore.TryLoad(CurrentMapId(), out FarmSaveData data))
                return false;
            ApplySaveData(data);
            return true;
        }

        public void SaveState()
        {
            if (SaveStore == null)
                return;
            SaveStore.Save(CurrentMapId(), ExportSaveData());
            stateDirty = false;
        }

        /// <summary>Deletes the saved farm state and restores all cleared vegetation, scene objects, and plots.</summary>
        public void ResetSavedState()
        {
            SaveStore?.Delete(CurrentMapId());
            foreach (FarmTileView view in views.Values)
                view.Destroy();
            views.Clear();
            tiles.Clear();
            clearedCells.Clear();
            removedObjectKeys.Clear();
            reservations.Clear();
            RestoreSceneObjectsAndTerrain();
            Recount();
            stateDirty = false;
            TileChanged?.Invoke(null);
        }

        // ------------------------------------------------------------------------------------------------- tick & internals

        protected internal override void Tick(float dt)
        {
            if (pendingInitialLoad && SceneLoaded)
                RunInitialSceneSetup();

            if (tiles.Count == 0 || dt <= 0f)
                return;

            bool anyChanged = false;
            foreach (FarmTile tile in tiles.Values)
            {
                if (!tile.Tick(dt))
                    continue;
                anyChanged = true;
                SyncTileView(tile);
                TileChanged?.Invoke(tile);
            }
            if (anyChanged)
            {
                Recount();
                stateDirty = true;
            }
            CheckEnemyTrampling();
        }

        /// <summary>Destroys the planted crop on <paramref name="cell"/> when trampled by <paramref name="monster"/>, keeping the tilled soil.</summary>
        public bool TryTrample(Vector2Int cell, Monster monster = null)
        {
            if (!tiles.TryGetValue(cell, out FarmTile tile) || !tile.HasCrop)
                return false;

            CropDefinition destroyed = tile.Pull();
            if (destroyed == null)
                return false;

            TrampledCount++;
            reservations.Remove(cell);
            SyncTileView(tile);
            Recount();
            World.Effects.Spark(tile.Center + Vector3.up * 0.35f, 0.55f, TrampleSparkMaterial());
            World.Effects.GrassShock(tile.Center, new GrassShockSettings(0.55f, 9f, 0.9f, 3.5f));
            MarkStateDirtyAndSave();

            if (World.Characters?.LocalPlayer != null)
            {
                string attacker = monster != null ? monster.name : "An enemy";
                World.Characters.LocalPlayer.Status.Show($"{destroyed.DisplayName} was destroyed by {attacker}!", 2.5f);
            }
            CropDestroyed?.Invoke(tile, destroyed, monster);
            TileChanged?.Invoke(tile);
            return true;
        }

        private void CheckEnemyTrampling()
        {
            if (PlantedCount <= 0 || World.Monsters == null)
                return;
            IReadOnlyList<Monster> monsters = World.Monsters.All;
            float tileHalf = TileSize * 0.5f;
            for (int i = 0; i < monsters.Count; i++)
            {
                Monster monster = monsters[i];
                if (monster == null || !monster.Alive || !monster.gameObject.activeInHierarchy)
                    continue;
                Vector3 pos = monster.transform.position;
                Vector2Int cell = WorldToCell(pos);
                if (!tiles.TryGetValue(cell, out FarmTile tile) || !tile.HasCrop)
                    continue;
                float monsterRadius = monster is INaviActor actor && actor.NavHalfExtents.x > 0.05f ? actor.NavHalfExtents.x : 0.45f;
                Vector2 delta = new Vector2(pos.x - tile.Center.x, pos.z - tile.Center.z);
                if (delta.magnitude <= tileHalf + monsterRadius)
                    TryTrample(cell, monster);
            }
        }

        private void CollectSceneZones()
        {
            zones.Clear();
            if (World == null || !World.gameObject.scene.IsValid() || !World.gameObject.scene.isLoaded)
                return;
            foreach (GameObject go in World.gameObject.scene.GetRootGameObjects())
            {
                foreach (FarmZone zone in go.GetComponentsInChildren<FarmZone>(false))
                    if (zone != null && zone.isActiveAndEnabled)
                        zones.Add(zone);
            }
        }

        private MapNavKind ClearableKindsAt(Vector3 center)
        {
            for (int i = 0; i < zones.Count; i++)
            {
                FarmZone z = zones[i];
                if (z != null && z.isActiveAndEnabled && z.Contains(center))
                    return z.ClearableKinds;
            }
            return FarmZone.DefaultClearableKinds;
        }

        private void RemoveClearableGridObjects(Rect bounds, MapNavKind clearableKinds, List<int> outTreeIndices)
        {
            MapObjectIndex objects = ActiveObjectIndex();
            if (objects == null || clearableKinds == MapNavKind.None)
                return;
            Vector2 centerXZ = bounds.center;
            float reach = Mathf.Max(bounds.width, bounds.height) * 0.5f;
            objects.QueryRect(bounds, queryScratch, clearableKinds);
            for (int i = 0; i < queryScratch.Count; i++)
            {
                int id = queryScratch[i];
                if (objects.IsActor(id) || !objects.IsActive(id))
                    continue;
                if (objects.Distance(id, centerXZ) > reach)
                    continue;
                DeactivateObjectId(objects, id, outTreeIndices);
            }
        }

        private void DeactivateObjectByKey(string sourceKey, List<int> outTreeIndices)
        {
            if (string.IsNullOrEmpty(sourceKey))
                return;
            removedObjectKeys.Add(sourceKey);
            MapObjectIndex objects = ActiveObjectIndex();
            if (objects == null)
                return;
            int id = objects.FindBySourceKey(sourceKey);
            if (id >= 0 && objects.IsActive(id))
                DeactivateObjectId(objects, id, outTreeIndices);
        }

        private void DeactivateObjectId(MapObjectIndex objects, int id, List<int> outTreeIndices)
        {
            MapObjectRecord record = objects.Get(id);
            objects.SetActive(id, false);
            deactivatedObjectIds.Add(id);
            if (!string.IsNullOrEmpty(record.sourceKey))
                removedObjectKeys.Add(record.sourceKey);

            MapObjectRoot resolver = ObjectRoot;
            if (resolver == null)
                return;
            UnityEngine.Object resolved = resolver.Resolve(id, out int sourceIndex);
            if (resolved is GameObject go && go.activeSelf)
            {
                go.SetActive(false);
                deactivatedSceneObjects.Add(go);
            }
            else if (resolved is Terrain && sourceIndex >= 0)
            {
                outTreeIndices?.Add(sourceIndex);
            }
        }

        private MapObjectIndex ActiveObjectIndex()
        {
            if (ObjectRoot != null && ObjectRoot.Index != null)
                return ObjectRoot.Index;
            return World.Ground?.Grid?.Objects;
        }

        private void RestoreSceneObjectsAndTerrain()
        {
            MapObjectIndex objects = ActiveObjectIndex();
            if (objects != null)
            {
                for (int i = 0; i < deactivatedObjectIds.Count; i++)
                {
                    int id = deactivatedObjectIds[i];
                    if (id >= 0 && id < objects.Count)
                        objects.SetActive(id, true);
                }
            }
            deactivatedObjectIds.Clear();

            for (int i = 0; i < deactivatedSceneObjects.Count; i++)
                if (deactivatedSceneObjects[i] != null)
                    deactivatedSceneObjects[i].SetActive(true);
            deactivatedSceneObjects.Clear();

            vegetationClearer?.Restore();
            World.Ground?.Grid?.ClearSurfaceOverrides();
        }

        private void MarkNavFarmland(Rect bounds) =>
            World.Ground?.Grid?.SetSurfaceOverrideRect(bounds, MapNavSurface.Farmland);

        // ------------------------------------------------------------------------------------------------- AI lookup & reservations

        public FarmCellInfo GetCellInfo(Vector2Int cell)
        {
            Vector3 center = CellToWorld(cell);
            FarmabilityReason farmability = EvaluateCell(cell);
            bool isCleared = clearedCells.Contains(cell);
            reservations.TryGetValue(cell, out int reservedBy);

            if (tiles.TryGetValue(cell, out FarmTile tile))
            {
                return new FarmCellInfo(
                    cell, tile.Center, farmability, true, true,
                    tile.Crop, tile.Stage, tile.GrowthProgress, tile.Moisture,
                    tile.Watered, tile.IsMature, tile.DefaultAction, reservedBy);
            }

            FarmActionKind needed = farmability == FarmabilityReason.Farmable
                ? (isCleared ? FarmActionKind.Plant : FarmActionKind.Clear)
                : FarmActionKind.None;
            return new FarmCellInfo(
                cell, center, farmability, isCleared, false,
                null, CropStage.Seed, 0f, 0f, false, false, needed, reservedBy);
        }

        public FarmCellInfo GetCellInfoAtWorld(Vector3 worldPosition) => GetCellInfo(WorldToCell(worldPosition));

        public bool TryGetCellInfoAtNavCell(int navX, int navZ, out FarmCellInfo info)
        {
            MapNavigationGrid grid = World.Ground?.Grid;
            if (grid == null || grid.NeedsRebake || navX < 0 || navX >= grid.Width || navZ < 0 || navZ >= grid.Depth)
            {
                info = default;
                return false;
            }
            info = GetCellInfoAtWorld(grid.CellCenter(navX, navZ));
            return true;
        }

        public bool TryReserve(Vector2Int cell, int agentId)
        {
            if (agentId == 0)
                return false;
            if (reservations.TryGetValue(cell, out int current) && current != agentId)
                return false;
            reservations[cell] = agentId;
            return true;
        }

        public void ReleaseReservation(Vector2Int cell, int agentId)
        {
            if (reservations.TryGetValue(cell, out int current) && (agentId == 0 || current == agentId))
                reservations.Remove(cell);
        }

        public void ReleaseAllReservations(int agentId)
        {
            if (agentId == 0 || reservations.Count == 0)
                return;
            reservationRemovalScratch.Clear();
            foreach (KeyValuePair<Vector2Int, int> pair in reservations)
                if (pair.Value == agentId)
                    reservationRemovalScratch.Add(pair.Key);
            for (int i = 0; i < reservationRemovalScratch.Count; i++)
                reservations.Remove(reservationRemovalScratch[i]);
        }

        public int QueryPlotsNeedingAction(FarmActionKind action, List<FarmCellInfo> results, int forAgentId = 0)
        {
            results.Clear();
            foreach (FarmTile tile in tiles.Values)
            {
                if (!IsAvailableForAgent(tile.Cell, forAgentId))
                    continue;
                FarmActionKind needed = tile.DefaultAction;
                if (action == FarmActionKind.None ? needed != FarmActionKind.None : needed == action)
                    results.Add(GetCellInfo(tile.Cell));
            }
            return results.Count;
        }

        public int QueryTilesInRadius(
            Vector3 center,
            float radius,
            List<FarmCellInfo> results,
            FarmActionKind filter = FarmActionKind.None,
            int forAgentId = 0)
        {
            results.Clear();
            if (radius <= 0f)
                return 0;

            float size = TileSize;
            float radiusSq = radius * radius;
            Vector2Int originCell = WorldToCell(center);
            int reach = Mathf.CeilToInt(radius / size);
            for (int dz = -reach; dz <= reach; dz++)
            {
                for (int dx = -reach; dx <= reach; dx++)
                {
                    var cell = new Vector2Int(originCell.x + dx, originCell.y + dz);
                    Vector3 cellCenter = CellToWorld(cell);
                    float distSq = (cellCenter.x - center.x) * (cellCenter.x - center.x)
                        + (cellCenter.z - center.z) * (cellCenter.z - center.z);
                    if (distSq > radiusSq || !IsAvailableForAgent(cell, forAgentId))
                        continue;

                    FarmCellInfo info = GetCellInfo(cell);
                    if (filter == FarmActionKind.None)
                    {
                        if (info.HasPlot || info.NeededAction != FarmActionKind.None)
                            results.Add(info);
                    }
                    else if (info.NeededAction == filter)
                    {
                        results.Add(info);
                    }
                }
            }
            return results.Count;
        }

        public bool TryFindNearestWork(Vector3 from, FarmActionKind filter, out FarmCellInfo target, int forAgentId = 0)
        {
            if (filter != FarmActionKind.None)
                return TryFindNearestForSpecificAction(from, filter, forAgentId, out target);

            // Default AI priority: Harvest → Water → Plant → Clear
            if (TryFindNearestForSpecificAction(from, FarmActionKind.Harvest, forAgentId, out target)) return true;
            if (TryFindNearestForSpecificAction(from, FarmActionKind.Water, forAgentId, out target)) return true;
            if (TryFindNearestForSpecificAction(from, FarmActionKind.Plant, forAgentId, out target)) return true;
            if (TryFindNearestForSpecificAction(from, FarmActionKind.Clear, forAgentId, out target)) return true;
            target = default;
            return false;
        }

        private bool TryFindNearestForSpecificAction(Vector3 from, FarmActionKind action, int forAgentId, out FarmCellInfo best)
        {
            best = default;
            float bestDistSq = float.PositiveInfinity;
            bool found = false;

            if (action != FarmActionKind.Clear)
            {
                foreach (FarmTile tile in tiles.Values)
                {
                    if (tile.DefaultAction != action || !IsAvailableForAgent(tile.Cell, forAgentId))
                        continue;
                    float distSq = HorizontalDistSq(from, tile.Center);
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        best = GetCellInfo(tile.Cell);
                        found = true;
                    }
                }
                if (action == FarmActionKind.Plant)
                {
                    foreach (Vector2Int cell in clearedCells)
                    {
                        if (tiles.ContainsKey(cell) || !IsAvailableForAgent(cell, forAgentId))
                            continue;
                        if (EvaluateCell(cell) != FarmabilityReason.Farmable)
                            continue;
                        Vector3 c = CellToWorld(cell);
                        float distSq = HorizontalDistSq(from, c);
                        if (distSq < bestDistSq)
                        {
                            bestDistSq = distSq;
                            best = GetCellInfo(cell);
                            found = true;
                        }
                    }
                }
                return found;
            }

            // Clear: scan uncleared farmable cells inside registered FarmZones.
            zoneCellScratch.Clear();
            float size = TileSize;
            for (int zIdx = 0; zIdx < zones.Count; zIdx++)
            {
                FarmZone zone = zones[zIdx];
                if (zone == null || !zone.isActiveAndEnabled)
                    continue;
                SpawnArea area = zone.Area;
                float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                for (int c = 0; c < 4; c++)
                {
                    Vector3 corner = area.Corner(c);
                    if (corner.x < minX) minX = corner.x;
                    if (corner.x > maxX) maxX = corner.x;
                    if (corner.z < minZ) minZ = corner.z;
                    if (corner.z > maxZ) maxZ = corner.z;
                }
                int cx0 = Mathf.FloorToInt(minX / size);
                int cx1 = Mathf.FloorToInt(maxX / size);
                int cz0 = Mathf.FloorToInt(minZ / size);
                int cz1 = Mathf.FloorToInt(maxZ / size);
                for (int cz = cz0; cz <= cz1; cz++)
                {
                    for (int cx = cx0; cx <= cx1; cx++)
                    {
                        var cell = new Vector2Int(cx, cz);
                        if (!zoneCellScratch.Add(cell) || clearedCells.Contains(cell) || tiles.ContainsKey(cell))
                            continue;
                        if (!IsAvailableForAgent(cell, forAgentId))
                            continue;
                        Vector3 center = CellToWorld(cell);
                        if (!zone.Contains(center) || EvaluateCell(cell) != FarmabilityReason.Farmable)
                            continue;
                        float distSq = HorizontalDistSq(from, center);
                        if (distSq < bestDistSq)
                        {
                            bestDistSq = distSq;
                            best = GetCellInfo(cell);
                            found = true;
                        }
                    }
                }
            }
            return found;
        }

        private bool IsAvailableForAgent(Vector2Int cell, int agentId) =>
            !reservations.TryGetValue(cell, out int owner) || owner == 0 || (agentId != 0 && owner == agentId);

        private static float HorizontalDistSq(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }

        private CropDefinition FindCropByName(string cropName)
        {
            if (string.IsNullOrEmpty(cropName))
                return null;
            IReadOnlyList<CropDefinition> list = Crops;
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null && string.Equals(list[i].DisplayName, cropName, StringComparison.Ordinal))
                    return list[i];
            return null;
        }

        private void MarkStateDirtyAndSave()
        {
            stateDirty = true;
            if (Application.isPlaying && World.FarmSettings.PersistState)
                SaveState();
        }

        private T FindInScene<T>() where T : Component
        {
            if (World == null || !World.gameObject.scene.IsValid() || !World.gameObject.scene.isLoaded)
                return null;
            foreach (GameObject go in World.gameObject.scene.GetRootGameObjects())
            {
                T found = go.GetComponentInChildren<T>(true);
                if (found != null)
                    return found;
            }
            return null;
        }

        private void Recount()
        {
            int planted = 0, mature = 0;
            foreach (FarmTile tile in tiles.Values)
            {
                if (!tile.HasCrop)
                    continue;
                planted++;
                if (tile.IsMature)
                    mature++;
            }
            PlantedCount = planted;
            MatureCount = mature;
        }

        private void SyncTileView(FarmTile tile)
        {
            EnsureSoilMaterials();
            if (!views.TryGetValue(tile.Cell, out FarmTileView view))
            {
                view = new FarmTileView(Root, tile.Center, TileSize, drySoilMaterial, World.Effects);
                views.Add(tile.Cell, view);
            }

            if (tile.HasCrop)
            {
                CropMaterials mats = MaterialsFor(tile.Crop);
                view.Sync(tile, drySoilMaterial, wetSoilMaterial, mats.Seed, mats.Sprout, mats.Mature);
            }
            else
            {
                view.Sync(tile, drySoilMaterial, wetSoilMaterial, null, null, null);
            }
        }

        private void EnsureSoilMaterials()
        {
            if (drySoilMaterial != null)
                return;
            drySoilMaterial = MakeLitMaterial("DrySoil", new Color(0.42f, 0.29f, 0.18f));
            wetSoilMaterial = MakeLitMaterial("WetSoil", new Color(0.20f, 0.13f, 0.08f));
        }

        private Material WaterSparkMaterial() =>
            waterSparkMaterial ??= World.Effects.Keep(EffectManager.Additive(new Color(0.25f, 0.72f, 1f) * 2.2f));

        private Material HarvestSparkMaterial() =>
            harvestSparkMaterial ??= World.Effects.Keep(EffectManager.Additive(new Color(1f, 0.85f, 0.3f) * 2.4f));

        private Material ClearSparkMaterial() =>
            clearSparkMaterial ??= World.Effects.Keep(EffectManager.Additive(new Color(0.45f, 0.92f, 0.32f) * 2.0f));

        private Material TrampleSparkMaterial() =>
            trampleSparkMaterial ??= World.Effects.Keep(EffectManager.Additive(new Color(1f, 0.32f, 0.18f) * 2.2f));

        private Material MakeLitMaterial(string name, Color color)
        {
            var material = World.Effects.Keep(new Material(World.Effects.LitTemplate));
            material.name = name;
            material.color = color;
            return material;
        }

        private CropMaterials MaterialsFor(CropDefinition crop)
        {
            if (cropMaterials.TryGetValue(crop, out CropMaterials found))
                return found;
            found = new CropMaterials(
                MakeLitMaterial(crop.DisplayName + "_Seed", crop.SeedColor),
                MakeLitMaterial(crop.DisplayName + "_Sprout", crop.SproutColor),
                World.Effects.Emissive(crop.DisplayName + "_Mature", crop.MatureColor, crop.MatureEmission));
            cropMaterials.Add(crop, found);
            return found;
        }

        private ItemDefinition HarvestItemFor(CropDefinition crop)
        {
            if (crop.HarvestItem != null)
                return crop.HarvestItem;
            if (runtimeHarvestItems.TryGetValue(crop, out ItemDefinition found))
                return found;
            var item = ScriptableObject.CreateInstance<ItemDefinition>();
            item.name = crop.DisplayName;
            item.Value = crop.DefaultItemValue;
            item.Shape = crop.MatureShape;
            item.Color = crop.MatureColor;
            item.Emission = crop.MatureEmission;
            item.hideFlags = HideFlags.DontSave;
            runtimeHarvestItems.Add(crop, item);
            return item;
        }

        protected internal override void Shutdown()
        {
            if (Application.isPlaying && World.FarmSettings.PersistState && (stateDirty || clearedCells.Count > 0 || tiles.Count > 0))
                SaveState();

            RestoreSceneObjectsAndTerrain();

            foreach (FarmTileView view in views.Values)
                view.Destroy();
            views.Clear();
            tiles.Clear();
            clearedCells.Clear();
            removedObjectKeys.Clear();
            reservations.Clear();
            zones.Clear();
            cropMaterials.Clear();
            foreach (ItemDefinition item in runtimeHarvestItems.Values)
                GameWorld.Remove(item);
            runtimeHarvestItems.Clear();
            if (defaultCrops != null)
            {
                foreach (CropDefinition crop in defaultCrops)
                    GameWorld.Remove(crop);
                defaultCrops = null;
            }
            if (root != null)
                GameWorld.Remove(root.gameObject);
        }
    }
}
