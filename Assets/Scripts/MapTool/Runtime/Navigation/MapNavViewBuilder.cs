using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Builds a <see cref="MapNavView"/> for a profile from the terrain and the map's objects (boundary, holes, surfaces,
    /// object outlines and moving actors, step masks), and patches a view when an object in a region changes.
    /// </summary>
    internal sealed class MapNavViewBuilder
    {
        private readonly MapNavTerrain terrain;
        private readonly MapObjectIndex objects;
        private readonly List<int> partScratch = new List<int>();
        private readonly List<MapNavOccupant> actorScratch = new List<MapNavOccupant>();

        public MapNavViewBuilder(MapNavTerrain terrain, MapObjectIndex objects)
        {
            this.terrain = terrain;
            this.objects = objects;
        }

        private int Width => terrain.Width;
        private int Depth => terrain.Depth;
        private float CellSize => terrain.CellSize;

        /// <summary>The grid as <paramref name="profile"/> sees it (the profile is kept, so pass a copy).</summary>
        public MapNavView Build(MapNavProfile profile)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int count = terrain.CellCount;
            var reasons = new byte[count];
            var costs = new float[count];
            var steps = new byte[count];
            float radius = profile.radius;
            float clearance = profile.Clearance;
            Vector2 size = terrain.Size;

            for (int z = 0; z < Depth; z++)
                for (int x = 0; x < Width; x++)
                {
                    float localX = (x + 0.5f) * CellSize, localZ = (z + 0.5f) * CellSize;
                    if (localX < radius || localX + radius >= size.x || localZ < radius || localZ + radius >= size.y)
                        reasons[z * Width + x] |= (byte)NavigationBlock.Boundary;
                }
            for (int i = 0; i < count; i++)
            {
                float surfaceCost = profile.SurfaceCost(terrain.Surface(i));
                if (terrain.IsHole(i))
                    StampSquare(reasons, i % Width, i / Width, clearance, NavigationBlock.Hole);
                if (surfaceCost <= 0)
                    StampSquare(reasons, i % Width, i / Width, clearance, NavigationBlock.Surface);
                costs[i] = (surfaceCost > 0 ? surfaceCost : 1) +
                    profile.coverCost * Mathf.Clamp01(terrain.CoverDensity(i) / 4f);
            }

            var terrainReasons = (byte[])reasons.Clone();
            var everything = new RectInt(0, 0, Width, Depth);
            StampObjects(reasons, profile, terrain.CellRect(everything), everything);
            ComputeSteps(reasons, steps, profile, 0, 0, Width - 1, Depth - 1);
            return new MapNavView(Width, Depth, CellSize, reasons, terrainReasons, steps, costs, profile, (float)clock.Elapsed.TotalMilliseconds);
        }

        /// <summary>
        /// Rebuilds the cells that an outline in <paramref name="changed"/> (world X/Z) can close for this view's profile:
        /// terrain reasons, then every active object and actor touching them, then the step masks around them. The same
        /// path serves an actor moving, an object removed or put back, and an object made passable.
        /// </summary>
        public void Restamp(MapNavView view, Rect changed)
        {
            Vector3 origin = terrain.Origin;
            float grow = view.profile.Clearance + CellSize;
            int minX = Mathf.Max(0, Mathf.FloorToInt((changed.xMin - grow - origin.x) / CellSize));
            int maxX = Mathf.Min(Width - 1, Mathf.FloorToInt((changed.xMax + grow - origin.x) / CellSize));
            int minZ = Mathf.Max(0, Mathf.FloorToInt((changed.yMin - grow - origin.z) / CellSize));
            int maxZ = Mathf.Min(Depth - 1, Mathf.FloorToInt((changed.yMax + grow - origin.z) / CellSize));
            if (minX > maxX || minZ > maxZ)
                return;
            for (int z = minZ; z <= maxZ; z++)
                Array.Copy(view.terrainReasons, z * Width + minX, view.reasons, z * Width + minX, maxX - minX + 1);
            var clip = new RectInt(minX, minZ, maxX - minX + 1, maxZ - minZ + 1);
            StampObjects(view.reasons, view.profile, terrain.CellRect(clip), clip);
            // Neighbours of changed cells change their steps toward them; ComputeSteps redoes diagonals one ring further.
            ComputeSteps(view.reasons, view.edges, view.profile, minX - 1, minZ - 1, maxX + 1, maxZ + 1);
        }

        /// <summary>
        /// Recomputes the step masks of the cells in [minX..maxX] x [minZ..maxZ]: first the four straight steps (limited by
        /// step height and slope), then the diagonals of the same cells grown by one, since a diagonal depends on the
        /// straight steps of its neighbours. Callers pass the changed cells grown by one, so every affected mask is redone.
        /// </summary>
        private void ComputeSteps(byte[] reasons, byte[] steps, MapNavProfile profile, int minX, int minZ, int maxX, int maxZ)
        {
            minX = Mathf.Max(0, minX); minZ = Mathf.Max(0, minZ);
            maxX = Mathf.Min(Width - 1, maxX); maxZ = Mathf.Min(Depth - 1, maxZ);
            for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                {
                    int index = z * Width + x;
                    int mask = 0;
                    if (x + 1 < Width && terrain.ConnectsEast(index, profile, reasons)) mask |= 1 << 0;
                    if (z + 1 < Depth && terrain.ConnectsNorth(index, profile, reasons)) mask |= 1 << 1;
                    if (x > 0 && terrain.ConnectsWest(index, profile, reasons)) mask |= 1 << 2;
                    if (z > 0 && terrain.ConnectsSouth(index, profile, reasons)) mask |= 1 << 3;
                    steps[index] = (byte)mask;
                }
            if (!profile.diagonal)
                return;
            // Diagonal steps only where both L-shaped routes around the corner are open, so paths never cut corners.
            int dMinX = Mathf.Max(0, minX - 1), dMinZ = Mathf.Max(0, minZ - 1);
            int dMaxX = Mathf.Min(Width - 1, maxX + 1), dMaxZ = Mathf.Min(Depth - 1, maxZ + 1);
            for (int z = dMinZ; z <= dMaxZ; z++)
                for (int x = dMinX; x <= dMaxX; x++)
                {
                    int index = z * Width + x;
                    int mask = steps[index] & 0x0F;
                    if (NorthEastOpen(steps, x, z)) mask |= 1 << 4;
                    if (NorthWestOpen(steps, x, z)) mask |= 1 << 5;
                    if (NorthEastOpen(steps, x - 1, z - 1)) mask |= 1 << 6;
                    if (NorthWestOpen(steps, x + 1, z - 1)) mask |= 1 << 7;
                    steps[index] = (byte)mask;
                }
        }

        /// <summary>Both routes from (x, z) to (x + 1, z + 1) open: east then north, and north then east.</summary>
        private bool NorthEastOpen(byte[] steps, int x, int z)
        {
            if (x < 0 || z < 0 || x + 1 >= Width || z + 1 >= Depth)
                return false;
            int index = z * Width + x;
            return Has(steps, index, 0) && Has(steps, index + 1, 1) && Has(steps, index, 1) && Has(steps, index + Width, 0);
        }

        /// <summary>Both routes from (x, z) to (x - 1, z + 1) open: west then north, and north then west.</summary>
        private bool NorthWestOpen(byte[] steps, int x, int z)
        {
            if (x < 1 || z < 0 || x >= Width || z + 1 >= Depth)
                return false;
            int index = z * Width + x;
            return Has(steps, index, 2) && Has(steps, index - 1, 1) && Has(steps, index, 1) && Has(steps, index + Width, 2);
        }

        private static bool Has(byte[] steps, int index, int direction) => (steps[index] & 1 << direction) != 0;

        private void StampSquare(byte[] reasons, int cx, int cz, float clearance, NavigationBlock reason)
        {
            float half = CellSize * 0.5f;
            int reach = Mathf.CeilToInt((clearance + half) / CellSize);
            for (int z = Mathf.Max(0, cz - reach); z <= Mathf.Min(Depth - 1, cz + reach); z++)
                for (int x = Mathf.Max(0, cx - reach); x <= Mathf.Min(Width - 1, cx + reach); x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x - cx) * CellSize - half, 0);
                    float dz = Mathf.Max(Mathf.Abs(z - cz) * CellSize - half, 0);
                    if (dx * dx + dz * dz <= clearance * clearance)
                        reasons[z * Width + x] |= (byte)reason;
                }
        }

        /// <summary>Marks the cells of <paramref name="clip"/> whose centre is within the clearance of the occupant's outline.</summary>
        private void StampOccupant(byte[] reasons, in MapNavOccupant occupant, float clearance, NavigationBlock reason, RectInt clip)
        {
            Vector3 origin = terrain.Origin;
            Rect bounds = occupant.Bounds(clearance);
            int minX = Mathf.Max(clip.xMin, Mathf.FloorToInt((bounds.xMin - origin.x) / CellSize));
            int maxX = Mathf.Min(clip.xMax - 1, Mathf.FloorToInt((bounds.xMax - origin.x) / CellSize));
            int minZ = Mathf.Max(clip.yMin, Mathf.FloorToInt((bounds.yMin - origin.z) / CellSize));
            int maxZ = Mathf.Min(clip.yMax - 1, Mathf.FloorToInt((bounds.yMax - origin.z) / CellSize));
            for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                {
                    var center = new Vector2(origin.x + (x + 0.5f) * CellSize, origin.z + (z + 0.5f) * CellSize);
                    if (occupant.Distance(center) <= clearance)
                        reasons[z * Width + x] |= (byte)reason;
                }
        }

        private static NavigationBlock ReasonFor(in MapNavOccupant part) =>
            part.source == MapNavSource.Actor ? NavigationBlock.Actor
            : part.source == MapNavSource.Placement ? NavigationBlock.Prefab
            : part.source == MapNavSource.Manual ? NavigationBlock.Manual : NavigationBlock.Obstacle;

        /// <summary>
        /// Stamps, into the cells of <paramref name="clip"/>, every active object part and moving actor the profile cannot
        /// pass whose clearance reaches into <paramref name="region"/> (the clip's world rectangle).
        /// </summary>
        private void StampObjects(byte[] reasons, MapNavProfile profile, Rect region, RectInt clip)
        {
            if (objects == null)
                return;
            float clearance = profile.Clearance;
            var reach = new Rect(region.xMin - clearance, region.yMin - clearance, region.width + clearance * 2, region.height + clearance * 2);
            objects.GetActivePartsInRect(reach, partScratch);
            foreach (int index in partScratch)
            {
                var part = objects.GetPart(index);
                if (profile.Blocks(part))
                    StampOccupant(reasons, part, clearance, ReasonFor(part), clip);
            }
            objects.GetActiveActorOccupants(reach, actorScratch);
            foreach (var occupant in actorScratch)
                if (profile.Blocks(occupant))
                    StampOccupant(reasons, occupant, clearance, NavigationBlock.Actor, clip);
        }
    }
}
