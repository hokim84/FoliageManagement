using PWTA.MapTool;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The ground the game stands on: heights and walkable moves from the map's navigation grid (for one profile, the one
    /// monsters walk by), else from the terrain, else a flat floor at whatever height is asked about.
    /// </summary>
    public sealed class WorldGround
    {
        public WorldGround(MapNavigationGrid grid, MapNavProfile profile, Terrain terrain)
        {
            Grid = grid;
            Profile = profile;
            Terrain = terrain;
        }

        public MapNavigationGrid Grid { get; }
        /// <summary>Profile monsters walk by (the grid's "Character" profile).</summary>
        public MapNavProfile Profile { get; }
        public Terrain Terrain { get; }
        /// <summary>True when heights come from a grid or a terrain (else <see cref="Height(Vector3)"/> echoes y).</summary>
        public bool HasGround => Grid != null || Terrain != null;

        /// <summary>No map: open, flat ground everywhere.</summary>
        public static WorldGround Flat => new WorldGround(null, null, null);

        /// <summary>The scene's map (its baked grid, unless stale, and its terrain), or flat ground without one.</summary>
        public static WorldGround FromScene()
        {
            var map = Object.FindAnyObjectByType<MapTerrainRoot>();
            if (map == null)
                return Flat;
            var navigation = map.GetComponent<MapNavigation>();
            MapNavigationGrid grid = navigation != null && navigation.Grid != null && !navigation.Grid.NeedsRebake ? navigation.Grid : null;
            MapNavProfile profile = navigation != null ? navigation.FindProfile("Character") ?? navigation.GetProfile(null)
                : grid != null ? grid.DefaultProfile : null;
            return new WorldGround(grid, profile, map.Terrain);
        }

        public float Height(Vector3 world)
        {
            if (Grid != null)
                return Grid.SampleHeight(world);
            return Terrain != null ? Terrain.SampleHeight(world) + Terrain.GetPosition().y : world.y;
        }

        /// <summary>The ground height, or <paramref name="floor"/> where there is no grid or terrain.</summary>
        public float Height(Vector3 world, float floor) => HasGround ? Height(world) : floor;

        /// <summary>A straight walk the profile allows (anything goes without a grid).</summary>
        public bool CanMove(Vector3 from, Vector3 to) => Grid == null || Grid.CanTraverse(Profile, from, to);

        public bool IsWalkable(Vector3 world) => Grid == null || Grid.IsWalkable(Profile, world);

        /// <summary>
        /// A random open spot <paramref name="distance"/> (min, max) away from <paramref name="center"/>, in its connected
        /// area when the grid knows areas. Falls back to the last open spot found, then to the centre.
        /// </summary>
        public Vector3 FindSpawnPoint(Vector3 center, Vector2 distance)
        {
            Vector3 fallback = center;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                float yaw = Random.Range(0f, 360f), range = Random.Range(distance.x, distance.y);
                Vector3 point = center + Quaternion.Euler(0, yaw, 0) * Vector3.forward * range;
                if (Grid == null)
                    return point;
                if (!Grid.IsWalkable(Profile, point))
                    continue;
                fallback = point;
                if (Grid.AreaAt(Profile, center) == 0 || Grid.AreConnected(Profile, center, point))
                    return point;
            }
            return fallback;
        }
    }
}
