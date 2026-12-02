using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>What an occupant of the navigation grid is. An occupant has exactly one kind; profiles combine them.</summary>
    [Flags]
    public enum MapNavKind
    {
        None = 0,
        Tree = 1,
        Rock = 2,
        Bush = 4,
        Building = 8,
        Prop = 16,
        Manual = 32,
        All = Tree | Rock | Bush | Building | Prop | Manual
    }

    /// <summary>Ground type of a cell. Each profile gives every surface a cost (0 = cannot enter).</summary>
    public enum MapNavSurface : byte { Ground, Road, Mud, Rock, Sand, ShallowWater, DeepWater }

    public enum MapNavShape : byte { Circle, Box }

    /// <summary>Where an occupant came from: the bake, or (<see cref="Actor"/>) a moving <see cref="INaviActor"/>.</summary>
    public enum MapNavSource : byte { Placement, TreeObject, TerrainTree, LayerInstance, Manual, Actor }

    /// <summary>
    /// An abstract object standing on the grid: a tree, rock, building or similar. The grid stores what is there; each
    /// <see cref="MapNavProfile"/> decides whether it blocks.
    /// </summary>
    [Serializable]
    public struct MapNavOccupant
    {
        public MapNavKind kind;
        public MapNavShape shape;
        public MapNavSource source;
        [Tooltip("False for things that never block (e.g. a placement with Blocks Movement off).")]
        public bool blocks;
        public Vector2 center;
        [Tooltip("Circle: x is the radius. Box: half width and half depth before yaw.")]
        public Vector2 halfExtents;
        public float yaw;
        [Tooltip("Height of the occupant above the ground at its centre, in meters.")]
        public float height;
        public string label;
        [Tooltip("Placement ID, GlobalObjectId, tree:<terrain tree index> or layer:<index>.")]
        public string sourceKey;
        public string resourceId;
        [Tooltip("0 for the first (or only) part of an object; otherwise how many entries back its first part is.")]
        public int partOffset;

        public float Radius => shape == MapNavShape.Circle ? halfExtents.x : halfExtents.magnitude;

        /// <summary>Distance from a world XZ point to the occupant's outline (0 inside).</summary>
        public float Distance(Vector2 point)
        {
            Vector2 offset = point - center;
            if (shape == MapNavShape.Circle)
                return Mathf.Max(0, offset.magnitude - halfExtents.x);
            float radians = -yaw * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians), sin = Mathf.Sin(radians);
            // Unity yaw turns +Z toward +X; undo it to get local coordinates.
            float localX = offset.x * cos + offset.y * sin;
            float localZ = -offset.x * sin + offset.y * cos;
            float dx = Mathf.Max(Mathf.Abs(localX) - halfExtents.x, 0);
            float dz = Mathf.Max(Mathf.Abs(localZ) - halfExtents.y, 0);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>World XZ rectangle that contains the occupant grown by <paramref name="margin"/>.</summary>
        public Rect Bounds(float margin)
        {
            float reach = Radius + margin;
            return new Rect(center.x - reach, center.y - reach, reach * 2, reach * 2);
        }
    }

    /// <summary>One kind of mover: its size, climbing limits, what stops it and what each surface costs.</summary>
    [Serializable]
    public sealed class MapNavProfile
    {
        public static readonly int SurfaceCount = Enum.GetValues(typeof(MapNavSurface)).Length;

        public string name = "Character";
        [Min(0)] public float radius = 0.3f;
        [Range(0, 89)] public float maxSlope = 40;
        [Min(0)] public float maxStep = 0.35f;
        [Tooltip("Extra distance kept from obstacles beyond the radius. At least sqrt(radius² + (cell/2)²) - radius keeps straight " +
            "steps between open cells clear of every obstacle; less lets the mover brush corners.")]
        [Min(0)] public float clearanceMargin = 0.1f;
        [Tooltip("Occupant kinds this mover cannot pass. Occupants no taller than Max Step never block (they are stepped over).")]
        public MapNavKind blockedBy = MapNavKind.Tree | MapNavKind.Rock | MapNavKind.Building | MapNavKind.Prop | MapNavKind.Manual;
        [Tooltip("Cost multiplier per surface, in MapNavSurface order (Ground, Road, Mud, Rock, Sand, ShallowWater, DeepWater). 0 = cannot enter.")]
        public float[] surfaceCosts = { 1f, 0.8f, 1.6f, 1.2f, 1.2f, 3f, 0f };
        [Tooltip("Extra cost for dense ground cover (grass, ferns) at full density.")]
        [Min(0)] public float coverCost = 0.3f;
        public bool diagonal = true;

        public static MapNavProfile Character() => new MapNavProfile();

        public static MapNavProfile Vehicle() => new MapNavProfile
        {
            name = "Vehicle",
            radius = 1.6f,
            maxSlope = 25,
            maxStep = 0.25f,
            blockedBy = MapNavKind.All,
            surfaceCosts = new[] { 1f, 0.6f, 2.5f, 1.5f, 1.5f, 0f, 0f },
            coverCost = 0.1f
        };

        public float SurfaceCost(MapNavSurface surface)
        {
            int index = (int)surface;
            return surfaceCosts != null && index < surfaceCosts.Length ? Mathf.Max(0, surfaceCosts[index]) : 1;
        }

        public bool Blocks(in MapNavOccupant occupant) =>
            occupant.blocks && (blockedBy & occupant.kind) != 0 && occupant.height > maxStep;

        /// <summary>Distance from an obstacle outline within which a cell centre is closed to this mover.</summary>
        public float Clearance => radius + clearanceMargin;

        /// <summary>
        /// Smallest margin for which a straight step between two open neighbouring cells never brings the mover's centre
        /// closer than its radius to an obstacle.
        /// </summary>
        public float SafeClearanceMargin(float cellSize) => Mathf.Sqrt(radius * radius + cellSize * cellSize * 0.25f) - radius;

        /// <summary>Lowest cost of any enterable surface; keeps the A* heuristic admissible.</summary>
        public float MinimumCost()
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i < SurfaceCount; i++)
            {
                float cost = SurfaceCost((MapNavSurface)i);
                if (cost > 0) best = Mathf.Min(best, cost);
            }
            return float.IsInfinity(best) ? 1 : best;
        }

        public MapNavProfile Clone()
        {
            var copy = (MapNavProfile)MemberwiseClone();
            copy.surfaceCosts = surfaceCosts != null ? (float[])surfaceCosts.Clone() : null;
            return copy;
        }

        /// <summary>Hash of every setting that changes a view; used to cache views without allocating.</summary>
        internal int SettingsHash()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + radius.GetHashCode();
                hash = hash * 31 + maxSlope.GetHashCode();
                hash = hash * 31 + maxStep.GetHashCode();
                hash = hash * 31 + clearanceMargin.GetHashCode();
                hash = hash * 31 + (int)blockedBy;
                hash = hash * 31 + coverCost.GetHashCode();
                hash = hash * 31 + (diagonal ? 1 : 0);
                for (int i = 0; i < SurfaceCount; i++)
                    hash = hash * 31 + SurfaceCost((MapNavSurface)i).GetHashCode();
                return hash;
            }
        }
    }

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
