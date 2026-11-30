using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PWTA.MapTool
{
    public static partial class MapPipelineCommands
    {
        [CliCommand("map_add_foliage_region", "Add a seeded foliage region for a prefab and a Terrain Layer.", Effect = CommandEffect.Additive)]
        public static object AddFoliageRegion(
            [CliArg("name", "Foliage region name", Required = true)] string name,
            [CliArg("prefab", "Project .prefab path or meadow_grass sample", Required = true)] string prefab,
            [CliArg("surface", "Terrain Layer index", Required = true)] int surface,
            [CliArg("x", "Normalized minimum X")] float x = 0,
            [CliArg("z", "Normalized minimum Z")] float z = 0,
            [CliArg("width", "Normalized width")] float width = 1,
            [CliArg("depth", "Normalized depth")] float depth = 1,
            [CliArg("seed", "Placement seed")] int seed = 397,
            [CliArg("density", "Probability multiplier from 0 to 1")] float density = 0.65f,
            [CliArg("spacing", "Minimum spacing in meters")] float spacing = 0.65f,
            [CliArg("maximum_slope", "Maximum terrain slope in degrees")] float maximumSlope = 35,
            [CliArg("clustering", "0 = even spread, 1 = dense clumps with clearings between")] float clustering = 0.5f,
            [CliArg("cluster_scale", "Typical clump size in meters (at least 1)")] float clusterScale = 14,
            [CliArg("edge_falloff", "Meters over which density fades at region edges inside the terrain")] float edgeFalloff = 3,
            [CliArg("scale_min", "Smallest instance scale")] float scaleMin = 0.75f,
            [CliArg("scale_max", "Largest instance scale; clumps grow toward it")] float scaleMax = 1.3f)
        {
            var map = Active(out var data);
            var bounds = NormalizedRect(x, z, width, depth);
            var layer = Surface(data, surface);
            if (string.IsNullOrWhiteSpace(name) || !(density >= 0 && density <= 1) ||
                !(spacing >= 0.15f && float.IsFinite(spacing)) || !(maximumSlope >= 0 && maximumSlope <= 90) ||
                !Unit(clustering) || !(clusterScale >= 1 && float.IsFinite(clusterScale)) ||
                !(edgeFalloff >= 0 && float.IsFinite(edgeFalloff)) ||
                !(scaleMin > 0 && scaleMax >= scaleMin && float.IsFinite(scaleMax)))
                throw new ArgumentException("Check the foliage name, density, spacing, slope, clustering, edge falloff and scale range.");
            var asset = FoliagePrefab(prefab);
            var rule = new MapFoliageRegion
            {
                label = name, prefab = asset, normalizedBounds = bounds, surface = layer,
                seed = seed, density = density, minimumSpacing = spacing, maximumSlope = maximumSlope,
                clustering = clustering, clusterScale = clusterScale, edgeFalloff = edgeFalloff,
                scaleRange = new Vector2(scaleMin, scaleMax)
            };
            MapFoliageAuthoring.AddRegion(map, rule);
            return new { mapId = map.MapId, id = rule.Id, name, bounds = Bounds(bounds) };
        }

        [CliCommand("map_bake_foliage", "Preview or regenerate a foliage region by ID.", Effect = CommandEffect.Destructive)]
        public static object BakeFoliage(
            [CliArg("id", "Foliage region ID", Required = true)] string id,
            [CliArg("preview", "Count candidates without changing baked instances")] bool preview = false)
        {
            var map = Active(out _);
            var layer = map.GetComponent<MapFoliageLayer>();
            var rule = layer?.regions.Find(region => region != null && region.Id == id);
            if (rule == null)
                throw new ArgumentException("Unknown foliage region ID in the active map.");
            int count = preview ? MapFoliageAuthoring.Preview(map, layer, rule).Count
                : MapFoliageAuthoring.Generate(map, layer, rule);
            return new { mapId = map.MapId, id, count, preview };
        }

        [CliCommand("map_plant_foliage", "Plant a manual instance at the terrain surface; region bakes preserve it.", Effect = CommandEffect.Additive)]
        public static object PlantFoliage(
            [CliArg("prefab", "Project .prefab path or meadow_grass sample", Required = true)] string prefab,
            [CliArg("x", "World X in meters", Required = true)] float x,
            [CliArg("z", "World Z in meters", Required = true)] float z,
            [CliArg("yaw", "World yaw in degrees")] float yaw = 0,
            [CliArg("scale", "Uniform instance scale")] float scale = 1)
        {
            var map = Active(out var data);
            var origin = map.Terrain.GetPosition();
            float u = (x - origin.x) / data.size.x, v = (z - origin.z) / data.size.z;
            if (!(u >= 0 && u <= 1 && v >= 0 && v <= 1) ||
                data.IsHole(Index(u, data.holesResolution), Index(v, data.holesResolution)) ||
                !(scale > 0 && float.IsFinite(scale) && float.IsFinite(yaw)))
                throw new ArgumentException("Choose a solid terrain position, finite rotation and positive scale.");
            var position = new Vector3(x, origin.y + data.GetInterpolatedHeight(u, v), z);
            var asset = FoliagePrefab(prefab);
            MapFoliageAuthoring.AddManual(map, new[] { new MapFoliageInstance { prefab = asset, position = position, yaw = yaw, scale = scale } });
            return new { mapId = map.MapId, position = Point(position) };
        }

        [CliCommand("map_exclude_foliage", "Preserve a world XZ rectangle free of generated foliage.", Effect = CommandEffect.Destructive)]
        public static object ExcludeFoliage(
            [CliArg("x", "Minimum world X", Required = true)] float x,
            [CliArg("z", "Minimum world Z", Required = true)] float z,
            [CliArg("width", "Width in meters", Required = true)] float width,
            [CliArg("depth", "Depth in meters", Required = true)] float depth)
        {
            var map = Active(out _);
            var bounds = new Rect(x, z, width, depth);
            MapFoliageAuthoring.Exclude(map, bounds);
            return new { mapId = map.MapId, bounds = Bounds(bounds) };
        }

        [CliCommand("map_set_fog", "Set scene fog in the active map.", Effect = CommandEffect.Destructive)]
        public static object SetFog(
            [CliArg("density", "Exponential fog density from 0 (off) to 1", Required = true)] float density,
            [CliArg("red", "Red component from 0 to 1")] float red = 0.54f,
            [CliArg("green", "Green component from 0 to 1")] float green = 0.59f,
            [CliArg("blue", "Blue component from 0 to 1")] float blue = 0.64f)
        {
            var map = Active(out _);
            if (!Unit(density) || !Unit(red) || !Unit(green) || !Unit(blue))
                throw new ArgumentException("Fog density and color components must be between 0 and 1.");
            RenderSettings.fog = density > 0;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(red, green, blue);
            RenderSettings.fogDensity = density;
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return new { mapId = map.MapId, density, red, green, blue };
        }

        [CliCommand("map_set_route_landmarks", "Set the entrance and plaza used by connectivity checks.", Effect = CommandEffect.Idempotent)]
        public static object SetRouteLandmarks(
            [CliArg("entrance_x", "Entrance world X", Required = true)] float entranceX,
            [CliArg("entrance_z", "Entrance world Z", Required = true)] float entranceZ,
            [CliArg("plaza_x", "Plaza world X", Required = true)] float plazaX,
            [CliArg("plaza_z", "Plaza world Z", Required = true)] float plazaZ)
        {
            var map = Active(out var data);
            var origin = map.Terrain.GetPosition();
            if (!Unit((entranceX - origin.x) / data.size.x) || !Unit((entranceZ - origin.z) / data.size.z) ||
                !Unit((plazaX - origin.x) / data.size.x) || !Unit((plazaZ - origin.z) / data.size.z))
                throw new ArgumentException("The entrance and plaza must be inside the map.");
            var navigation = MapNavigationAuthoring.GetOrCreate(map);
            Undo.RecordObject(navigation, "Set route landmarks");
            navigation.entranceXZ = new Vector2(entranceX, entranceZ);
            navigation.plazaXZ = new Vector2(plazaX, plazaZ);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return new { mapId = map.MapId, entrance = PointXZ(navigation.entranceXZ), plaza = PointXZ(navigation.plazaXZ) };
        }

        [CliCommand("map_configure_navigation", "Set navigation cell size, agent radius, slope and step limits.", Effect = CommandEffect.Idempotent)]
        public static object ConfigureNavigation(
            [CliArg("cell_size", "Cell size in meters")] float cell = 0.5f,
            [CliArg("agent_radius", "Agent radius in meters")] float radius = 0.3f,
            [CliArg("maximum_slope", "Maximum slope in degrees")] float slope = 40,
            [CliArg("maximum_step", "Maximum step in meters")] float step = 0.35f)
        {
            var map = Active(out _);
            MapNavigationAuthoring.ValidateSettings(cell, radius, slope, step);
            var navigation = MapNavigationAuthoring.GetOrCreate(map);
            Undo.RecordObject(navigation, "Configure map navigation");
            navigation.cellSize = cell;
            navigation.agentRadius = radius;
            navigation.maximumSlope = slope;
            navigation.maximumStep = step;
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return new { mapId = map.MapId, navigation.cellSize, navigation.agentRadius,
                navigation.maximumSlope, navigation.maximumStep, needsNavigationBake = true };
        }

        [CliCommand("map_add_navigation_mask", "Add a manual world XZ block to use on the next navigation bake.", Effect = CommandEffect.Additive)]
        public static object AddNavigationMask(
            [CliArg("x", "Minimum world X", Required = true)] float x,
            [CliArg("z", "Minimum world Z", Required = true)] float z,
            [CliArg("width", "Width in meters", Required = true)] float width,
            [CliArg("depth", "Depth in meters", Required = true)] float depth)
        {
            var map = Active(out _);
            var bounds = new Rect(x, z, width, depth);
            MapNavigationAuthoring.AddManualBlock(map, bounds);
            return new { mapId = map.MapId, bounds = Bounds(bounds), needsNavigationBake = true };
        }

        [CliCommand("map_bake_navigation", "Bake the active terrain, prefab footprints and manual masks into an A* grid.", Effect = CommandEffect.Destructive)]
        public static object BakeNavigation()
        {
            var map = Active(out _);
            var grid = MapNavigationAuthoring.Bake(map);
            return new { mapId = map.MapId, grid.Width, grid.Depth, grid.CellSize, asset = AssetDatabase.GetAssetPath(grid) };
        }

        [CliCommand("map_find_route", "Query a world XZ route on the last baked grid.", Effect = CommandEffect.ReadOnly)]
        public static object FindRoute(
            [CliArg("start_x", "Start world X", Required = true)] float startX,
            [CliArg("start_z", "Start world Z", Required = true)] float startZ,
            [CliArg("end_x", "Destination world X", Required = true)] float endX,
            [CliArg("end_z", "Destination world Z", Required = true)] float endZ,
            [CliArg("include_points", "Return path points as well as connectivity and length")] bool includePoints = false)
        {
            var navigation = BakedNavigation(Active(out _));
            return DescribeRoute(navigation.Grid, new Vector3(startX, 0, startZ), new Vector3(endX, 0, endZ),
                "Destination", null, includePoints);
        }

        [CliCommand("map_check_connections", "Check baked routes from the entrance to the plaza and each prefab entrance.", Effect = CommandEffect.ReadOnly)]
        public static object CheckConnections(
            [CliArg("include_points", "Include path points for each destination")] bool includePoints = false)
        {
            var map = Active(out _);
            var navigation = BakedNavigation(map);
            var grid = navigation.Grid;
            var start = new Vector3(navigation.entranceXZ.x, 0, navigation.entranceXZ.y);
            var plaza = new Vector3(navigation.plazaXZ.x, 0, navigation.plazaXZ.y);
            var routes = new List<RouteResult> { DescribeRoute(grid, start, plaza, "Plaza", null, includePoints) };
            foreach (var placement in map.GetComponentsInChildren<MapPrefabPlacement>())
                if (placement.Settings.hasEntrance)
                    routes.Add(DescribeRoute(grid, start, placement.EntrancePosition, placement.name, placement.Id, includePoints));
            return new { mapId = map.MapId, reachable = routes.Count(route => route.reachable), total = routes.Count, routes };
        }

        [CliCommand("map_navigation_image", "Return a top-down PNG of the baked navigation masks. North is up.", Effect = CommandEffect.ReadOnly)]
        public static object NavigationImage()
        {
            var grid = BakedNavigation(Active(out _)).Grid;
            int stride = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(grid.Width, grid.Depth) / 256f));
            int width = Mathf.CeilToInt((float)grid.Width / stride), height = Mathf.CeilToInt((float)grid.Depth / stride);
            var pixels = new Color32[width * height];
            for (int z = 0; z < grid.Depth; z++)
                for (int x = 0; x < grid.Width; x++)
                {
                    int pixel = z / stride * width + x / stride;
                    NavigationBlock block = grid.BlockAt(x, z);
                    if (block != NavigationBlock.None)
                        pixels[pixel] = (block & NavigationBlock.Manual) != 0 ? new Color32(213, 65, 201, 255) :
                            (block & NavigationBlock.Hole) != 0 ? new Color32(60, 132, 229, 255) :
                            (block & NavigationBlock.Prefab) != 0 ? new Color32(222, 71, 68, 255) : new Color32(110, 110, 110, 255);
                    else if (pixels[pixel].a == 0)
                        pixels[pixel] = new Color32(34, 48, 40, 255);
                }
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                texture.SetPixels32(pixels);
                texture.Apply(false);
                return new { width, height, mimeType = "image/png", base64 = Convert.ToBase64String(texture.EncodeToPNG()) };
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static GameObject FoliagePrefab(string path)
        {
            var resource = MapResourceLibrary.Load()?.resources.FirstOrDefault(record => record.id == path);
            if (resource != null) path = AssetDatabase.GetAssetPath(resource.asset);
            var prefab = path == "meadow_grass" ? MapFoliageSample.GetPrefab() : LoadAsset<GameObject>(path, ".prefab");
            MapFoliageAuthoring.ValidatePrefab(prefab);
            return prefab;
        }

        private static bool Unit(float value) => value >= 0 && value <= 1;

        private static MapNavigation BakedNavigation(MapTerrainRoot map)
        {
            var navigation = map.GetComponent<MapNavigation>();
            if (navigation == null || navigation.Grid == null)
                throw new InvalidOperationException("Bake navigation before checking connections.");
            return navigation;
        }

        private sealed class RouteResult
        {
            public string name, placementId, reason, startMask, destinationMask;
            public object start, destination;
            public bool reachable;
            public int cells;
            public float meters;
            public object[] points;
        }

        private static RouteResult DescribeRoute(MapNavigationGrid grid, Vector3 start, Vector3 end,
            string label, string placementId, bool includePoints)
        {
            var path = new List<Vector3>();
            bool found = grid.TryFindPath(start, end, path);
            var startMask = grid.BlockAt(start);
            var endMask = grid.BlockAt(end);
            string reason = found ? null : startMask != NavigationBlock.None ? "StartBlocked" :
                endMask != NavigationBlock.None ? "DestinationBlocked" : "Disconnected";
            return new RouteResult
            {
                name = label, placementId = placementId, start = Point(start), destination = Point(end),
                reachable = found, reason = reason, startMask = startMask.ToString(), destinationMask = endMask.ToString(),
                cells = path.Count, meters = found ? (path.Count - 1) * grid.CellSize : 0,
                points = includePoints ? path.Select(Point).ToArray() : null
            };
        }
    }
}
