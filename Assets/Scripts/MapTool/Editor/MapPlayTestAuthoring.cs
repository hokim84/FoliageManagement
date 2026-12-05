using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PWTA.Game;

namespace PWTA.MapTool
{
    /// <summary>
    /// Adds the play-mode tester to a map: a <see cref="PlayerSpawnPoint"/> where the player comes in when Play starts. Also
    /// makes sure the map has a current navigation grid before Play.
    /// </summary>
    [InitializeOnLoad]
    public static class MapPlayTestAuthoring
    {
        public const string SpawnPointName = "Player Spawn Point";
        /// <summary>The player prefab a new player spawn point brings. Found by GUID, so it can be moved or renamed.</summary>
        public static string PlayerPrefabPath => AssetDatabase.GUIDToAssetPath("c613d19543f3d974e9fbec17d48ccf8f");
        /// <summary>The Game World prefab a scene with a play tester gets an instance of. Found by GUID.</summary>
        public static string GameWorldPrefabPath => AssetDatabase.GUIDToAssetPath("0ad607fdbf74df540a76cf32ca891475");
        public const string GameWorldName = "Game World";

        static MapPlayTestAuthoring()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingEditMode)
                    BakeMissingGrids();
            };
        }

        /// <summary>
        /// Add or move the map's <see cref="PlayerSpawnPoint"/>: when Play starts, the Game World brings the player prefab in
        /// there. Without a point it goes at the navigation entrance, facing the plaza. A player placed in the scene (older
        /// maps) is removed, since it would keep the point from bringing one. The scene also gets a Game World when it has none.
        /// </summary>
        public static PlayerSpawnPoint Place(MapTerrainRoot map, Vector2? worldXZ = null) => Place(map, worldXZ, out _);

        /// <inheritdoc cref="Place(MapTerrainRoot, Vector2?)"/>
        /// <param name="removedPlayers">Players that were placed in the scene and are now gone.</param>
        public static PlayerSpawnPoint Place(MapTerrainRoot map, Vector2? worldXZ, out int removedPlayers)
        {
            if (map == null)
                throw new InvalidOperationException("Open a map created by Map Workspace.");
            var navigation = MapNavigationAuthoring.GetOrCreate(map);
            Vector2 xz = worldXZ ?? navigation.entranceXZ;
            var terrain = map.Terrain;
            Vector3 size = terrain.terrainData.size, origin = terrain.GetPosition();
            if (xz.x < origin.x || xz.y < origin.z || xz.x > origin.x + size.x || xz.y > origin.z + size.z)
                throw new ArgumentException("The player spawn point must be inside the map.");

            var point = map.GetComponentInChildren<PlayerSpawnPoint>(true);
            if (point == null)
            {
                var created = new GameObject(SpawnPointName);
                Undo.RegisterCreatedObjectUndo(created, "Add player spawn point");
                Undo.SetTransformParent(created.transform, map.transform, "Add player spawn point");
                point = Undo.AddComponent<PlayerSpawnPoint>(created);
            }
            Undo.RecordObject(point.transform, "Place player spawn point");
            var start = new Vector3(xz.x, 0, xz.y);
            start.y = terrain.SampleHeight(start) + origin.y;
            // Face into the map from the entrance.
            Vector2 toPlaza = navigation.plazaXZ - xz;
            float yaw = toPlaza.sqrMagnitude > 0.01f ? Mathf.Atan2(toPlaza.x, toPlaza.y) * Mathf.Rad2Deg : 0;
            point.transform.SetPositionAndRotation(start, Quaternion.Euler(0, yaw, 0));
            // The player it brings is the project's player prefab when it has none.
            if (point.Prefab == null)
            {
                var fields = new SerializedObject(point);
                fields.FindProperty("player").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Player>(PlayerPrefabPath);
                fields.ApplyModifiedProperties(); // records undo
            }
            removedPlayers = RemovePlacedPlayers(map.gameObject.scene);
            EnsureGameWorld(map.gameObject.scene);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return point;
        }

        // Players placed in the scene keep the spawn point from bringing one; they go (with undo). One inside another
        // prefab's instance cannot be deleted from the scene: it stays, with a warning.
        private static int RemovePlacedPlayers(UnityEngine.SceneManagement.Scene scene)
        {
            int removed = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var player in root.GetComponentsInChildren<Player>(true))
                {
                    GameObject placed = player.gameObject;
                    if (PrefabUtility.IsPartOfPrefabInstance(placed) && !PrefabUtility.IsOutermostPrefabInstanceRoot(placed))
                    {
                        Debug.LogWarning($"Player '{placed.name}' is part of another prefab's instance, so it stays: "
                            + "remove it from that prefab, or the Player Spawn Point brings no player.", placed);
                        continue;
                    }
                    Undo.DestroyObjectImmediate(placed);
                    removed++;
                }
            return removed;
        }

        /// <summary>The scene's Game World, made from the project's prefab (else a default one) when there is none.</summary>
        public static GameWorld EnsureGameWorld(UnityEngine.SceneManagement.Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var existing = root.GetComponentInChildren<GameWorld>(true);
                if (existing != null)
                    return existing;
            }
            var prefab = AssetDatabase.LoadAssetAtPath<GameWorld>(GameWorldPrefabPath);
            GameObject created = prefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject, scene)
                : new GameObject(GameWorldName);
            if (prefab == null)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(created, scene);
            created.name = GameWorldName;
            Undo.RegisterCreatedObjectUndo(created, "Add game world");
            var world = created.GetComponent<GameWorld>();
            return world != null ? world : Undo.AddComponent<GameWorld>(created);
        }

        private static void BakeMissingGrids()
        {
            // Maps a player plays on: those with a player spawn point, or (older maps) a player placed in them.
            var maps = new System.Collections.Generic.HashSet<MapTerrainRoot>();
            foreach (var point in UnityEngine.Object.FindObjectsByType<PlayerSpawnPoint>(FindObjectsInactive.Exclude))
                maps.Add(point.GetComponentInParent<MapTerrainRoot>());
            foreach (var tester in UnityEngine.Object.FindObjectsByType<Player>(FindObjectsInactive.Exclude))
                maps.Add(tester.GetComponentInParent<MapTerrainRoot>());
            maps.Remove(null);
            foreach (var map in maps)
            {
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
