using System;
using System.Collections.Generic;
using System.IO;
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

        public static MapNavigationGrid Bake(MapTerrainRoot map)
        {
            TerrainData data = MapWorkspace.GetData(map);
            if (string.IsNullOrEmpty(map.gameObject.scene.path))
                throw new InvalidOperationException("Save the map scene before baking navigation.");
            MapNavigation navigation = GetOrCreate(map);
            float cell = navigation.cellSize;
            float radius = navigation.agentRadius;
            ValidateSettings(cell, radius, navigation.maximumSlope, navigation.maximumStep);
            Vector3 size = data.size;
            Vector3 origin = map.Terrain.GetPosition();
            int width = Mathf.CeilToInt(size.x / cell);
            int depth = Mathf.CeilToInt(size.z / cell);
            if ((long)width * depth > 1000000)
                throw new ArgumentException("Increase the cell size to keep the grid below one million cells.");

            var heights = new float[width * depth];
            var blocked = new byte[heights.Length];
            var transitions = new byte[heights.Length];
            int holesResolution = data.holesResolution;
            bool[,] surface = data.GetHoles(0, 0, holesResolution, holesResolution);
            var footprints = new List<Vector3[]>();
            foreach (var placement in map.GetComponentsInChildren<MapPrefabPlacement>())
                if (placement.Settings.blocksMovement)
                    footprints.Add(placement.FootprintCorners());
            float clearance = radius + cell * 0.707107f;
            // Road surfaces replace the ground height where they are higher, and their own grade replaces terrain steepness.
            MapRoad[] roads = map.GetComponentsInChildren<MapRoad>();
            var onRoad = new bool[heights.Length];
            for (int z = 0; z < depth; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    int index = z * width + x;
                    float localX = (x + 0.5f) * cell;
                    float localZ = (z + 0.5f) * cell;
                    var point = new Vector2(origin.x + localX, origin.z + localZ);
                    heights[index] = origin.y + data.GetInterpolatedHeight(localX / size.x, localZ / size.z);
                    foreach (MapRoad road in roads)
                        if (road.TrySampleSurface(point, out float roadHeight, out _) && roadHeight > heights[index] - 0.5f)
                        {
                            heights[index] = Mathf.Max(heights[index], roadHeight);
                            onRoad[index] = true;
                        }
                    NavigationBlock reason = NavigationBlock.None;
                    if (localX < radius || localX + radius >= size.x || localZ < radius || localZ + radius >= size.z)
                        reason |= NavigationBlock.Boundary;
                    if (ContainsHole(surface, holesResolution, localX, localZ, size, clearance))
                        reason |= NavigationBlock.Hole;
                    foreach (var footprint in footprints)
                        if (MapFoliageAuthoring.NearFootprint(point, footprint, clearance))
                            reason |= NavigationBlock.Prefab;
                    foreach (Rect area in navigation.manualBlocksXZ)
                    {
                        var nearest = new Vector2(Mathf.Clamp(point.x, area.xMin, area.xMax),
                            Mathf.Clamp(point.y, area.yMin, area.yMax));
                        if ((point - nearest).sqrMagnitude <= clearance * clearance)
                            reason |= NavigationBlock.Manual;
                    }
                    blocked[index] = (byte)reason;
                }
            }
            for (int z = 0; z < depth; z++)
                for (int x = 0; x < width; x++)
                {
                    int index = z * width + x;
                    if (x + 1 < width)
                        Connect(index, index + 1, 0, 2, (x + 1) * cell / size.x, (z + 0.5f) * cell / size.z);
                    if (z + 1 < depth)
                        Connect(index, index + width, 1, 3, (x + 0.5f) * cell / size.x, (z + 1) * cell / size.z);
                }

            string folder = Path.GetDirectoryName(map.gameObject.scene.path)?.Replace('\\', '/');
            string assetPath = $"{folder}/{Path.GetFileNameWithoutExtension(map.gameObject.scene.path)} Navigation.asset";
            var grid = AssetDatabase.LoadAssetAtPath<MapNavigationGrid>(assetPath);
            if (grid == null)
            {
                if (AssetDatabase.LoadMainAssetAtPath(assetPath) != null)
                    throw new IOException($"'{assetPath}' is already used by another asset.");
                grid = ScriptableObject.CreateInstance<MapNavigationGrid>();
                AssetDatabase.CreateAsset(grid, assetPath);
            }
            Undo.RecordObject(navigation, "Bake navigation grid");
            Undo.RegisterCompleteObjectUndo(grid, "Bake navigation grid");
            grid.SetData(origin, cell, width, depth, heights, blocked, transitions);
            navigation.SetGrid(grid);
            EditorUtility.SetDirty(grid);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return grid;

            void Connect(int a, int b, int forward, int reverse, float u, float v)
            {
                if (blocked[a] != 0 || blocked[b] != 0)
                    return;
                float delta = Mathf.Abs(heights[a] - heights[b]);
                if (delta > navigation.maximumStep || Mathf.Atan2(delta, cell) * Mathf.Rad2Deg > navigation.maximumSlope ||
                    (!(onRoad[a] && onRoad[b]) && data.GetSteepness(u, v) > navigation.maximumSlope))
                    return;
                transitions[a] |= (byte)(1 << forward);
                transitions[b] |= (byte)(1 << reverse);
            }
        }

        internal static void ValidateSettings(float cell, float radius, float slope, float step)
        {
            if (!(cell >= 0.1f && float.IsFinite(cell) && radius >= 0 && float.IsFinite(radius) &&
                slope >= 0 && slope < 90 && step >= 0 && float.IsFinite(step)))
                throw new ArgumentException("Check the navigation cell size, radius, slope and step limits.");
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
