using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Route questions on a grid's profile views: A* paths, straight-line traversal, the nearest open cell and path
    /// smoothing. It asks its <see cref="MapNavigationGrid"/> for the views (built and labelled on demand).
    /// </summary>
    internal sealed class MapNavRouter
    {
        private readonly MapNavigationGrid grid;
        private readonly MapNavTerrain terrain;
        private readonly List<int> pathCells = new List<int>();

        public MapNavRouter(MapNavigationGrid grid, MapNavTerrain terrain)
        {
            this.grid = grid;
            this.terrain = terrain;
        }

        /// <summary>A* from cell to cell; the path holds cell centres from start to end. Uses the profile's costs and diagonal moves.</summary>
        public bool TryFindPath(MapNavProfile profile, Vector3 from, Vector3 to, List<Vector3> path)
        {
            if (path == null)
                throw new ArgumentNullException(nameof(path));
            path.Clear();
            var view = grid.GetView(profile);
            int width = terrain.Width;
            if (!terrain.TryCell(from, out int startX, out int startZ) || !terrain.TryCell(to, out int endX, out int endZ) ||
                !view.Open(startX, startZ) || !view.Open(endX, endZ))
                return false;
            // Different connected areas: no route can exist, so skip a search that would flood the whole start area.
            view = grid.GetLabelledView(profile);
            if (view.areas[startZ * width + startX] != view.areas[endZ * width + endX])
                return false;
            if (!view.FindPath(startZ * width + startX, endZ * width + endX, pathCells))
                return false;
            foreach (int index in pathCells)
                path.Add(terrain.CellCenter(index % width, index / width));
            return true;
        }

        /// <summary>
        /// True when a straight move stays on open cells and every cell crossing is allowed by the profile's slope and
        /// step limits. A crossing through a cell corner passes if either side route is open.
        /// </summary>
        public bool CanTraverse(MapNavProfile profile, Vector3 from, Vector3 to)
        {
            var view = grid.GetView(profile);
            if (!terrain.TryCell(from, out int x, out int z) || !terrain.TryCell(to, out int endX, out int endZ) || !view.Open(x, z))
                return false;
            Vector3 origin = terrain.Origin;
            float cellSize = terrain.CellSize;
            float dx = to.x - from.x, dz = to.z - from.z;
            int stepX = dx > 0 ? 1 : -1, stepZ = dz > 0 ? 1 : -1;
            int directionX = dx > 0 ? 0 : 2, directionZ = dz > 0 ? 1 : 3;
            float localX = (from.x - origin.x) / cellSize, localZ = (from.z - origin.z) / cellSize;
            float tDeltaX = Mathf.Abs(dx) > 1e-6f ? cellSize / Mathf.Abs(dx) : float.PositiveInfinity;
            float tDeltaZ = Mathf.Abs(dz) > 1e-6f ? cellSize / Mathf.Abs(dz) : float.PositiveInfinity;
            float tMaxX = float.IsInfinity(tDeltaX) ? float.PositiveInfinity
                : (dx > 0 ? x + 1 - localX : localX - x) * tDeltaX;
            float tMaxZ = float.IsInfinity(tDeltaZ) ? float.PositiveInfinity
                : (dz > 0 ? z + 1 - localZ : localZ - z) * tDeltaZ;
            const float corner = 1e-5f;
            for (int guard = terrain.Width + terrain.Depth + 4; (x != endX || z != endZ) && guard > 0; guard--)
            {
                if (tMaxX < tMaxZ - corner)
                {
                    if (!Open(view, x, z, directionX)) return false;
                    x += stepX; tMaxX += tDeltaX;
                }
                else if (tMaxZ < tMaxX - corner)
                {
                    if (!Open(view, x, z, directionZ)) return false;
                    z += stepZ; tMaxZ += tDeltaZ;
                }
                else
                {
                    bool viaX = Open(view, x, z, directionX) && Open(view, x + stepX, z, directionZ);
                    bool viaZ = Open(view, x, z, directionZ) && Open(view, x, z + stepZ, directionX);
                    if (!viaX && !viaZ) return false;
                    x += stepX; z += stepZ; tMaxX += tDeltaX; tMaxZ += tDeltaZ;
                }
            }
            return x == endX && z == endZ;
        }

        /// <summary>
        /// Centre of the nearest open cell within a radius in meters, searching outward ring by ring. With
        /// <paramref name="reachableFrom"/>, only cells in the same connected area as that point count (no filter when the
        /// point itself is on a closed cell).
        /// </summary>
        public bool TryFindOpenCell(MapNavProfile profile, Vector3 world, float radius, out Vector3 cell, Vector3? reachableFrom = null)
        {
            var view = grid.GetView(profile);
            int width = terrain.Width;
            cell = world;
            int wanted = 0;
            if (reachableFrom.HasValue && terrain.TryCell(reachableFrom.Value, out int fromX, out int fromZ))
            {
                view = grid.GetLabelledView(profile);
                wanted = view.areas[fromZ * width + fromX];
            }
            Vector3 origin = terrain.Origin;
            float cellSize = terrain.CellSize;
            int cx = Mathf.FloorToInt((world.x - origin.x) / cellSize), cz = Mathf.FloorToInt((world.z - origin.z) / cellSize);
            int rings = Mathf.CeilToInt(radius / cellSize);
            float best = float.PositiveInfinity;
            for (int ring = 0; ring <= rings; ring++)
            {
                for (int z = cz - ring; z <= cz + ring; z++)
                    for (int x = cx - ring; x <= cx + ring; x++)
                    {
                        if (Mathf.Max(Mathf.Abs(x - cx), Mathf.Abs(z - cz)) != ring || !view.Open(x, z) ||
                            wanted != 0 && view.areas[z * width + x] != wanted)
                            continue;
                        Vector3 center = terrain.CellCenter(x, z);
                        float distance = new Vector2(center.x - world.x, center.z - world.z).sqrMagnitude;
                        if (distance < best) { best = distance; cell = center; }
                    }
                if (best < float.PositiveInfinity)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Replaces a cell-centre path with straight segments that <see cref="CanTraverse"/> accepts, starting from
        /// <paramref name="start"/>. The last point stays the path's end.
        /// </summary>
        public void Smooth(MapNavProfile profile, Vector3 start, List<Vector3> path)
        {
            if (path == null || path.Count == 0)
                return;
            var result = new List<Vector3>();
            Vector3 anchor = start;
            int index = 0;
            while (index < path.Count)
            {
                int far = index;
                for (int next = index + 1; next < path.Count && CanTraverse(profile, anchor, path[next]); next++)
                    far = next;
                result.Add(path[far]);
                anchor = path[far];
                index = far + 1;
            }
            path.Clear();
            path.AddRange(result);
        }

        private static bool Open(MapNavView view, int x, int z, int direction) =>
            view.CanStep(x, z, direction) && view.Open(x + MapNavView.DX[direction], z + MapNavView.DZ[direction]);
    }
}
