using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PWTA.MapTool;

namespace PWTA.Game
{
    /// <summary>
    /// Low walls to take cover behind: makes the Cover Wall prefab (a 3 × 1 m concrete wall with <see cref="CoverWall"/>, a
    /// box collider that stops rounds and sight lines, and a <see cref="MapNavActor"/> that closes it on the grid in Play)
    /// and puts a few around the play tester's start. Placing again replaces the walls it placed before.
    /// </summary>
    public static class CoverWallSetup
    {
        public const string PrefabPath = "Assets/Map Resources/Cover Wall.prefab";
        public const string MaterialPath = "Assets/Map Resources/Cover Wall.mat";
        private const string GroupName = "Cover Walls";
        // Meters: length, height above the ground, thickness, and how far it sinks in (so slopes leave no gap under it).
        private const float Length = 3, Height = 1, Thickness = 0.35f, Sink = 0.2f;

        // Around the start: offset (m, world X/Z) and yaw. Tried in order; spots that are not open ground are skipped.
        private static readonly (Vector2 offset, float yaw)[] Spots =
        {
            (new Vector2(0, 5), 0), (new Vector2(5.5f, 1), 90), (new Vector2(-5, 2.5f), 0), (new Vector2(1.5f, -5), 30),
            (new Vector2(-4, -4), 120), (new Vector2(6, 6), 45), (new Vector2(-7, 6), 90), (new Vector2(0, 9), 0),
        };
        private const int WallCount = 4;

        [MenuItem("Planting Day/Create Cover Wall Prefab")]
        public static GameObject CreatePrefab()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                material = new Material(lit) { name = "Cover Wall" };
                material.SetColor("_BaseColor", new Color(0.52f, 0.5f, 0.47f));
                material.SetFloat("_Smoothness", 0.15f);
                AssetDatabase.CreateAsset(material, MaterialPath);
            }

            var root = new GameObject("Cover Wall");
            try
            {
                var collider = root.AddComponent<BoxCollider>();
                collider.size = new Vector3(Length, Height + Sink, Thickness);
                collider.center = new Vector3(0, (Height - Sink) * 0.5f, 0);
                root.AddComponent<CoverWall>();
                var actor = root.AddComponent<MapNavActor>();
                actor.Kind = MapNavKind.Prop;
                actor.Shape = MapNavShape.Box;
                actor.Size = new Vector2(Length, Thickness);
                actor.Height = Height;

                var look = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(look.GetComponent<Collider>());
                look.name = "Wall";
                look.transform.SetParent(root.transform, false);
                look.transform.localPosition = collider.center;
                look.transform.localScale = collider.size;
                look.GetComponent<MeshRenderer>().sharedMaterial = material;
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// Puts <see cref="WallCount"/> walls around where the player starts (the scene's player spawn point, or a player placed
        /// in the scene), replacing earlier ones, and saves the scene.
        /// </summary>
        [MenuItem("Planting Day/Place Cover Walls Near Player")]
        public static string PlaceNearPlayer()
        {
            Component player = Object.FindAnyObjectByType<PlayerSpawnPoint>();
            if (player == null)
                player = Object.FindAnyObjectByType<Player>();
            if (player == null)
                throw new System.InvalidOperationException("No Player Spawn Point in the scene (map_add_play_tester places one).");
            var map = player.GetComponentInParent<MapTerrainRoot>() ?? Object.FindAnyObjectByType<MapTerrainRoot>();
            var navigation = map != null ? map.GetComponent<MapNavigation>() : null;
            MapNavigationGrid grid = navigation != null && navigation.Grid != null && !navigation.Grid.NeedsRebake ? navigation.Grid : null;
            if (grid == null)
                throw new System.InvalidOperationException("The map has no baked navigation grid (map_bake_navigation).");
            MapNavProfile profile = navigation.FindProfile(Player.ProfileName) ?? navigation.GetProfile(null);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) ?? CreatePrefab();

            Transform parent = map.transform;
            Transform group = parent.Find(GroupName);
            if (group != null)
                Object.DestroyImmediate(group.gameObject);
            group = new GameObject(GroupName).transform;
            group.SetParent(parent, false);

            Vector3 start = player.transform.position;
            var placed = new List<string>();
            foreach (var (offset, yaw) in Spots)
            {
                if (placed.Count >= WallCount)
                    break;
                Vector3 center = start + new Vector3(offset.x, 0, offset.y);
                if (!TryGround(grid, profile, center, yaw, out float ground))
                    continue;
                var wall = (GameObject)PrefabUtility.InstantiatePrefab(prefab, group);
                wall.name = $"Cover Wall {placed.Count + 1}";
                wall.transform.SetPositionAndRotation(new Vector3(center.x, ground, center.z), Quaternion.Euler(0, yaw, 0));
                placed.Add($"{wall.name} ({center.x:0.0}, {ground:0.00}, {center.z:0.0}) yaw {yaw:0}");
            }
            EditorSceneManager.MarkSceneDirty(group.gameObject.scene);
            EditorSceneManager.SaveScene(group.gameObject.scene);
            return $"Placed {placed.Count} cover walls: " + string.Join("; ", placed);
        }

        // Open ground under the whole wall (its middle and both ends); the lowest of them is its base, so it never floats.
        private static bool TryGround(MapNavigationGrid grid, MapNavProfile profile, Vector3 center, float yaw, out float ground)
        {
            ground = float.PositiveInfinity;
            Vector3 along = Quaternion.Euler(0, yaw, 0) * Vector3.right * (Length * 0.5f);
            foreach (Vector3 point in new[] { center, center - along, center + along })
            {
                if (!grid.IsWalkable(profile, point))
                    return false;
                ground = Mathf.Min(ground, grid.SampleHeight(point));
            }
            return true;
        }
    }
}
