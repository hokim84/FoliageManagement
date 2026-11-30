using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PWTA.MapTool
{
    public enum MapPlacementFailure
    {
        None, PaletteEntry, InvalidFootprint, OutsideTerrain, TerrainHole, TooSteep, Overlap, Locked
    }

    public readonly struct MapPlacementCheck
    {
        public MapPlacementFailure Failure { get; }
        public string Message { get; }
        public Vector3 Position { get; }
        public Vector3[] Footprint { get; }
        public bool CanPlace => Failure == MapPlacementFailure.None;

        internal MapPlacementCheck(MapPlacementFailure failure, string message, Vector3 position, Vector3[] footprint = null)
        {
            Failure = failure;
            Message = message;
            Position = position;
            Footprint = footprint;
        }
    }

    public static class MapPrefabAuthoring
    {
        public static List<MapPrefabEntry> Search(MapPrefabPalette palette, string query)
        {
            var matches = new List<MapPrefabEntry>();
            if (palette == null)
                return matches;
            string[] terms = (query ?? "").Split(new[] { ',', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (MapPrefabEntry entry in palette.Entries)
            {
                if (entry == null || entry.prefab == null)
                    continue;
                if (Array.TrueForAll(terms, term => Contains(entry.DisplayName, term) ||
                    entry.tags != null && Array.Exists(entry.tags, tag => Contains(tag, term))))
                    matches.Add(entry);
            }
            return matches;
        }

        public static void SetPalette(MapTerrainRoot map, MapPrefabPalette palette)
        {
            MapWorkspace.GetData(map);
            if (palette != null && !AssetDatabase.Contains(palette))
                throw new ArgumentException("Save the palette as a project asset before assigning it.");
            if (map.PrefabPalette == palette)
                return;
            Undo.RecordObject(map, "Assign map prefab palette");
            map.SetPrefabPalette(palette);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        public static MapPlacementCheck Preview(MapTerrainRoot map, string entryId, Vector3 position, float yaw)
        {
            TerrainData data = MapWorkspace.GetData(map);
            MapPrefabEntry entry = map.PrefabPalette != null ? map.PrefabPalette.GetEntry(entryId) : null;
            if (entry == null || entry.prefab == null || !PrefabUtility.IsPartOfPrefabAsset(entry.prefab) ||
                entry.prefab.transform.parent != null || entry.prefab.TryGetComponent<MapPrefabPlacement>(out _))
                return Fail(MapPlacementFailure.PaletteEntry, "Select a prefab asset root from the active palette.", position);
            Matrix4x4 matrix = PlacementMatrix(map.transform, position, yaw, entry.prefab.transform.localScale);
            return Check(map, data, entry.settings, matrix, position, yaw, null);
        }

        public static MapPrefabPlacement Place(MapTerrainRoot map, string entryId, Vector3 position, float yaw)
        {
            MapPlacementCheck check = Preview(map, entryId, position, yaw);
            RequireValid(check);
            MapPrefabEntry entry = map.PrefabPalette.GetEntry(entryId);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(entry.prefab, map.transform);
            if (instance == null)
                throw new InvalidOperationException("Unity could not instantiate the selected prefab.");
            try
            {
                instance.transform.SetPositionAndRotation(check.Position, Quaternion.Euler(0, yaw, 0));
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
                var placement = instance.AddComponent<MapPrefabPlacement>();
                placement.Initialize(Guid.NewGuid().ToString("N"), map.PrefabPalette, entry);
                Undo.RegisterCreatedObjectUndo(instance, "Place map prefab");
                EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
                return placement;
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(instance);
                throw;
            }
        }

        public static MapPlacementCheck PreviewMove(MapTerrainRoot map, MapPrefabPlacement placement, Vector3 position, float yaw)
        {
            TerrainData data = GetPlacementData(map, placement);
            if (placement.Locked)
                return Fail(MapPlacementFailure.Locked, "Unlock this placement before moving it.", position);
            Matrix4x4 matrix = PlacementMatrix(placement.transform.parent, position, yaw, placement.transform.localScale);
            return Check(map, data, placement.Settings, matrix, position, yaw, placement);
        }

        public static void Move(MapTerrainRoot map, MapPrefabPlacement placement, Vector3 position, float yaw)
        {
            var check = PreviewMove(map, placement, position, yaw);
            RequireValid(check);
            Undo.RecordObject(placement.transform, "Move map prefab");
            placement.transform.SetPositionAndRotation(check.Position, Quaternion.Euler(0, yaw, 0));
            PrefabUtility.RecordPrefabInstancePropertyModifications(placement.transform);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        public static void SetLocked(MapTerrainRoot map, MapPrefabPlacement placement, bool locked)
        {
            GetPlacementData(map, placement);
            Undo.RecordObject(placement, "Change placement lock");
            placement.SetLocked(locked);
            PrefabUtility.RecordPrefabInstancePropertyModifications(placement);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        public static void Remove(MapTerrainRoot map, MapPrefabPlacement placement)
        {
            GetPlacementData(map, placement);
            if (placement.Locked)
                throw new InvalidOperationException("Unlock this placement before removing it.");
            Undo.DestroyObjectImmediate(placement.gameObject);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        private static MapPlacementCheck Check(MapTerrainRoot map, TerrainData data, MapPrefabSettings settings,
            Matrix4x4 matrix, Vector3 position, float yaw, MapPrefabPlacement ignored)
        {
            Rect footprint = settings.footprintXZ;
            if (!Finite(position) || !float.IsFinite(yaw) ||
                !float.IsFinite(footprint.xMin) || !float.IsFinite(footprint.xMax) ||
                !float.IsFinite(footprint.yMin) || !float.IsFinite(footprint.yMax) ||
                footprint.width <= 0 || footprint.height <= 0 ||
                !(settings.maximumSlope >= 0 && settings.maximumSlope <= 90) ||
                !float.IsFinite(settings.minimumSpacing) || settings.minimumSpacing < 0)
                return Fail(MapPlacementFailure.InvalidFootprint, "The footprint, position or slope settings are invalid.", position);

            Terrain terrain = map.Terrain;
            Vector3 origin = terrain.GetPosition();
            Vector3 size = data.size;
            if (settings.snapToTerrain)
            {
                float height = terrain.SampleHeight(position) + origin.y;
                matrix.m13 += height - position.y;
                position.y = height;
            }
            Vector3[] corners = MapPrefabPlacement.FootprintCorners(matrix, footprint);
            foreach (Vector3 corner in corners)
                if (corner.x < origin.x || corner.x > origin.x + size.x ||
                    corner.z < origin.z || corner.z > origin.z + size.z)
                    return Fail(MapPlacementFailure.OutsideTerrain, $"Footprint leaves the terrain at {corner:F2}.", corner, corners);

            float width = Vector3.Distance(corners[0], corners[1]);
            float length = Vector3.Distance(corners[0], corners[3]);
            if (!(width > 0.001f && length > 0.001f) || !Finite(corners[0]) || !Finite(corners[2]))
                return Fail(MapPlacementFailure.InvalidFootprint, "The prefab scale collapses its footprint.", position, corners);

            Vector3 sampleScale = data.heightmapScale;
            float spacing = Mathf.Min(sampleScale.x, sampleScale.z, size.x / data.holesResolution, size.z / data.holesResolution);
            int samplesX = Mathf.Clamp(Mathf.CeilToInt(width / spacing), 2, 2048);
            int samplesZ = Mathf.Clamp(Mathf.CeilToInt(length / spacing), 2, 2048);
            for (int z = 0; z <= samplesZ; z++)
            {
                Vector3 left = Vector3.Lerp(corners[0], corners[3], (float)z / samplesZ);
                Vector3 right = Vector3.Lerp(corners[1], corners[2], (float)z / samplesZ);
                for (int x = 0; x <= samplesX; x++)
                {
                    Vector3 point = Vector3.Lerp(left, right, (float)x / samplesX);
                    float u = Mathf.Clamp01((point.x - origin.x) / size.x);
                    float v = Mathf.Clamp01((point.z - origin.z) / size.z);
                    int holeX = Mathf.Min((int)(u * data.holesResolution), data.holesResolution - 1);
                    int holeZ = Mathf.Min((int)(v * data.holesResolution), data.holesResolution - 1);
                    if (data.IsHole(holeX, holeZ))
                        return Fail(MapPlacementFailure.TerrainHole, $"The footprint crosses a terrain hole at {point:F2}.", point, corners);
                    float slope = data.GetSteepness(u, v);
                    if (slope > settings.maximumSlope)
                        return Fail(MapPlacementFailure.TooSteep, $"Slope {slope:F1}° exceeds {settings.maximumSlope:F1}° at {point:F2}.", point, corners);
                }
            }

            foreach (MapPrefabPlacement placement in map.GetComponentsInChildren<MapPrefabPlacement>(true))
            {
                if (placement == ignored)
                    continue;
                float gap = Mathf.Max(settings.minimumSpacing, placement.Settings.minimumSpacing);
                if (Overlaps(corners, placement.FootprintCorners(), gap))
                    return Fail(MapPlacementFailure.Overlap, $"Footprint or spacing conflicts with '{placement.name}'.", position, corners);
            }

            return new MapPlacementCheck(MapPlacementFailure.None, "Ready to place.", position, corners);
        }

        private static bool Overlaps(Vector3[] first, Vector3[] second, float gap) =>
            !HasSeparatingAxis(first, second, gap) && !HasSeparatingAxis(second, first, gap);

        private static Matrix4x4 PlacementMatrix(Transform parent, Vector3 position, float yaw, Vector3 scale)
        {
            Vector3 localPosition = parent.InverseTransformPoint(position);
            Quaternion localRotation = Quaternion.Inverse(parent.rotation) * Quaternion.Euler(0, yaw, 0);
            return parent.localToWorldMatrix * Matrix4x4.TRS(localPosition, localRotation, scale);
        }

        private static bool HasSeparatingAxis(Vector3[] first, Vector3[] second, float gap)
        {
            for (int edge = 0; edge < 2; edge++)
            {
                Vector3 delta = first[edge + 1] - first[edge];
                Vector3 normal = new Vector3(-delta.z, 0, delta.x).normalized;
                if (normal == Vector3.zero)
                    continue;
                Range(first, normal, out float firstMin, out float firstMax);
                Range(second, normal, out float secondMin, out float secondMax);
                if (firstMax + gap <= secondMin + 0.0001f || secondMax + gap <= firstMin + 0.0001f)
                    return true;
            }
            return false;
        }

        private static void Range(Vector3[] corners, Vector3 axis, out float minimum, out float maximum)
        {
            minimum = maximum = Vector3.Dot(corners[0], axis);
            for (int i = 1; i < corners.Length; i++)
            {
                float point = Vector3.Dot(corners[i], axis);
                minimum = Mathf.Min(minimum, point);
                maximum = Mathf.Max(maximum, point);
            }
        }

        private static TerrainData GetPlacementData(MapTerrainRoot map, MapPrefabPlacement placement)
        {
            TerrainData data = MapWorkspace.GetData(map);
            if (placement == null || placement.transform == map.transform || !placement.transform.IsChildOf(map.transform))
                throw new ArgumentException("Select a placement belonging to the active map.");
            return data;
        }

        private static void RequireValid(MapPlacementCheck check)
        {
            if (!check.CanPlace)
                throw new InvalidOperationException(check.Message);
        }

        private static MapPlacementCheck Fail(MapPlacementFailure failure, string message, Vector3 position,
            Vector3[] corners = null) => new MapPlacementCheck(failure, message, position, corners);

        private static bool Contains(string value, string term) =>
            value != null && value.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool Finite(Vector3 value) =>
            float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
    }
}
