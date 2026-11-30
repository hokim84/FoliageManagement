using System;
using System.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    public static partial class MapPipelineCommands
    {
        [CliCommand("map_create", "Create and open a new map additively. Existing maps are preserved.", Effect = CommandEffect.Additive)]
        public static object Create(
            [CliArg("name", "New map folder and scene name", Required = true)] string name,
            [CliArg("resolution", "Heightmap sample count (129, 257, 513 or 1025)")] int resolution = 257,
            [CliArg("seed", "Terrain seed")] int seed = 397,
            [CliArg("theme", "Optional resource theme ID")] string theme = "")
        {
            var recipe = TerrainHeightRecipe.Default;
            recipe.seed = seed;
            if (!string.IsNullOrEmpty(theme)) MapResourceCommands.PreviewTheme(theme);
            var result = Open(MapWorkspace.Create(name, resolution, recipe));
            if (!string.IsNullOrEmpty(theme)) MapResourceCommands.ApplyTheme(theme);
            return result;
        }

        [CliCommand("map_open", "Select a map scene without closing other loaded scenes.", Effect = CommandEffect.Idempotent)]
        public static object Open([CliArg("scene", "Project-relative map scene path", Required = true)] string scenePath)
        {
            RequireEditMode();
            scenePath = MapAssetPath(scenePath, ".unity");
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null)
                throw new ArgumentException("The map scene does not exist.");
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(scenePath);
            bool opened = !scene.isLoaded;
            if (opened)
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                return Inspect();
            }
            catch
            {
                if (previous.IsValid() && previous.isLoaded)
                    SceneManager.SetActiveScene(previous);
                if (opened)
                    EditorSceneManager.CloseScene(scene, true);
                throw;
            }
        }

        [CliCommand("map_inspect", "Read the active map, scene status, terrain, placements and foliage regions.", Effect = CommandEffect.ReadOnly)]
        public static object Inspect()
        {
            var map = Active(out var data);
            var navigation = map.GetComponent<MapNavigation>();
            var foliage = map.GetComponent<MapFoliageLayer>();
            return new
            {
                mapId = map.MapId, scene = map.gameObject.scene.path, dirty = map.gameObject.scene.isDirty,
                origin = Point(map.Terrain.GetPosition()), size = Point(data.size),
                resolution = data.heightmapResolution, recipe = RecipeResult(map.Recipe),
                surfaces = data.terrainLayers.Select((layer, index) => new
                    { index, name = layer != null ? layer.name : null, assetPath = AssetDatabase.GetAssetPath(layer) }).ToArray(),
                palette = map.PrefabPalette == null ? null : AssetDatabase.GetAssetPath(map.PrefabPalette),
                placements = map.GetComponentsInChildren<MapPrefabPlacement>().Select(Placement).ToArray(),
                regions = foliage?.regions.Where(region => region != null).Select(region => new
                    { id = region.Id, name = region.label, region.seed, bounds = Bounds(region.normalizedBounds), region.density }).ToArray(),
                navigation = navigation == null ? null : new
                    { baked = navigation.Grid != null, entrance = PointXZ(navigation.entranceXZ),
                      plaza = PointXZ(navigation.plazaXZ), navigation.cellSize },
                ground = MapGround.Describe(map),
                roads = MapRoadAuthoring.Roads(map).Select(MapRoadAuthoring.Describe).ToArray()
            };
        }

        [CliCommand("map_sample_terrain", "Read height, slope and surface weights at world XZ.", Effect = CommandEffect.ReadOnly)]
        public static object SampleTerrain(
            [CliArg("x", "World X in meters", Required = true)] float x,
            [CliArg("z", "World Z in meters", Required = true)] float z)
        {
            var map = Active(out var data);
            Vector3 origin = map.Terrain.GetPosition();
            float u = (x - origin.x) / data.size.x;
            float v = (z - origin.z) / data.size.z;
            if (!(u >= 0 && u <= 1 && v >= 0 && v <= 1))
                throw new ArgumentException("The point is outside the terrain.");
            var weights = data.GetAlphamaps(Index(u, data.alphamapWidth), Index(v, data.alphamapHeight), 1, 1);
            return new
            {
                position = Point(new Vector3(x, origin.y + data.GetInterpolatedHeight(u, v), z)),
                slope = data.GetSteepness(u, v), hole = data.IsHole(Index(u, data.holesResolution), Index(v, data.holesResolution)),
                surfaces = data.terrainLayers.Select((layer, i) => new { i, name = layer?.name, weight = weights[0, 0, i] }).ToArray()
            };
        }

        [CliCommand("map_generate_heights", "Replace the active heightmap with seeded terrain and optional normalized flat bounds.", Effect = CommandEffect.Destructive)]
        public static object GenerateHeights(
            [CliArg("seed", "Terrain seed")] int seed = 397,
            [CliArg("base_height", "Base height in meters")] float baseHeight = 8,
            [CliArg("amplitude", "Terrain relief in meters")] float amplitude = 4,
            [CliArg("frequency", "Noise frequency")] float frequency = 4,
            [CliArg("flat_height", "Flat-region height in meters. Omit for no region.")] float flatHeight = -1,
            [CliArg("flat_x", "Normalized flat-region minimum X")] float x = 0.25f,
            [CliArg("flat_z", "Normalized flat-region minimum Z")] float z = 0.28f,
            [CliArg("flat_width", "Normalized flat-region width")] float width = 0.5f,
            [CliArg("flat_depth", "Normalized flat-region depth")] float depth = 0.44f,
            [CliArg("falloff", "Blend width outside the flat region in normalized terrain units")] float falloff = 0.1f)
        {
            var map = Active(out _);
            if (flatHeight != -1 && !(flatHeight >= 0))
                throw new ArgumentException("Omit flat_height or specify a nonnegative height.");
            var recipe = new TerrainHeightRecipe
            {
                seed = seed, baseHeight = baseHeight, amplitude = amplitude, frequency = frequency,
                useFlatRegion = flatHeight >= 0,
                flatRegion = new TerrainHeightRegion
                    { normalizedBounds = new Rect(x, z, width, depth), heightMeters = Mathf.Max(0, flatHeight), falloff = falloff }
            };
            MapWorkspace.GenerateHeights(map, recipe);
            return new { mapId = map.MapId, recipe = RecipeResult(recipe), needsNavigationBake = true, needsFoliageBake = true };
        }

        [CliCommand("map_import_raw16", "Import a project RAW16 heightmap into the active map.", Effect = CommandEffect.Destructive)]
        public static object ImportRaw(
            [CliArg("asset", "Project-relative .raw file below Assets", Required = true)] string asset,
            [CliArg("big_endian", "Use big-endian 16-bit samples")] bool bigEndian = false,
            [CliArg("flip_z", "Reverse the order of rows")] bool flipZ = false,
            [CliArg("minimum_height", "Height of black in meters")] float minimum = 0,
            [CliArg("maximum_height", "Height of white in meters")] float maximum = 48)
        {
            var map = Active(out _);
            MapWorkspace.ImportRaw(map, AssetPath(asset, ".raw"), bigEndian, flipZ, minimum, maximum);
            return new { mapId = map.MapId, needsNavigationBake = true, needsFoliageBake = true };
        }

        [CliCommand("map_paint_surface",
            "Paint one terrain layer over a normalized XZ rectangle or ellipse. The outline is natural by default: a soft " +
            "falloff (edge) and a noise-warped border (breakup); pass edge 0 and breakup 0 for a crisp shape such as a road.",
            Effect = CommandEffect.Destructive)]
        public static object PaintSurface(
            [CliArg("surface", "Layer index from map_inspect", Required = true)] int surface,
            [CliArg("x", "Normalized minimum X", Required = true)] float x,
            [CliArg("z", "Normalized minimum Z", Required = true)] float z,
            [CliArg("width", "Normalized shape width", Required = true)] float width,
            [CliArg("depth", "Normalized shape depth", Required = true)] float depth,
            [CliArg("shape", "rect or ellipse")] string shape = "rect",
            [CliArg("edge", "Soft falloff width in meters (0 = hard)")] float edge = 2,
            [CliArg("breakup", "How far noise pushes the outline in and out, in meters (0 = straight)")] float breakup = 3,
            [CliArg("opacity", "0-1 blend over what is already painted")] float opacity = 1,
            [CliArg("seed", "Noise seed for the outline")] int seed = 0)
        {
            var map = Active(out var data);
            Rect bounds = NormalizedRect(x, z, width, depth);
            Surface(data, surface);
            Undo.RegisterCompleteObjectUndo(data, "Paint map surface");
            Undo.RegisterCompleteObjectUndo(data.alphamapTextures, "Paint map surface");
            int texels = MapSurfacePainter.Paint(data, surface, bounds, shape, edge, breakup, opacity, seed);
            EditorUtility.SetDirty(data);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return new { mapId = map.MapId, surface, bounds = Bounds(bounds), shape, edge, breakup, opacity, texels, needsFoliageBake = true };
        }

        [CliCommand("map_naturalize_surfaces",
            "Make every existing surface boundary natural: warp the splat map with noise (breakup, meters) and soften it " +
            "(edge, meters). Large areas keep their layer; straight, blocky borders become irregular. Crisp features such as " +
            "roads would wander too, so list them in protect_layers to keep their line.",
            Effect = CommandEffect.Destructive)]
        public static object NaturalizeSurfaces(
            [CliArg("edge", "Soft transition width in meters")] float edge = 2.5f,
            [CliArg("breakup", "How far borders are pushed in and out, in meters")] float breakup = 3,
            [CliArg("seed", "Noise seed")] int seed = 0,
            [CliArg("protect_layers", "Comma separated layer indices that keep their line (roads): a fifth of the warp, half the blur")] string protectLayers = "")
        {
            var map = Active(out var data);
            int[] protect = MapResourceLibrary.Terms(protectLayers).Select(value => int.TryParse(value, out int index) ? index
                : throw new ArgumentException("protect_layers takes layer indices such as 3 or 2,3.")).ToArray();
            Undo.RegisterCompleteObjectUndo(data, "Naturalize map surfaces");
            Undo.RegisterCompleteObjectUndo(data.alphamapTextures, "Naturalize map surfaces");
            MapSurfacePainter.Naturalize(data, edge, breakup, seed, protect);
            EditorUtility.SetDirty(data);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return new { mapId = map.MapId, edge, breakup, seed, protectLayers = protect, needsFoliageBake = true };
        }

        [CliCommand("map_set_palette", "Assign a prefab palette asset or the mining_village sample.", Effect = CommandEffect.Additive)]
        public static object SetPalette([CliArg("palette", "Project-relative .asset path or mining_village", Required = true)] string palette)
        {
            var map = Active(out _);
            var asset = palette == "mining_village" ? MapPrefabSample.LoadOrCreate() : LoadAsset<MapPrefabPalette>(palette, ".asset");
            MapPrefabAuthoring.SetPalette(map, asset);
            return new { mapId = map.MapId, palette = AssetDatabase.GetAssetPath(asset) };
        }

        [CliCommand("map_search_prefabs", "Search the active map palette by names and tags.", Effect = CommandEffect.ReadOnly)]
        public static object SearchPrefabs([CliArg("query", "Space-separated name or tag terms")] string query = "")
        {
            var map = Active(out _);
            return MapPrefabAuthoring.Search(map.PrefabPalette, query).Select(entry => new
            {
                id = entry.Id, name = entry.DisplayName, entry.tags, asset = AssetDatabase.GetAssetPath(entry.prefab),
                footprint = Bounds(entry.settings.footprintXZ), entry.settings.maximumSlope,
                entry.settings.hasEntrance, entry.settings.blocksMovement
            }).ToArray();
        }

        [CliCommand("map_preview_placement", "Check a prefab placement without applying it.", Effect = CommandEffect.ReadOnly)]
        public static object PreviewPlacement(
            [CliArg("entry", "Palette entry ID", Required = true)] string entry,
            [CliArg("x", "World X in meters", Required = true)] float x,
            [CliArg("z", "World Z in meters", Required = true)] float z,
            [CliArg("yaw", "World yaw in degrees")] float yaw = 0,
            [CliArg("y", "World Y for prefabs with terrain snapping disabled")] float y = 0)
        {
            var map = Active(out _);
            var check = MapPrefabAuthoring.Preview(map, ResolveResourceEntry(map, entry), new Vector3(x, y, z), yaw);
            return new { canPlace = check.CanPlace, reason = check.Failure.ToString(), check.Message,
                position = Point(check.Position), footprint = check.Footprint?.Select(Point).ToArray() };
        }

        [CliCommand("map_place_prefab", "Place a prefab from the active map palette.", Effect = CommandEffect.Additive)]
        public static object PlacePrefab(
            [CliArg("entry", "Palette entry ID", Required = true)] string entry,
            [CliArg("x", "World X in meters", Required = true)] float x,
            [CliArg("z", "World Z in meters", Required = true)] float z,
            [CliArg("yaw", "World yaw in degrees")] float yaw = 0,
            [CliArg("y", "World Y for prefabs with terrain snapping disabled")] float y = 0)
        {
            var map = Active(out _);
            return Placement(MapPrefabAuthoring.Place(map, ResolveResourceEntry(map, entry), new Vector3(x, y, z), yaw));
        }

        private static string ResolveResourceEntry(MapTerrainRoot map, string id)
        {
            if (map.PrefabPalette == null || map.PrefabPalette.GetEntry(id) != null) return id;
            var resource = MapResourceLibrary.Load()?.resources.FirstOrDefault(record => record.id == id);
            return map.PrefabPalette.Entries.FirstOrDefault(entry => entry.prefab == resource?.asset)?.Id ?? id;
        }

        [CliCommand("map_move_prefab", "Move a placed prefab using its placement ID.", Effect = CommandEffect.Idempotent)]
        public static object MovePrefab(
            [CliArg("id", "Placement ID", Required = true)] string id,
            [CliArg("x", "World X in meters", Required = true)] float x,
            [CliArg("z", "World Z in meters", Required = true)] float z,
            [CliArg("yaw", "World yaw in degrees")] float yaw = 0,
            [CliArg("y", "World Y for prefabs with terrain snapping disabled")] float y = 0)
        {
            var map = Active(out _);
            var placement = FindPlacement(map, id);
            MapPrefabAuthoring.Move(map, placement, new Vector3(x, y, z), yaw);
            return Placement(placement);
        }

        [CliCommand("map_lock_prefab", "Set whether a prefab placement is locked.", Effect = CommandEffect.Idempotent)]
        public static object LockPrefab(
            [CliArg("id", "Placement ID", Required = true)] string id,
            [CliArg("locked", "Lock or unlock the placement", Required = true)] bool locked)
        {
            var map = Active(out _);
            var placement = FindPlacement(map, id);
            MapPrefabAuthoring.SetLocked(map, placement, locked);
            return Placement(placement);
        }

        [CliCommand("map_remove_prefab", "Remove an unlocked prefab placement.", Effect = CommandEffect.Destructive)]
        public static object RemovePrefab([CliArg("id", "Placement ID", Required = true)] string id)
        {
            var map = Active(out _);
            MapPrefabAuthoring.Remove(map, FindPlacement(map, id));
            return new { mapId = map.MapId, removedId = id, needsNavigationBake = true, needsFoliageBake = true };
        }

        [CliCommand("map_save", "Persist the active map scene and its referenced authoring assets.", Effect = CommandEffect.Destructive)]
        public static object Save()
        {
            var map = Active(out _);
            MapWorkspace.Save(map);
            return new { mapId = map.MapId, scene = map.gameObject.scene.path };
        }

        private static MapTerrainRoot Active(out TerrainData data)
        {
            var map = MapWorkspace.ActiveMap;
            data = MapWorkspace.GetData(map);
            return map;
        }

        private static void RequireEditMode()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play mode before opening a map.");
        }

        private static object Point(Vector3 value) => new { value.x, value.y, value.z };

        private static object PointXZ(Vector2 value) => new { x = value.x, z = value.y };

        private static object Bounds(Rect value) => new { x = value.x, z = value.y, value.width, depth = value.height };

        private static object RecipeResult(TerrainHeightRecipe recipe) => new
        {
            recipe.seed, recipe.baseHeight, recipe.amplitude, recipe.frequency,
            flatRegion = recipe.useFlatRegion ? new
            {
                bounds = Bounds(recipe.flatRegion.normalizedBounds), recipe.flatRegion.heightMeters, recipe.flatRegion.falloff
            } : null
        };

        private static object Placement(MapPrefabPlacement placement) => new
        {
            id = placement.Id, entryId = placement.EntryId, name = placement.name,
            position = Point(placement.transform.position), yaw = placement.transform.eulerAngles.y, locked = placement.Locked,
            entrance = placement.Settings.hasEntrance ? Point(placement.EntrancePosition) : null
        };

        private static MapPrefabPlacement FindPlacement(MapTerrainRoot map, string id)
            => map.GetComponentsInChildren<MapPrefabPlacement>().FirstOrDefault(placement => placement.Id == id)
                ?? throw new ArgumentException("Unknown placement ID in the active map.");

        private static int Index(float normalized, int count) => Mathf.Min(Mathf.FloorToInt(normalized * count), count - 1);

        private static Rect NormalizedRect(float x, float z, float width, float depth)
        {
            if (!(x >= 0 && z >= 0 && width > 0 && depth > 0 && x + width <= 1 && z + depth <= 1 &&
                x + width > x && z + depth > z))
                throw new ArgumentException("The rectangle must fit in normalized XZ bounds (0 to 1).");
            return new Rect(x, z, width, depth);
        }

        private static TerrainLayer Surface(TerrainData data, int index)
        {
            var layers = data.terrainLayers;
            if (index < 0 || index >= layers.Length || layers[index] == null)
                throw new ArgumentException("Select a terrain layer index returned by map_inspect.");
            return layers[index];
        }

        private static T LoadAsset<T>(string path, string extension) where T : UnityEngine.Object
            => AssetDatabase.LoadAssetAtPath<T>(AssetPath(path, extension))
                ?? throw new ArgumentException($"The project asset does not contain a {typeof(T).Name}.");

        private static string MapAssetPath(string path, string extension)
        {
            path = AssetPath(path, extension);
            if (!path.StartsWith(MapWorkspace.MapsFolder + "/", StringComparison.Ordinal))
                throw new ArgumentException("The scene must be inside Assets/Maps.");
            return path;
        }

        private static string AssetPath(string path, string extension)
        {
            path = path?.Replace('\\', '/');
            if (path == null || !path.StartsWith("Assets/", StringComparison.Ordinal) || path.Contains(':') ||
                !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ||
                path.Split('/').Any(segment => segment.Length == 0 || segment == "." || segment == ".."))
                throw new ArgumentException($"Use a project-relative {extension} asset path inside Assets.");
            return path;
        }
    }
}
