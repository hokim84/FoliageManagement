using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// A grid seen by one profile: which cells it may stand on, why the others are closed, how much each cell costs
    /// and which of the eight neighbours it can step to. Built on demand by <see cref="MapNavigationGrid.GetView"/>.
    /// </summary>
    public sealed class MapNavView
    {
        // E, N, W, S, NE, NW, SW, SE: bit order of the step mask.
        internal static readonly int[] DX = { 1, 0, -1, 0, 1, -1, -1, 1 };
        internal static readonly int[] DZ = { 0, 1, 0, -1, 1, 1, -1, -1 };
        private const float Diagonal = 1.41421356f;

        public readonly int width, depth;
        public readonly float cellSize;
        public readonly byte[] reasons;
        public readonly byte[] edges;
        /// <summary>Reasons from the terrain alone (map edge, holes, surfaces), before object outlines are stamped on top.</summary>
        internal readonly byte[] terrainReasons;
        public readonly float[] costs;
        public readonly MapNavProfile profile;
        public readonly float buildMilliseconds;
        private readonly float minimumCost;

        // Connected areas, ignoring moving actors (see MapNavigationGrid.AreaAt). Null until first needed or after an
        // object state change; the grid fills them from the bake or by a flood fill.
        internal int[] areas;
        internal int[] areaSizes;
        internal bool areasBaked;

        /// <summary>Number of connected areas (actors ignored); 0 until the grid has labelled this view.</summary>
        public int AreaCount => areaSizes != null ? areaSizes.Length - 1 : 0;
        /// <summary>Connected area of a cell (1..<see cref="AreaCount"/>), 0 for a closed cell or before labelling.</summary>
        public int Area(int x, int z) => areas != null && Inside(x, z) ? areas[z * width + x] : 0;

        // A* scratch reused between queries; a generation number marks which entries are current.
        private float[] g;
        private int[] parent;
        private int[] seen;
        private int generation;
        private int[] heap;
        private float[] heapScore;
        private int heapCount;

        internal MapNavView(int width, int depth, float cellSize, byte[] reasons, byte[] terrainReasons, byte[] edges, float[] costs,
            MapNavProfile profile, float buildMilliseconds)
        {
            this.terrainReasons = terrainReasons;
            this.width = width;
            this.depth = depth;
            this.cellSize = cellSize;
            this.reasons = reasons;
            this.edges = edges;
            this.costs = costs;
            this.profile = profile;
            this.buildMilliseconds = buildMilliseconds;
            minimumCost = profile != null ? profile.MinimumCost() : 1;
        }

        public bool Inside(int x, int z) => x >= 0 && x < width && z >= 0 && z < depth;
        public NavigationBlock Reason(int x, int z) => Inside(x, z) ? (NavigationBlock)reasons[z * width + x] : NavigationBlock.Boundary;
        public bool Open(int x, int z) => Inside(x, z) && reasons[z * width + x] == 0;

        /// <summary>An open cell that cannot step to an open neighbour (east, north, west or south) because of slope or step height.</summary>
        public bool StepLimited(int x, int z)
        {
            if (!Open(x, z))
                return false;
            for (int d = 0; d < 4; d++)
                if (Open(x + DX[d], z + DZ[d]) && !CanStep(x, z, d))
                    return true;
            return false;
        }
        public bool CanStep(int x, int z, int direction) =>
            Inside(x, z) && direction >= 0 && direction < 8 && (edges[z * width + x] & 1 << direction) != 0;

        /// <summary>A* over the view; fills <paramref name="path"/> with cell indices from start to end.</summary>
        internal bool FindPath(int start, int end, List<int> path)
        {
            path.Clear();
            int count = width * depth;
            if (g == null || g.Length != count)
            {
                g = new float[count];
                parent = new int[count];
                seen = new int[count];
                heap = new int[Mathf.Max(64, count / 4)];
                heapScore = new float[heap.Length];
                generation = 0;
            }
            if (++generation == int.MaxValue)
            {
                Array.Clear(seen, 0, seen.Length);
                generation = 1;
            }
            heapCount = 0;
            int endX = end % width, endZ = end / width;
            Visit(start, 0, start);
            Push(start, Heuristic(start % width, start / width, endX, endZ));
            while (heapCount > 0)
            {
                int current = Pop(out float score);
                float currentCost = g[current];
                // A stale heap entry: the node was reached more cheaply after it was pushed.
                if (score > currentCost + Heuristic(current % width, current / width, endX, endZ) + 1e-4f)
                    continue;
                if (current == end)
                {
                    for (int index = end; ; index = parent[index])
                    {
                        path.Add(index);
                        if (index == start)
                            break;
                    }
                    path.Reverse();
                    return true;
                }
                int x = current % width, z = current / width;
                byte moves = edges[current];
                for (int direction = 0; direction < 8; direction++)
                {
                    if ((moves & 1 << direction) == 0)
                        continue;
                    int next = (z + DZ[direction]) * width + x + DX[direction];
                    float step = (direction < 4 ? 1 : Diagonal) * cellSize * (costs[current] + costs[next]) * 0.5f;
                    float cost = currentCost + step;
                    if (seen[next] == generation && cost >= g[next] - 1e-5f)
                        continue;
                    Visit(next, cost, current);
                    Push(next, cost + Heuristic(x + DX[direction], z + DZ[direction], endX, endZ));
                }
            }
            return false;
        }

        private void Visit(int index, float cost, int from)
        {
            seen[index] = generation;
            g[index] = cost;
            parent[index] = from;
        }

        private float Heuristic(int x, int z, int targetX, int targetZ)
        {
            int dx = Math.Abs(x - targetX), dz = Math.Abs(z - targetZ);
            float octile = profile != null && profile.diagonal
                ? Math.Max(dx, dz) + (Diagonal - 1) * Math.Min(dx, dz)
                : dx + dz;
            return octile * cellSize * minimumCost;
        }

        private void Push(int index, float score)
        {
            if (heapCount == heap.Length)
            {
                Array.Resize(ref heap, heap.Length * 2);
                Array.Resize(ref heapScore, heap.Length);
            }
            int i = heapCount++;
            while (i > 0)
            {
                int up = (i - 1) / 2;
                if (heapScore[up] <= score)
                    break;
                heap[i] = heap[up];
                heapScore[i] = heapScore[up];
                i = up;
            }
            heap[i] = index;
            heapScore[i] = score;
        }

        private int Pop(out float score)
        {
            int top = heap[0];
            score = heapScore[0];
            int last = --heapCount;
            int moving = heap[last];
            float movingScore = heapScore[last];
            int i = 0;
            while (true)
            {
                int child = i * 2 + 1;
                if (child >= heapCount)
                    break;
                if (child + 1 < heapCount && heapScore[child + 1] < heapScore[child])
                    child++;
                if (heapScore[child] >= movingScore)
                    break;
                heap[i] = heap[child];
                heapScore[i] = heapScore[child];
                i = child;
            }
            if (heapCount > 0)
            {
                heap[i] = moving;
                heapScore[i] = movingScore;
            }
            return top;
        }
    }
}
