using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    [Flags]
    public enum NavigationBlock : byte { None = 0, Boundary = 1, Hole = 2, Prefab = 4, Manual = 8 }

    public sealed class MapNavigationGrid : ScriptableObject
    {
        [SerializeField] private Vector3 origin;
        [SerializeField] private float cellSize;
        [SerializeField] private int width;
        [SerializeField] private int depth;
        [SerializeField] private float[] heights;
        [SerializeField] private byte[] blocks;
        [SerializeField] private byte[] edges;

        private static readonly Vector2Int[] Directions =
            { Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down };

        public int Width => width;
        public int Depth => depth;
        public float CellSize => cellSize;

        public void SetData(Vector3 worldOrigin, float size, int columns, int rows, float[] surface,
            byte[] blocked, byte[] transitions)
        {
            origin = worldOrigin;
            cellSize = size;
            width = columns;
            depth = rows;
            heights = surface;
            blocks = blocked;
            edges = transitions;
        }

        public Vector3 CellCenter(int x, int z) =>
            new Vector3(origin.x + (x + 0.5f) * cellSize, heights[z * width + x], origin.z + (z + 0.5f) * cellSize);

        public NavigationBlock BlockAt(int x, int z) => Inside(x, z)
            ? (NavigationBlock)blocks[z * width + x] : NavigationBlock.Boundary;

        public NavigationBlock BlockAt(Vector3 world)
        {
            return TryCell(world, out int x, out int z) ? BlockAt(x, z) : NavigationBlock.Boundary;
        }

        public bool CanStep(int x, int z, int direction) =>
            Inside(x, z) && direction >= 0 && direction < 4 && (edges[z * width + x] & 1 << direction) != 0;

        public bool TryFindPath(Vector3 from, Vector3 to, List<Vector3> path)
        {
            if (path == null)
                throw new ArgumentNullException(nameof(path));
            path.Clear();
            if (!TryCell(from, out int startX, out int startZ) || !TryCell(to, out int endX, out int endZ) ||
                BlockAt(startX, startZ) != NavigationBlock.None || BlockAt(endX, endZ) != NavigationBlock.None)
                return false;

            int start = startZ * width + startX;
            int end = endZ * width + endX;
            var costs = new int[blocks.Length];
            Array.Fill(costs, int.MaxValue);
            var parents = new int[blocks.Length];
            var open = new SortedSet<(int Score, int Cost, int Index)>();
            costs[start] = 0;
            open.Add((Distance(startX, startZ, endX, endZ), 0, start));

            while (open.Count > 0)
            {
                var current = open.Min;
                open.Remove(current);
                if (current.Cost != costs[current.Index])
                    continue;
                if (current.Index == end)
                {
                    int index = end;
                    while (true)
                    {
                        path.Add(CellCenter(index % width, index / width));
                        if (index == start)
                            break;
                        index = parents[index];
                    }
                    path.Reverse();
                    return true;
                }

                int x = current.Index % width;
                int z = current.Index / width;
                for (int direction = 0; direction < Directions.Length; direction++)
                {
                    if (!CanStep(x, z, direction))
                        continue;
                    int nextX = x + Directions[direction].x;
                    int nextZ = z + Directions[direction].y;
                    if (BlockAt(nextX, nextZ) != NavigationBlock.None)
                        continue;
                    int next = nextZ * width + nextX;
                    int cost = current.Cost + 1;
                    if (cost >= costs[next])
                        continue;
                    costs[next] = cost;
                    parents[next] = current.Index;
                    open.Add((cost + Distance(nextX, nextZ, endX, endZ), cost, next));
                }
            }
            return false;
        }

        public bool IsWalkable(Vector3 world) => BlockAt(world) == NavigationBlock.None;

        public bool TryGetCell(Vector3 world, out int x, out int z) => TryCell(world, out x, out z);

        /// <summary>Walking surface height (terrain or road) interpolated between cell centres.</summary>
        public float SampleHeight(Vector3 world)
        {
            if (heights == null || heights.Length == 0)
                return origin.y;
            float fx = (world.x - origin.x) / cellSize - 0.5f;
            float fz = (world.z - origin.z) / cellSize - 0.5f;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, width - 1), z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, depth - 1);
            int x1 = Mathf.Min(x0 + 1, width - 1), z1 = Mathf.Min(z0 + 1, depth - 1);
            float tx = Mathf.Clamp01(fx - x0), tz = Mathf.Clamp01(fz - z0);
            float near = Mathf.Lerp(heights[z0 * width + x0], heights[z0 * width + x1], tx);
            float far = Mathf.Lerp(heights[z1 * width + x0], heights[z1 * width + x1], tx);
            return Mathf.Lerp(near, far, tz);
        }

        /// <summary>
        /// True when a straight move stays on open cells and every cell crossing is allowed by the baked
        /// slope and step limits. A crossing through a cell corner passes if either side route is open.
        /// </summary>
        public bool CanTraverse(Vector3 from, Vector3 to)
        {
            if (!TryCell(from, out int x, out int z) || !TryCell(to, out int endX, out int endZ) ||
                BlockAt(x, z) != NavigationBlock.None)
                return false;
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
            for (int guard = width + depth + 4; (x != endX || z != endZ) && guard > 0; guard--)
            {
                if (tMaxX < tMaxZ - corner)
                {
                    if (!Open(x, z, directionX)) return false;
                    x += stepX; tMaxX += tDeltaX;
                }
                else if (tMaxZ < tMaxX - corner)
                {
                    if (!Open(x, z, directionZ)) return false;
                    z += stepZ; tMaxZ += tDeltaZ;
                }
                else
                {
                    bool viaX = Open(x, z, directionX) && Open(x + stepX, z, directionZ);
                    bool viaZ = Open(x, z, directionZ) && Open(x, z + stepZ, directionX);
                    if (!viaX && !viaZ) return false;
                    x += stepX; z += stepZ; tMaxX += tDeltaX; tMaxZ += tDeltaZ;
                }
            }
            return x == endX && z == endZ;
        }

        /// <summary>Centre of the nearest open cell within a radius in meters, searching outward ring by ring.</summary>
        public bool TryFindOpenCell(Vector3 world, float radius, out Vector3 cell)
        {
            cell = world;
            int cx = Mathf.FloorToInt((world.x - origin.x) / cellSize), cz = Mathf.FloorToInt((world.z - origin.z) / cellSize);
            int rings = Mathf.CeilToInt(radius / cellSize);
            float best = float.PositiveInfinity;
            for (int ring = 0; ring <= rings; ring++)
            {
                for (int z = cz - ring; z <= cz + ring; z++)
                    for (int x = cx - ring; x <= cx + ring; x++)
                    {
                        if (Mathf.Max(Mathf.Abs(x - cx), Mathf.Abs(z - cz)) != ring || BlockAt(x, z) != NavigationBlock.None)
                            continue;
                        Vector3 center = CellCenter(x, z);
                        float distance = new Vector2(center.x - world.x, center.z - world.z).sqrMagnitude;
                        if (distance < best) { best = distance; cell = center; }
                    }
                if (best < float.PositiveInfinity)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Replaces a cell-centre path with straight segments that <see cref="CanTraverse"/> accepts,
        /// starting from <paramref name="start"/>. The last point stays the path's end.
        /// </summary>
        public void Smooth(Vector3 start, List<Vector3> path)
        {
            if (path == null || path.Count == 0)
                return;
            var result = new List<Vector3>();
            Vector3 anchor = start;
            int index = 0;
            while (index < path.Count)
            {
                int far = index;
                for (int next = index + 1; next < path.Count && CanTraverse(anchor, path[next]); next++)
                    far = next;
                result.Add(path[far]);
                anchor = path[far];
                index = far + 1;
            }
            path.Clear();
            path.AddRange(result);
        }

        private bool Open(int x, int z, int direction) =>
            CanStep(x, z, direction) && BlockAt(x + Directions[direction].x, z + Directions[direction].y) == NavigationBlock.None;

        private bool TryCell(Vector3 world, out int x, out int z)
        {
            x = z = -1;
            if (cellSize <= 0 || !float.IsFinite(world.x) || !float.IsFinite(world.z))
                return false;
            x = Mathf.FloorToInt((world.x - origin.x) / cellSize);
            z = Mathf.FloorToInt((world.z - origin.z) / cellSize);
            return Inside(x, z);
        }

        private bool Inside(int x, int z) => x >= 0 && x < width && z >= 0 && z < depth;

        private static int Distance(int x, int z, int targetX, int targetZ) =>
            Math.Abs(x - targetX) + Math.Abs(z - targetZ);
    }
}
