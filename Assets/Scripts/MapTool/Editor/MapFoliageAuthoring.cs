using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PWTA.MapTool
{
    public static class MapFoliageAuthoring
    {
        public static MapFoliageLayer GetOrCreate(MapTerrainRoot map)
        {
            MapWorkspace.GetData(map);
            var layer = map.GetComponent<MapFoliageLayer>() ?? Undo.AddComponent<MapFoliageLayer>(map.gameObject);
            if (!map.TryGetComponent<MapFoliageRenderer>(out _))
                Undo.AddComponent<MapFoliageRenderer>(map.gameObject);
            return layer;
        }

        public static List<MapFoliageInstance> Preview(MapTerrainRoot map, MapFoliageLayer layer, MapFoliageRegion rule)
        {
            TerrainData data = RequireLayer(map, layer);
            Rect area = rule.normalizedBounds;
            if (!layer.HasRegion(rule.Id))
                throw new ArgumentException("The region does not belong to this foliage layer.");
            ValidateRegion(rule);
            int channel = Array.IndexOf(data.terrainLayers, rule.surface);
            if (rule.surface == null || channel < 0)
                throw new ArgumentException("Select a Terrain Layer assigned to this terrain.");

            var output = new List<MapFoliageInstance>();
            Vector3 size = data.size;
            Vector3 origin = map.Terrain.GetPosition();
            float minSpacing = rule.minimumSpacing;
            var worldArea = new Rect(origin.x + area.xMin * size.x, origin.z + area.yMin * size.z,
                area.width * size.x, area.height * size.z);
            if (worldArea.width * worldArea.height * PoissonDensity / (minSpacing * minSpacing) > MaximumSamples)
                throw new ArgumentException("Split the region or increase spacing to keep it below 500,000 samples.");

            float[,,] weights = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
            var footprints = new List<(Vector3[] Corners, float Padding)>();
            foreach (var placement in map.GetComponentsInChildren<MapPrefabPlacement>())
                footprints.Add((placement.FootprintCorners(), placement.Settings.foliageExclusion));
            MapRoad[] roads = map.GetComponentsInChildren<MapRoad>();
            var occupied = new Dictionary<Vector2Int, List<Vector2>>();
            foreach (var instance in layer.AllInstances(exceptRegion: rule.Id))
                Occupy(occupied, XZ(instance.position), minSpacing);
            // Prefab tree objects keep their space and a clearance circle. This region's own untouched objects are
            // about to be replaced, so they do not count.
            var clearances = new List<(Vector2 Center, float Radius)>();
            foreach (var tree in map.GetComponentsInChildren<MapFoliageTreeObject>(true))
            {
                if (tree.RegionId == rule.Id && !tree.KeepOnRegenerate)
                    continue;
                Vector2 center = XZ(tree.transform.position);
                Occupy(occupied, center, minSpacing);
                if (tree.Clearance > 0)
                    clearances.Add((center, tree.Clearance));
            }

            // The rule seed is mixed with the region ID so regions that share the default seed differ.
            var random = new System.Random(rule.seed ^ StableHash(rule.Id));
            var noiseOffset = new Vector2(Next(random) * 4096 + 0.37f, Next(random) * 4096 + 0.71f);
            var terrainArea = new Rect(origin.x, origin.z, size.x, size.z);
            foreach (Vector2 point in PoissonDisc(worldArea, minSpacing, random))
            {
                float acceptance = Next(random);
                float yaw = Next(random) * 360;
                float scaleRoll = Next(random);
                float u = (point.x - origin.x) / size.x;
                float v = (point.y - origin.z) / size.z;
                float clump = Fbm((point + noiseOffset) / rule.clusterScale);
                float probability = Weight(weights, u, v, channel) * rule.density *
                    Mathf.Lerp(1, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.35f, 0.65f, clump)), rule.clustering) *
                    EdgeFade(point, worldArea, terrainArea, rule.edgeFalloff, noiseOffset);
                if (acceptance >= probability ||
                    data.GetSteepness(u, v) > rule.maximumSlope ||
                    data.IsHole(Mathf.Min((int)(u * data.holesResolution), data.holesResolution - 1),
                        Mathf.Min((int)(v * data.holesResolution), data.holesResolution - 1)))
                    continue;

                if (layer.exclusionZonesXZ.Exists(rect => rect.Contains(point)) ||
                    footprints.Exists(footprint => NearFootprint(point, footprint.Corners, footprint.Padding)) ||
                    clearances.Exists(clearance => (clearance.Center - point).sqrMagnitude < clearance.Radius * clearance.Radius) ||
                    Array.Exists(roads, road => road.Covers(point)) ||
                    IsOccupied(occupied, point, minSpacing))
                    continue;
                // Plants near clump centres grow a little larger.
                float scaleT = Mathf.Clamp01(scaleRoll * 0.7f + Mathf.Lerp(0.5f, clump, rule.clustering) * 0.3f);
                float scale = Mathf.Lerp(rule.scaleRange.x, rule.scaleRange.y, scaleT);
                var position = new Vector3(point.x, origin.y + data.GetInterpolatedHeight(u, v), point.y);
                output.Add(new MapFoliageInstance { prefab = rule.prefab, position = position, yaw = yaw, scale = scale });
                Occupy(occupied, point, minSpacing);
            }
            return output;
        }

        private const int MaximumSamples = 500000;
        // Approximate points per square spacing produced by Bridson sampling.
        private const float PoissonDensity = 0.7f;

        /// <summary>Bridson Poisson-disc sampling in a world XZ rectangle; deterministic for a given random state.</summary>
        internal static List<Vector2> PoissonDisc(Rect area, float spacing, System.Random random, int attempts = 16)
        {
            var points = new List<Vector2>();
            if (area.width <= 0 || area.height <= 0 || spacing <= 0)
                return points;
            float cell = spacing / Mathf.Sqrt(2);
            int columns = Mathf.Max(1, Mathf.CeilToInt(area.width / cell));
            int rows = Mathf.Max(1, Mathf.CeilToInt(area.height / cell));
            var grid = new int[columns * rows];
            for (int i = 0; i < grid.Length; i++)
                grid[i] = -1;
            var active = new List<int>();
            float spacingSquared = spacing * spacing;

            void Add(Vector2 point)
            {
                int gx = Mathf.Min((int)((point.x - area.xMin) / cell), columns - 1);
                int gz = Mathf.Min((int)((point.y - area.yMin) / cell), rows - 1);
                grid[gz * columns + gx] = points.Count;
                active.Add(points.Count);
                points.Add(point);
            }

            bool Fits(Vector2 point)
            {
                if (point.x < area.xMin || point.y < area.yMin || point.x >= area.xMax || point.y >= area.yMax)
                    return false;
                int gx = Mathf.Min((int)((point.x - area.xMin) / cell), columns - 1);
                int gz = Mathf.Min((int)((point.y - area.yMin) / cell), rows - 1);
                for (int z = Mathf.Max(0, gz - 2); z <= Mathf.Min(rows - 1, gz + 2); z++)
                    for (int x = Mathf.Max(0, gx - 2); x <= Mathf.Min(columns - 1, gx + 2); x++)
                    {
                        int index = grid[z * columns + x];
                        if (index >= 0 && (points[index] - point).sqrMagnitude < spacingSquared)
                            return false;
                    }
                return true;
            }

            Add(new Vector2(area.xMin + Next(random) * area.width, area.yMin + Next(random) * area.height));
            while (active.Count > 0)
            {
                int slot = random.Next(active.Count);
                Vector2 center = points[active[slot]];
                bool placed = false;
                for (int attempt = 0; attempt < attempts; attempt++)
                {
                    float angle = Next(random) * Mathf.PI * 2;
                    // Uniform by area across the annulus [spacing, 2 * spacing].
                    float distance = spacing * Mathf.Sqrt(1 + 3 * Next(random));
                    var candidate = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * distance;
                    if (!Fits(candidate))
                        continue;
                    Add(candidate);
                    placed = true;
                    break;
                }
                if (!placed)
                {
                    active[slot] = active[active.Count - 1];
                    active.RemoveAt(active.Count - 1);
                }
            }
            return points;
        }

        private static float Fbm(Vector2 p)
        {
            float sum = 0, amplitude = 0.5f, total = 0;
            for (int octave = 0; octave < 3; octave++)
            {
                sum += Mathf.PerlinNoise(p.x, p.y) * amplitude;
                total += amplitude;
                p = new Vector2(p.x * 2.03f + 17.1f, p.y * 2.03f + 5.3f);
                amplitude *= 0.5f;
            }
            return sum / total;
        }

        private static float EdgeFade(Vector2 point, Rect region, Rect terrain, float falloff, Vector2 noiseOffset)
        {
            if (falloff <= 0)
                return 1;
            const float tolerance = 0.01f;
            float distance = float.MaxValue;
            if (region.xMin > terrain.xMin + tolerance) distance = Mathf.Min(distance, point.x - region.xMin);
            if (region.xMax < terrain.xMax - tolerance) distance = Mathf.Min(distance, region.xMax - point.x);
            if (region.yMin > terrain.yMin + tolerance) distance = Mathf.Min(distance, point.y - region.yMin);
            if (region.yMax < terrain.yMax - tolerance) distance = Mathf.Min(distance, region.yMax - point.y);
            if (distance == float.MaxValue)
                return 1;
            // Noise breaks up the straight border so the fade line wanders.
            float wobble = (Mathf.PerlinNoise((point.x + noiseOffset.y) * 0.2f, (point.y + noiseOffset.x) * 0.2f) - 0.5f) * falloff;
            return Mathf.SmoothStep(0, 1, Mathf.Clamp01((distance + wobble) / falloff));
        }

        private static int StableHash(string value)
        {
            unchecked
            {
                int hash = (int)2166136261;
                if (value != null)
                    foreach (char character in value)
                        hash = (hash ^ character) * 16777619;
                return hash;
            }
        }

        /// <summary>Most prefab objects one region may create; denser foliage belongs in the layer or on the terrain.</summary>
        public const int MaximumObjects = 5000;

        public static int Generate(MapTerrainRoot map, MapFoliageLayer layer, MapFoliageRegion rule)
        {
            var result = Preview(map, layer, rule);
            if (rule.output == MapFoliageOutput.PrefabObjects && result.Count > MaximumObjects)
                throw new ArgumentException($"This region would create {result.Count} prefab objects (limit {MaximumObjects}). " +
                    "Use the Instanced output for dense foliage, or raise the spacing.");
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Generate foliage region");
            Undo.RegisterCompleteObjectUndo(layer, "Generate foliage region");
            if (rule.output == MapFoliageOutput.PrefabObjects)
            {
                var root = GetOrCreateTreeRoot(map);
                RemoveGeneratedObjects(root, rule.Id);
                layer.Replace(rule.Id, new List<MapFoliageInstance>());
                foreach (var instance in result)
                    SpawnObject(root, rule, instance);
            }
            else
            {
                // The region may have been a prefab-object region before; drop its untouched objects.
                var root = FindTreeRoot(map);
                if (root != null)
                    RemoveGeneratedObjects(root, rule.Id);
                layer.Replace(rule.Id, result);
            }
            Undo.CollapseUndoOperations(undoGroup);
            Changed(layer);
            return result.Count;
        }

        public static MapFoliageTreeRoot FindTreeRoot(MapTerrainRoot map) =>
            map.GetComponentInChildren<MapFoliageTreeRoot>(true);

        /// <summary>Returns the map's Foliage Trees root, creating it (directly under the map root) when missing.</summary>
        public static MapFoliageTreeRoot GetOrCreateTreeRoot(MapTerrainRoot map)
        {
            MapWorkspace.GetData(map);
            var existing = FindTreeRoot(map);
            if (existing != null)
                return existing;
            var go = new GameObject(MapFoliageTreeRoot.RootName);
            Undo.RegisterCreatedObjectUndo(go, "Create Foliage Trees root");
            go.transform.SetParent(map.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return Undo.AddComponent<MapFoliageTreeRoot>(go);
        }

        /// <summary>Spawns one prefab instance for a generated foliage instance and marks it for its region.</summary>
        internal static MapFoliageTreeObject SpawnObject(MapFoliageTreeRoot root, MapFoliageRegion rule, MapFoliageInstance instance) =>
            SpawnObject(root, instance.prefab, instance.position, instance.yaw, instance.scale, rule.Id, rule.objectClearance);

        public static MapFoliageTreeObject SpawnObject(MapFoliageTreeRoot root, GameObject prefab, Vector3 position,
            float yaw, float scale, string regionId, float clearance)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
            if (go == null)
                throw new InvalidOperationException($"Unity could not instantiate '{prefab.name}'.");
            go.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            go.transform.localScale = MapFoliagePrefabs.WorldScale(prefab, scale, scale);
            var marker = go.AddComponent<MapFoliageTreeObject>();
            marker.Initialize(regionId, clearance);
            Undo.RegisterCreatedObjectUndo(go, "Spawn foliage object");
            return marker;
        }

        /// <summary>Destroys the region's generated objects that the author has not moved, pinned or otherwise edited.</summary>
        internal static int RemoveGeneratedObjects(MapFoliageTreeRoot root, string regionId)
        {
            int removed = 0;
            foreach (var tree in root.GetComponentsInChildren<MapFoliageTreeObject>(true))
            {
                if (tree.RegionId != regionId || tree.KeepOnRegenerate)
                    continue;
                Undo.DestroyObjectImmediate(tree.gameObject);
                removed++;
            }
            return removed;
        }

        public static void AddRegion(MapTerrainRoot map, MapFoliageRegion rule)
        {
            ValidateRegion(rule);
            var layer = GetOrCreate(map);
            Undo.RecordObject(layer, "Add foliage region");
            layer.AddRegion(rule);
            Changed(layer);
        }

        public static void AddManual(MapTerrainRoot map, IEnumerable<MapFoliageInstance> instances)
        {
            var incoming = new List<MapFoliageInstance>(instances);
            if (incoming.Exists(instance => !instance.IsValid))
                throw new ArgumentException("A foliage instance has an invalid position, rotation or scale.");
            var layer = GetOrCreate(map);
            Undo.RegisterCompleteObjectUndo(layer, "Add manual foliage");
            layer.AddManual(incoming);
            Changed(layer);
        }

        public static void Exclude(MapTerrainRoot map, Rect worldXZ)
        {
            if (!(worldXZ.width > 0 && worldXZ.height > 0 && float.IsFinite(worldXZ.xMin) &&
                float.IsFinite(worldXZ.xMax) && float.IsFinite(worldXZ.yMin) && float.IsFinite(worldXZ.yMax)))
                throw new ArgumentException("Enter a valid exclusion rectangle.");
            var layer = GetOrCreate(map);
            Undo.RegisterCompleteObjectUndo(layer, "Exclude foliage area");
            layer.Exclude(worldXZ);
            Changed(layer);
        }

        /// <summary>Throws when the region's settings or prefab cannot generate foliage.</summary>
        public static void ValidateRegion(MapFoliageRegion rule)
        {
            string problem = rule.Problem();
            if (problem != null)
                throw new ArgumentException(problem);
            ValidatePrefab(rule.prefab);
        }

        /// <summary>
        /// Why <paramref name="prefab"/> cannot be baked into terrain trees, or null. Generation still works; the terrain
        /// bake skips such prefabs, so prefab-object regions warn about it.
        /// </summary>
        public static string TerrainTreeProblem(GameObject prefab) => MapFoliageTerrainBake.TerrainTreeProblem(prefab);

        public static void ValidatePrefab(GameObject prefab)
        {
            if (prefab == null || !PrefabUtility.IsPartOfPrefabAsset(prefab))
                throw new ArgumentException("Assign a foliage prefab asset.");
            foreach (MeshFilter filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh != null && filter.TryGetComponent<MeshRenderer>(out var renderer) &&
                    Array.Exists(renderer.sharedMaterials, material => material != null))
                    return;
            throw new ArgumentException("The foliage prefab needs a mesh and material.");
        }

        private static TerrainData RequireLayer(MapTerrainRoot map, MapFoliageLayer layer)
        {
            TerrainData data = MapWorkspace.GetData(map);
            if (layer == null || layer.gameObject != map.gameObject)
                throw new ArgumentException("Select a foliage layer belonging to the active map.");
            return data;
        }

        private static float Weight(float[,,] data, float u, float v, int channel)
        {
            float x = u * (data.GetLength(1) - 1);
            float z = v * (data.GetLength(0) - 1);
            int ix = (int)x;
            int iz = (int)z;
            int nextX = Mathf.Min(ix + 1, data.GetLength(1) - 1);
            int nextZ = Mathf.Min(iz + 1, data.GetLength(0) - 1);
            return Mathf.Lerp(Mathf.Lerp(data[iz, ix, channel], data[iz, nextX, channel], x - ix),
                Mathf.Lerp(data[nextZ, ix, channel], data[nextZ, nextX, channel], x - ix), z - iz);
        }

        internal static bool NearFootprint(Vector2 point, Vector3[] corners, float padding)
        {
            float radiusSquared = Mathf.Max(0, padding) * Mathf.Max(0, padding);
            bool positive = false;
            bool negative = false;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector2 a = XZ(corners[i]);
                Vector2 edge = XZ(corners[(i + 1) % corners.Length]) - a;
                Vector2 offset = point - a;
                float cross = edge.x * offset.y - edge.y * offset.x;
                positive |= cross > 0.0001f;
                negative |= cross < -0.0001f;
                if (edge.sqrMagnitude > 0 &&
                    (offset - edge * Mathf.Clamp01(Vector2.Dot(offset, edge) / edge.sqrMagnitude)).sqrMagnitude <= radiusSquared)
                    return true;
            }
            return positive != negative;
        }

        private static bool IsOccupied(Dictionary<Vector2Int, List<Vector2>> occupied, Vector2 point, float spacing)
        {
            Vector2Int cell = Cell(point, spacing);
            for (int z = -1; z <= 1; z++)
                for (int x = -1; x <= 1; x++)
                    if (occupied.TryGetValue(cell + new Vector2Int(x, z), out var positions))
                        foreach (Vector2 position in positions)
                            if ((position - point).sqrMagnitude < spacing * spacing)
                                return true;
            return false;
        }

        private static void Occupy(Dictionary<Vector2Int, List<Vector2>> occupied, Vector2 point, float spacing)
        {
            Vector2Int cell = Cell(point, spacing);
            if (!occupied.TryGetValue(cell, out var bucket))
                occupied.Add(cell, bucket = new List<Vector2>());
            bucket.Add(point);
        }

        private static Vector2Int Cell(Vector2 point, float spacing) => Vector2Int.FloorToInt(point / spacing);
        private static Vector2 XZ(Vector3 position) => new Vector2(position.x, position.z);
        private static float Next(System.Random random) => (float)random.NextDouble();

        internal static void Changed(MapFoliageLayer layer)
        {
            EditorUtility.SetDirty(layer);
            EditorSceneManager.MarkSceneDirty(layer.gameObject.scene);
            SceneView.RepaintAll();
        }
    }
}
