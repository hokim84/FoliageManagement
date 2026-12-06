using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// The terrain layer of a baked grid, read-only: cell geometry, surfaces, cover, holes, and whether a mover may step
    /// between two neighbouring cells (step height, slope, roads). <see cref="MapNavigationGrid"/> makes one over its
    /// serialized arrays; the view builder, area labeler and router read the terrain through it.
    /// </summary>
    internal sealed class MapNavTerrain
    {
        /// <summary>Slopes are stored in half degrees.</summary>
        public const float SlopeScale = 2f;

        private readonly float[] heights;
        private readonly byte[] edgeSlopeEast, edgeSlopeNorth, surfaces, cover, holes;
        private byte[] surfaceOverrides;

        public MapNavTerrain(Vector3 origin, float cellSize, int width, int depth, Vector2 size, float[] heights,
            byte[] edgeSlopeEast, byte[] edgeSlopeNorth, byte[] surfaces, byte[] cover, byte[] holes)
        {
            Origin = origin;
            CellSize = cellSize;
            Width = width;
            Depth = depth;
            Size = size;
            this.heights = heights;
            this.edgeSlopeEast = edgeSlopeEast;
            this.edgeSlopeNorth = edgeSlopeNorth;
            this.surfaces = surfaces;
            this.cover = cover;
            this.holes = holes;
        }

        public Vector3 Origin { get; }
        public float CellSize { get; }
        public int Width { get; }
        public int Depth { get; }
        /// <summary>Terrain size in meters (X, Z).</summary>
        public Vector2 Size { get; }
        public int CellCount => Width * Depth;

        public bool Inside(int x, int z) => x >= 0 && x < Width && z >= 0 && z < Depth;

        public bool TryCell(Vector3 world, out int x, out int z)
        {
            x = z = -1;
            if (CellSize <= 0 || !float.IsFinite(world.x) || !float.IsFinite(world.z))
                return false;
            x = Mathf.FloorToInt((world.x - Origin.x) / CellSize);
            z = Mathf.FloorToInt((world.z - Origin.z) / CellSize);
            return Inside(x, z);
        }

        public Vector3 CellCenter(int x, int z) =>
            new Vector3(Origin.x + (x + 0.5f) * CellSize, heights[z * Width + x], Origin.z + (z + 0.5f) * CellSize);

        /// <summary>World X/Z rectangle covered by a block of cells.</summary>
        public Rect CellRect(RectInt cells) =>
            Rect.MinMaxRect(Origin.x + cells.xMin * CellSize, Origin.z + cells.yMin * CellSize,
                Origin.x + cells.xMax * CellSize, Origin.z + cells.yMax * CellSize);

        public MapNavSurface Surface(int index)
        {
            if (surfaceOverrides != null && index >= 0 && index < surfaceOverrides.Length && surfaceOverrides[index] > 0)
                return (MapNavSurface)(surfaceOverrides[index] - 1);
            return (MapNavSurface)surfaces[index];
        }

        internal void SetSurfaceOverrides(byte[] overrides) => surfaceOverrides = overrides;
        public bool IsHole(int index) => holes[index] != 0;
        /// <summary>Ground cover per square meter.</summary>
        public float CoverDensity(int index) => cover[index] / (CellSize * CellSize);

        // Straight steps from cell index to its neighbour, for the profile, closed cells (minus ignore) refusing.
        public bool ConnectsEast(int index, MapNavProfile profile, byte[] reasons, int ignore = 0) =>
            Connectable(index, index + 1, edgeSlopeEast[index], profile, reasons, ignore);
        public bool ConnectsWest(int index, MapNavProfile profile, byte[] reasons, int ignore = 0) =>
            Connectable(index, index - 1, edgeSlopeEast[index - 1], profile, reasons, ignore);
        public bool ConnectsNorth(int index, MapNavProfile profile, byte[] reasons, int ignore = 0) =>
            Connectable(index, index + Width, edgeSlopeNorth[index], profile, reasons, ignore);
        public bool ConnectsSouth(int index, MapNavProfile profile, byte[] reasons, int ignore = 0) =>
            Connectable(index, index - Width, edgeSlopeNorth[index - Width], profile, reasons, ignore);

        private bool Connectable(int a, int b, byte edgeSlope, MapNavProfile profile, byte[] reasons, int ignore)
        {
            if ((reasons[a] & ~ignore) != 0 || (reasons[b] & ~ignore) != 0)
                return false;
            float delta = Mathf.Abs(heights[a] - heights[b]);
            if (delta > profile.maxStep || Mathf.Atan2(delta, CellSize) * Mathf.Rad2Deg > profile.maxSlope)
                return false;
            bool road = surfaces[a] == (byte)MapNavSurface.Road && surfaces[b] == (byte)MapNavSurface.Road;
            return road || edgeSlope / SlopeScale <= profile.maxSlope;
        }
    }
}
