using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PWTA.Game;

namespace PWTA.MapTool
{
    /// <summary>Adds the play-mode tester to a map and makes sure the map has a current navigation grid before Play.</summary>
    [InitializeOnLoad]
    public static class MapPlayTestAuthoring
    {
        public const string TesterName = "Play Tester";
        /// <summary>The player prefab new maps get an instance of. Found by GUID, so it can be moved or renamed.</summary>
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
        /// Add or move the map's tester. Without a point it starts at the navigation entrance. The scene also gets a Game
        /// World when it has none.
        /// </summary>
        public static Player Place(MapTerrainRoot map, Vector2? worldXZ = null)
        {
            if (map == null)
                throw new InvalidOperationException("Open a map created by Map Workspace.");
            var navigation = MapNavigationAuthoring.GetOrCreate(map);
            Vector2 xz = worldXZ ?? navigation.entranceXZ;
            var terrain = map.Terrain;
            Vector3 size = terrain.terrainData.size, origin = terrain.GetPosition();
            if (xz.x < origin.x || xz.y < origin.z || xz.x > origin.x + size.x || xz.y > origin.z + size.z)
                throw new ArgumentException("The tester start must be inside the map.");

            var tester = map.GetComponentInChildren<Player>(true);
            if (tester == null)
            {
                // An instance of the player prefab when the project has one, so every map shares its settings.
                var prefab = AssetDatabase.LoadAssetAtPath<Player>(PlayerPrefabPath);
                GameObject created = prefab != null
                    ? (GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject, map.gameObject.scene)
                    : new GameObject(TesterName);
                created.name = TesterName;
                Undo.RegisterCreatedObjectUndo(created, "Add play tester");
                Undo.SetTransformParent(created.transform, map.transform, "Add play tester");
                tester = created.GetComponent<Player>();
                if (tester == null)
                    tester = Undo.AddComponent<Player>(created);
            }
            Undo.RecordObject(tester.transform, "Place play tester");
            var start = new Vector3(xz.x, 0, xz.y);
            start.y = terrain.SampleHeight(start) + origin.y;
            // Face into the map from the entrance.
            Vector2 toPlaza = navigation.plazaXZ - xz;
            float yaw = toPlaza.sqrMagnitude > 0.01f ? Mathf.Atan2(toPlaza.x, toPlaza.y) * Mathf.Rad2Deg : 0;
            tester.transform.SetPositionAndRotation(start, Quaternion.Euler(0, yaw, 0));
            // The character body is the project's main character model when there is one (else a capsule).
            var look = tester.GetComponent<PlayerBody>();
            if (look == null)
                look = Undo.AddComponent<PlayerBody>(tester.gameObject);
            if (look.CharacterPrefab == null)
            {
                var body = new SerializedObject(look);
                body.FindProperty("characterPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(MainCharacterSetup.PrefabPath);
                body.ApplyModifiedProperties(); // records undo
            }
            // The gun in its hands is the project's rifle prefab when the tester carries none.
            if (tester.Weapon == null)
            {
                var player = new SerializedObject(tester);
                player.FindProperty("weapon").objectReferenceValue = AssetDatabase.LoadAssetAtPath<HeldGun>(MainCharacterSetup.WeaponPrefabPath);
                player.ApplyModifiedProperties(); // records undo
            }
            EnsureGameWorld(map.gameObject.scene);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return tester;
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
            foreach (var tester in UnityEngine.Object.FindObjectsByType<Player>(FindObjectsInactive.Exclude))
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
