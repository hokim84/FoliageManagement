using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PWTA.MapTool
{
    public static class MapNavigationAuthoring
    {
        public static MapNavigation GetOrCreate(MapTerrainRoot map)
        {
            MapWorkspace.GetData(map);
            if (map.TryGetComponent<MapNavigation>(out var navigation))
                return navigation;
            navigation = Undo.AddComponent<MapNavigation>(map.gameObject);
            Vector3 origin = map.Terrain.GetPosition();
            Vector3 size = map.Terrain.terrainData.size;
            navigation.entranceXZ = new Vector2(origin.x + size.x * 0.5f, origin.z + size.z * 0.025f);
            navigation.plazaXZ = new Vector2(origin.x + size.x * 0.5f, origin.z + size.z * 0.39f);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return navigation;
        }

        public static void AddManualBlock(MapTerrainRoot map, Rect area)
        {
            if (!(area.width > 0 && area.height > 0 && float.IsFinite(area.xMin) && float.IsFinite(area.yMin) &&
                float.IsFinite(area.xMax) && float.IsFinite(area.yMax)))
                throw new ArgumentException("Enter a valid manual block rectangle.");
            var navigation = GetOrCreate(map);
            Undo.RecordObject(navigation, "Add navigation block");
            navigation.manualBlocksXZ.Add(area);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        /// <summary>What a bake left out and which outlines it used, for reports.</summary>
        public sealed class BakeSummary
        {
            /// <summary>Objects not recorded because no profile is stopped by them.</summary>
            public int passableObjects;
            public List<string> footprintPrefabs = new List<string>();
            public int fittedPrefabs;
            public List<string> warnings = new List<string>();
        }

        public static MapNavigationGrid Bake(MapTerrainRoot map) => Bake(map, out _);

        public static MapNavigationGrid Bake(MapTerrainRoot map, out BakeSummary summary)
        {
            TerrainData data = MapWorkspace.GetData(map);
            if (string.IsNullOrEmpty(map.gameObject.scene.path))
                throw new InvalidOperationException("Save the map scene before baking navigation.");
            MapNavigation navigation = GetOrCreate(map);
            float cell = navigation.cellSize;
            ValidateCellSize(cell);
            Undo.RecordObject(navigation, "Bake navigation grid");
            ValidateProfiles(navigation.profiles);
            Vector3 size = data.size;
            Vector3 origin = map.Terrain.GetPosition();
            int width = Mathf.CeilToInt(size.x / cell);
            int depth = Mathf.CeilToInt(size.z / cell);
            if ((long)width * depth > 1000000)
                throw new ArgumentException("Increase the cell size to keep the grid below one million cells.");

            int count = width * depth;
            var heights = new float[count];
            var slopes = new byte[count];
            var edgeEast = new byte[count];
            var edgeNorth = new byte[count];
            var surfaces = new byte[count];
            var cover = new byte[count];
            var holeCells = new byte[count];
            int holesResolution = data.holesResolution;
            bool[,] solid = data.GetHoles(0, 0, holesResolution, holesResolution);
            MapRoad[] roads = map.GetComponentsInChildren<MapRoad>();
            MapNavSurface[] layerSurfaces = LayerSurfaces(navigation, data);
            float[,,] alphamaps = data.alphamapLayers > 0 ? data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight) : null;
            byte[] areas = AreaSurfaces(map, origin, cell, width, depth);

            for (int z = 0; z < depth; z++)
                for (int x = 0; x < width; x++)
                {
                    int index = z * width + x;
                    float localX = (x + 0.5f) * cell;
                    float localZ = (z + 0.5f) * cell;
                    float u = localX / size.x, v = localZ / size.z;
                    var point = new Vector2(origin.x + localX, origin.z + localZ);
                    heights[index] = origin.y + data.GetInterpolatedHeight(u, v);
                    bool onRoad = false;
                    // Road surfaces replace the ground height where they are higher, and their own grade replaces terrain steepness.
                    foreach (MapRoad road in roads)
                        if (road.TrySampleSurface(point, out float roadHeight, out _) && roadHeight > heights[index] - 0.5f)
                        {
                            heights[index] = Mathf.Max(heights[index], roadHeight);
                            onRoad = true;
                        }
                    slopes[index] = Slope(data.GetSteepness(u, v));
                    edgeEast[index] = x + 1 < width ? Slope(data.GetSteepness((x + 1) * cell / size.x, v)) : (byte)0;
                    edgeNorth[index] = z + 1 < depth ? Slope(data.GetSteepness(u, (z + 1) * cell / size.z)) : (byte)0;
                    if (ContainsHole(solid, holesResolution, localX, localZ, size, cell * 0.49f))
                        holeCells[index] = 1;
                    MapNavSurface surface = onRoad ? MapNavSurface.Road
                        : areas[index] != byte.MaxValue ? (MapNavSurface)areas[index]
                        : DominantSurface(alphamaps, layerSurfaces, u, v);
                    surfaces[index] = (byte)surface;
                }

            var collector = new MapObjectCollector(navigation);
            collector.Collect(map);
            foreach (Vector2 plant in collector.coverPoints)
            {
                int x = Mathf.FloorToInt((plant.x - origin.x) / cell), z = Mathf.FloorToInt((plant.y - origin.z) / cell);
                if (x >= 0 && z >= 0 && x < width && z < depth && cover[z * width + x] < byte.MaxValue)
                    cover[z * width + x]++;
            }
            var objects = BakeObjects(map, collector, new Rect(origin.x, origin.z, size.x, size.z));

            var grid = LoadOrCreateAsset<MapNavigationGrid>(map, "Navigation");
            Undo.RegisterCompleteObjectUndo(grid, "Bake navigation grid");
            grid.SetBakedData(new MapNavBakeData
            {
                origin = origin, cellSize = cell, width = width, depth = depth, terrainSize = new Vector2(size.x, size.z),
                heights = heights, slopes = slopes, edgeSlopeEast = edgeEast, edgeSlopeNorth = edgeNorth,
                surfaces = surfaces, cover = cover, holes = holeCells, objects = objects,
                profiles = navigation.profiles, recordedStep = collector.recordedStep
            });
            summary = new BakeSummary
            {
                passableObjects = collector.passableObjects,
                footprintPrefabs = collector.footprintPrefabs.Select(prefab => prefab.name).OrderBy(name => name).ToList(),
                fittedPrefabs = collector.fittedPrefabs.Count,
                warnings = ClearanceWarnings(navigation.profiles, cell)
            };
            foreach (string warning in summary.warnings)
                Debug.LogWarning(warning, navigation);
            grid.BakeAreas();
            navigation.SetGrid(grid);
            EditorUtility.SetDirty(grid);
            EditorUtility.SetDirty(navigation);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return grid;
        }

        internal static void ValidateProfiles(List<MapNavProfile> profiles)
        {
            if (profiles == null || profiles.Count == 0)
                throw new ArgumentException("Add at least one navigation profile.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var profile in profiles)
            {
                if (profile == null || string.IsNullOrWhiteSpace(profile.name))
                    throw new ArgumentException("Every navigation profile needs a name.");
                if (!names.Add(profile.name))
                    throw new ArgumentException($"Two navigation profiles are called '{profile.name}'.");
                if (!(profile.radius >= 0 && float.IsFinite(profile.radius) && profile.maxSlope >= 0 && profile.maxSlope < 90 &&
                    profile.maxStep >= 0 && float.IsFinite(profile.maxStep)))
                    throw new ArgumentException($"Profile '{profile.name}' needs a radius and step of 0 or more and a slope below 90°.");
                if (profile.surfaceCosts == null || profile.surfaceCosts.Length < MapNavProfile.SurfaceCount ||
                    Array.Exists(profile.surfaceCosts, cost => !(cost >= 0 && float.IsFinite(cost))))
                    throw new ArgumentException($"Profile '{profile.name}' needs {MapNavProfile.SurfaceCount} surface costs of 0 or more.");
                if (!(profile.coverCost >= 0 && float.IsFinite(profile.coverCost)))
                    throw new ArgumentException($"Profile '{profile.name}' has an invalid cover cost.");
                if (!(profile.clearanceMargin >= 0 && float.IsFinite(profile.clearanceMargin)))
                    throw new ArgumentException($"Profile '{profile.name}' needs a clearance margin of 0 or more.");
            }
        }

        /// <summary>One route from a start to a destination on the baked grid.</summary>
        public sealed class RouteCheck
        {
            public string name, placementId;
            public Vector3 start, destination;
            public bool reachable;
            public NavigationBlock startBlock, destinationBlock;
            /// <summary>Cell centres from start to destination (empty when unreachable).</summary>
            public readonly List<Vector3> path = new List<Vector3>();

            public string Reason => reachable ? null : startBlock != NavigationBlock.None ? "StartBlocked" :
                destinationBlock != NavigationBlock.None ? "DestinationBlocked" : "Disconnected";

            public float Meters
            {
                get
                {
                    float meters = 0;
                    for (int i = 1; i < path.Count; i++)
                        meters += Vector2.Distance(new Vector2(path[i - 1].x, path[i - 1].z), new Vector2(path[i].x, path[i].z));
                    return meters;
                }
            }
        }

        public static RouteCheck CheckRoute(MapNavigationGrid grid, MapNavProfile profile, Vector3 start, Vector3 destination,
            string name = "Destination", string placementId = null)
        {
            var route = new RouteCheck { name = name, placementId = placementId, start = start, destination = destination };
            route.reachable = grid.TryFindPath(profile, start, destination, route.path);
            route.startBlock = grid.BlockAt(profile, start);
            route.destinationBlock = grid.BlockAt(profile, destination);
            return route;
        }

        /// <summary>Routes from the map's entrance to its plaza and to every placement entrance, on the baked grid.</summary>
        public static List<RouteCheck> CheckConnections(MapTerrainRoot map, MapNavProfile profile)
        {
            var navigation = map.GetComponent<MapNavigation>();
            if (navigation == null || navigation.Grid == null)
                throw new InvalidOperationException("Bake navigation before checking connections.");
            var grid = navigation.Grid;
            var start = new Vector3(navigation.entranceXZ.x, 0, navigation.entranceXZ.y);
            var routes = new List<RouteCheck>
            {
                CheckRoute(grid, profile, start, new Vector3(navigation.plazaXZ.x, 0, navigation.plazaXZ.y), "Plaza")
            };
            foreach (var placement in map.GetComponentsInChildren<MapPrefabPlacement>())
                if (placement.Settings.hasEntrance)
                    routes.Add(CheckRoute(grid, profile, start, placement.EntrancePosition, placement.name, placement.Id));
            return routes;
        }

        /// <summary>Profiles whose clearance margin lets a straight step between open cells brush an obstacle.</summary>
        public static List<string> ClearanceWarnings(IEnumerable<MapNavProfile> profiles, float cell)
        {
            var result = new List<string>();
            foreach (var profile in profiles)
            {
                float safe = profile.SafeClearanceMargin(cell);
                if (profile.clearanceMargin < safe - 1e-4f)
                    result.Add($"Navigation profile '{profile.name}': clearance margin {profile.clearanceMargin:0.###} m is below " +
                        $"{safe:0.###} m, so paths may brush obstacles at corners.");
            }
            return result;
        }

        /// <summary>Surface type per Terrain Layer: explicit rules first, then a guess from the layer name.</summary>
        internal static MapNavSurface[] LayerSurfaces(MapNavigation navigation, TerrainData data)
        {
            var layers = data.terrainLayers;
            var result = new MapNavSurface[layers.Length];
            for (int i = 0; i < layers.Length; i++)
            {
                var rule = navigation.surfaceRules?.Find(entry => entry != null && entry.layer != null && entry.layer == layers[i]);
                result[i] = rule != null ? rule.surface : GuessSurface(layers[i] != null ? layers[i].name : "");
            }
            return result;
        }

        internal static MapNavSurface GuessSurface(string layerName)
        {
            string name = (layerName ?? "").ToLowerInvariant();
            if (name.Contains("water")) return MapNavSurface.ShallowWater;
            if (name.Contains("mud")) return MapNavSurface.Mud;
            if (name.Contains("sand")) return MapNavSurface.Sand;
            if (name.Contains("road") || name.Contains("path") || name.Contains("track")) return MapNavSurface.Road;
            if (name.Contains("rock") || name.Contains("cliff") || name.Contains("stone")) return MapNavSurface.Rock;
            return MapNavSurface.Ground;
        }

        private static MapNavSurface DominantSurface(float[,,] alphamaps, MapNavSurface[] layerSurfaces, float u, float v)
        {
            if (alphamaps == null || layerSurfaces.Length == 0)
                return MapNavSurface.Ground;
            int ax = Mathf.Min((int)(u * alphamaps.GetLength(1)), alphamaps.GetLength(1) - 1);
            int az = Mathf.Min((int)(v * alphamaps.GetLength(0)), alphamaps.GetLength(0) - 1);
            int best = 0;
            int layers = Mathf.Min(alphamaps.GetLength(2), layerSurfaces.Length);
            for (int i = 1; i < layers; i++)
                if (alphamaps[az, ax, i] > alphamaps[az, ax, best])
                    best = i;
            return layerSurfaces[best];
        }

        /// <summary>Surface per cell from <see cref="MapNavArea"/> meshes projected straight down; 255 where there is none.</summary>
        private static byte[] AreaSurfaces(MapTerrainRoot map, Vector3 origin, float cell, int width, int depth)
        {
            var result = new byte[width * depth];
            for (int i = 0; i < result.Length; i++)
                result[i] = byte.MaxValue;
            foreach (var area in map.gameObject.scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MapNavArea>()))
            {
                Mesh mesh = area.Mesh;
                if (mesh == null || !mesh.isReadable && !Application.isEditor)
                    continue;
                Vector3[] vertices = mesh.vertices;
                int[] triangles = mesh.triangles;
                Matrix4x4 matrix = area.transform.localToWorldMatrix;
                for (int t = 0; t + 2 < triangles.Length; t += 3)
                {
                    Vector3 a = matrix.MultiplyPoint3x4(vertices[triangles[t]]);
                    Vector3 b = matrix.MultiplyPoint3x4(vertices[triangles[t + 1]]);
                    Vector3 c = matrix.MultiplyPoint3x4(vertices[triangles[t + 2]]);
                    int minX = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x, c.x) - origin.x) / cell));
                    int maxX = Mathf.Min(width - 1, Mathf.FloorToInt((Mathf.Max(a.x, b.x, c.x) - origin.x) / cell));
                    int minZ = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.z, b.z, c.z) - origin.z) / cell));
                    int maxZ = Mathf.Min(depth - 1, Mathf.FloorToInt((Mathf.Max(a.z, b.z, c.z) - origin.z) / cell));
                    for (int z = minZ; z <= maxZ; z++)
                        for (int x = minX; x <= maxX; x++)
                        {
                            var p = new Vector2(origin.x + (x + 0.5f) * cell, origin.z + (z + 0.5f) * cell);
                            if (InTriangle(p, new Vector2(a.x, a.z), new Vector2(b.x, b.z), new Vector2(c.x, c.z)))
                                result[z * width + x] = (byte)area.surface;
                        }
                }
            }
            return result;
        }

        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(p, a, b), d2 = Cross(p, b, c), d3 = Cross(p, c, a);
            bool negative = d1 < 0 || d2 < 0 || d3 < 0, positive = d1 > 0 || d2 > 0 || d3 > 0;
            return !(negative && positive);
        }

        private static float Cross(Vector2 p, Vector2 a, Vector2 b) => (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);

        /// <summary>
        /// Writes the collected objects into the map's object index ("&lt;scene&gt; Objects.asset") and links them to their
        /// scene objects through the map root's <see cref="MapObjectRoot"/>.
        /// </summary>
        private static MapObjectIndex BakeObjects(MapTerrainRoot map, MapObjectCollector collector, Rect area)
        {
            var index = LoadOrCreateAsset<MapObjectIndex>(map, "Objects");
            Undo.RegisterCompleteObjectUndo(index, "Bake map objects");
            index.SetBakedData(collector.records, collector.parts, area);
            if (!map.TryGetComponent<MapObjectRoot>(out var root))
                root = Undo.AddComponent<MapObjectRoot>(map.gameObject);
            Undo.RecordObject(root, "Bake map objects");
            root.SetBakedData(index, collector.sceneObjects);
            EditorUtility.SetDirty(index);
            EditorUtility.SetDirty(root);
            return index;
        }

        /// <summary>The map's "&lt;scene name&gt; &lt;suffix&gt;.asset" next to its scene, created when missing.</summary>
        private static T LoadOrCreateAsset<T>(MapTerrainRoot map, string suffix) where T : ScriptableObject
        {
            string folder = Path.GetDirectoryName(map.gameObject.scene.path)?.Replace('\\', '/');
            string assetPath = $"{folder}/{Path.GetFileNameWithoutExtension(map.gameObject.scene.path)} {suffix}.asset";
            var asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (asset != null)
                return asset;
            if (AssetDatabase.LoadMainAssetAtPath(assetPath) != null)
                throw new IOException($"'{assetPath}' is already used by another asset.");
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, assetPath);
            return asset;
        }

        private static byte Slope(float degrees) => (byte)Mathf.Clamp(Mathf.RoundToInt(degrees * 2), 0, 255);

        internal static void ValidateCellSize(float cell)
        {
            if (!(cell >= 0.1f && float.IsFinite(cell)))
                throw new ArgumentException("The navigation cell size must be at least 0.1 m.");
        }

        private static bool ContainsHole(bool[,] surface, int resolution, float x, float z, Vector3 size, float clearance)
        {
            int minX = Mathf.Clamp(Mathf.FloorToInt((x - clearance) / size.x * resolution), 0, resolution - 1);
            int maxX = Mathf.Clamp(Mathf.FloorToInt((x + clearance) / size.x * resolution), 0, resolution - 1);
            int minZ = Mathf.Clamp(Mathf.FloorToInt((z - clearance) / size.z * resolution), 0, resolution - 1);
            int maxZ = Mathf.Clamp(Mathf.FloorToInt((z + clearance) / size.z * resolution), 0, resolution - 1);
            for (int row = minZ; row <= maxZ; row++)
                for (int col = minX; col <= maxX; col++)
                    if (!surface[row, col])
                        return true;
            return false;
        }
    }
}
