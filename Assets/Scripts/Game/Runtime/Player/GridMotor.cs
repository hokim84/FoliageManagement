using UnityEngine;
using PWTA.MapTool;

namespace PWTA.Game
{
    /// <summary>
    /// Moves a body over the map's baked navigation grid for one profile: steps it only where the grid allows (sliding
    /// along a wall when the straight step is closed), stands it on the ground facing a heading, and finds open spots.
    /// Without a grid it can only stand the body on the terrain.
    /// </summary>
    public sealed class GridMotor
    {
        public GridMotor(MapTerrainRoot map, MapNavigationGrid grid, MapNavProfile profile)
        {
            Map = map;
            Grid = grid;
            Profile = profile;
        }

        public MapTerrainRoot Map { get; }
        /// <summary>The baked grid, or null when the map has none (or it needs a rebake).</summary>
        public MapNavigationGrid Grid { get; }
        public MapNavProfile Profile { get; }
        public bool HasGrid => Grid != null;

        /// <summary>
        /// The motor for the map <paramref name="owner"/> sits under (else the scene's map), with the profile named
        /// <paramref name="profileName"/> (else the map's first one).
        /// </summary>
        public static GridMotor ForMapOf(Component owner, string profileName)
        {
            MapTerrainRoot map = FindMap(owner);
            var navigation = map != null ? map.GetComponent<MapNavigation>() : null;
            var grid = navigation != null && navigation.Grid != null && !navigation.Grid.NeedsRebake ? navigation.Grid : null;
            MapNavProfile profile = navigation != null ? navigation.FindProfile(profileName) ?? navigation.GetProfile(null)
                : grid != null ? grid.DefaultProfile : null;
            return new GridMotor(map, grid, profile);
        }

        /// <summary>Builds the profile's grid view now (while the scene loads), so the first move or route does not stall.</summary>
        public static void Preload(Component owner, string profileName)
        {
            MapTerrainRoot map = FindMap(owner);
            var navigation = map != null ? map.GetComponent<MapNavigation>() : null;
            if (navigation != null && navigation.FindProfile(profileName) != null)
                navigation.Prepare(new[] { profileName });
        }

        private static MapTerrainRoot FindMap(Component owner)
        {
            var map = owner.GetComponentInParent<MapTerrainRoot>();
            return map != null ? map : Object.FindAnyObjectByType<MapTerrainRoot>();
        }

        /// <summary>Moves <paramref name="body"/> by <paramref name="delta"/> if the grid allows it, else along X or Z alone.</summary>
        public bool TryMove(Transform body, Vector3 delta)
        {
            if (Grid == null)
                return false;
            Vector3 from = body.position;
            foreach (Vector3 option in new[] { delta, new Vector3(delta.x, 0, 0), new Vector3(0, 0, delta.z) })
            {
                if (option.sqrMagnitude < 1e-10f)
                    continue;
                if (Grid.CanTraverse(Profile, from, from + option))
                {
                    body.position = from + option;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Puts <paramref name="body"/> on the ground (the grid's height, else the terrain's), upright, facing <paramref name="heading"/>.</summary>
        public void Stand(Transform body, float heading)
        {
            Vector3 position = body.position;
            if (Grid != null)
                position.y = Grid.SampleHeight(position);
            else if (Map != null && Map.Terrain != null)
                position.y = Map.Terrain.SampleHeight(position) + Map.Terrain.GetPosition().y;
            body.SetPositionAndRotation(position, Quaternion.Euler(0, heading, 0));
        }

        /// <summary><paramref name="point"/> when it is open, else the nearest open spot within <paramref name="radius"/> (else the point).</summary>
        public Vector3 OpenSpotNear(Vector3 point, float radius)
        {
            if (Grid == null || Grid.IsWalkable(Profile, point))
                return point;
            return Grid.TryFindOpenCell(Profile, point, radius, out Vector3 open) ? open : point;
        }
    }
}
