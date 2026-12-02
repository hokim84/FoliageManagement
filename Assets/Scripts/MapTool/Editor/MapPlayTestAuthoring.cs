using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>Adds the play-mode tester to a map and makes sure the map has a current navigation grid before Play.</summary>
    [InitializeOnLoad]
    public static class MapPlayTestAuthoring
    {
        public const string TesterName = "Play Tester";

        static MapPlayTestAuthoring()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode)
                    BakeMissingGrids();
            };
        }

        /// <summary>Add or move the map's tester. Without a point it starts at the navigation entrance.</summary>
        public static MapPlayTester Place(MapTerrainRoot map, MapPlayTester.BodyKind body, Vector2? worldXZ = null)
        {
            if (map == null)
                throw new InvalidOperationException("Open a map created by Map Workspace.");
            var navigation = MapNavigationAuthoring.GetOrCreate(map);
            Vector2 xz = worldXZ ?? navigation.entranceXZ;
            var terrain = map.Terrain;
            Vector3 size = terrain.terrainData.size, origin = terrain.GetPosition();
            if (xz.x < origin.x || xz.y < origin.z || xz.x > origin.x + size.x || xz.y > origin.z + size.z)
                throw new ArgumentException("The tester start must be inside the map.");

            var tester = map.GetComponentInChildren<MapPlayTester>(true);
            if (tester == null)
            {
                var created = new GameObject(TesterName);
                Undo.RegisterCreatedObjectUndo(created, "Add play tester");
                Undo.SetTransformParent(created.transform, map.transform, "Add play tester");
                tester = Undo.AddComponent<MapPlayTester>(created);
            }
            Undo.RecordObject(tester.transform, "Place play tester");
            var start = new Vector3(xz.x, 0, xz.y);
            start.y = terrain.SampleHeight(start) + origin.y;
            // Face into the map from the entrance.
            Vector2 toPlaza = navigation.plazaXZ - xz;
            float yaw = toPlaza.sqrMagnitude > 0.01f ? Mathf.Atan2(toPlaza.x, toPlaza.y) * Mathf.Rad2Deg : 0;
            tester.transform.SetPositionAndRotation(start, Quaternion.Euler(0, yaw, 0));
            var serialized = new SerializedObject(tester);
            serialized.FindProperty("body").enumValueIndex = (int)body;
            serialized.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return tester;
        }

        private static void BakeMissingGrids()
        {
            foreach (var tester in UnityEngine.Object.FindObjectsByType<MapPlayTester>(FindObjectsInactive.Exclude))
            {
                var map = tester.GetComponentInParent<MapTerrainRoot>();
                if (map == null)
                    continue;
                var navigation = map.GetComponent<MapNavigation>();
                if (navigation != null && navigation.Grid != null && !navigation.Grid.NeedsRebake)
                    continue;
                try
                {
                    var grid = MapNavigationAuthoring.Bake(map);
                    Debug.Log($"Map play tester: baked the missing or outdated navigation grid for '{map.name}' ({grid.Width} × {grid.Depth} cells). Save the map to keep it.", map);
                }
                catch (Exception error)
                {
                    Debug.LogWarning($"Map play tester: could not bake the navigation grid for '{map.name}': {error.Message}", map);
                }
            }
        }
    }
}
