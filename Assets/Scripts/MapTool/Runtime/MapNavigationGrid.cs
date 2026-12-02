using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>Why a cell is closed to a mover. Several reasons can apply at once.</summary>
    [Flags]
    public enum NavigationBlock : byte
    {
        None = 0,
        Boundary = 1,
        Hole = 2,
        /// <summary>Footprint of a <see cref="MapPrefabPlacement"/>.</summary>
        Prefab = 4,
        Manual = 8,
        /// <summary>A tree, rock, bush or other occupant that the profile cannot pass.</summary>
        Obstacle = 16,
        /// <summary>A surface the profile cannot enter (deep water, or shallow water for vehicles).</summary>
        Surface = 32,
        /// <summary>A moving <see cref="INaviActor"/> the profile cannot pass.</summary>
        Actor = 64
    }

    /// <summary>Everything one bake writes; see <see cref="MapNavigationGrid.SetBakedData"/>.</summary>
    public sealed class MapNavBakeData
    {
        public Vector3 origin;
        public float cellSize;
        public int width, depth;
        public Vector2 terrainSize;
        public float[] heights;
        public byte[] slopes, edgeSlopeEast, edgeSlopeNorth, surfaces, cover, holes;
        /// <summary>The map's objects; the grid stamps their outlines and follows their changes.</summary>
        public MapObjectIndex objects;
        public List<MapNavProfile> profiles;
        /// <summary>
        /// Per occupant kind (bit order of <see cref="MapNavKind"/>), the height an occupant had to exceed to be recorded:
        /// the lowest Max Step of the profiles blocked by that kind, or infinity when none is.
        /// </summary>
        public float[] recordedStep;
    }

    /// <summary>
    /// Baked navigation data of a map, in two layers plus the objects it reads:
    /// <list type="bullet">
    /// <item>terrain: height, slope, surface type, ground cover and holes per cell;</item>
    /// <item>objects: not stored here but in the map's <see cref="MapObjectIndex"/> (trees, rocks, buildings, moving actors),
    /// whose outlines the views stamp and whose changes they follow;</item>
    /// <item>views: per <see cref="MapNavProfile"/>, which cells that mover may use and what they cost, built on demand.</item>
    /// </list>
    /// Grids baked by an older Map Tool (<see cref="NeedsRebake"/>) answer no queries until they are baked again.
    /// </summary>
    /// <summary>Connected-area labels of one baked profile (see <see cref="MapNavigationGrid.AreaAt"/>).</summary>
    [Serializable]
    internal sealed class MapNavAreaBake
    {
        /// <summary><see cref="MapNavProfile.SettingsHash"/> of the profile the labels belong to.</summary>
        public int profileHash;
        public int count;
        /// <summary>Per cell, its area (1..count), 0 for closed cells.</summary>
        public ushort[] labels;
    }

    public sealed class MapNavigationGrid : ScriptableObject
    {
        public const int CurrentVersion = 3;
        /// <summary>Slopes are stored in half degrees.</summary>
        private const float SlopeScale = 2f;

        [SerializeField] private Vector3 origin;
        [SerializeField] private float cellSize;
        [SerializeField] private int width;
        [SerializeField] private int depth;
        [SerializeField] private float[] heights;
        [SerializeField] private int version;
        [SerializeField] private Vector2 terrainSize;
        [SerializeField] private byte[] slopes;
        [SerializeField] private byte[] edgeSlopeEast;
        [SerializeField] private byte[] edgeSlopeNorth;
        [SerializeField] private byte[] surfaces;
        [SerializeField] private byte[] cover;
        [SerializeField] private byte[] holes;
        [SerializeField] private MapObjectIndex objects;
        [SerializeField] private List<MapNavProfile> profiles = new List<MapNavProfile>();
        [SerializeField] private float[] recordedStep;
        [SerializeField] private List<MapNavAreaBake> bakedAreas = new List<MapNavAreaBake>();

        /// <summary>Number of occupant kinds: the single-bit values of <see cref="MapNavKind"/>.</summary>
        public static readonly int KindCount = CountKinds();

        private static int CountKinds()
        {
            int count = 0;
            foreach (MapNavKind kind in Enum.GetValues(typeof(MapNavKind)))
                if (kind != MapNavKind.None && ((int)kind & ((int)kind - 1)) == 0)
                    count++;
            return count;
        }

        [NonSerialized] private Dictionary<int, MapNavView> views;
        [NonSerialized] private List<int> pathCells;
        [NonSerialized] private int[] floodStack;

        // Scratch for region restamps; the index the views are subscribed to.
        [NonSerialized] private List<int> partScratch;
        [NonSerialized] private List<MapNavOccupant> actorScratch;
        [NonSerialized] private MapObjectIndex subscribed;

        public int Width => width;
        public int Depth => depth;
        public float CellSize => cellSize;
        /// <summary>World position of the grid's minimum corner.</summary>
        public Vector3 Origin => origin;
        /// <summary>True for grids baked by an older Map Tool; they answer no queries until baked again.</summary>
        public bool NeedsRebake => version < CurrentVersion;
        /// <summary>The map's objects (outlines, state, moving actors). Null on grids baked without one.</summary>
        public MapObjectIndex Objects => objects;
        /// <summary>The objects' <see cref="MapObjectIndex.Version"/>: goes up whenever an object change can move a path.</summary>
        public int ObjectsVersion => objects != null ? objects.Version : 0;
        /// <summary>The first profile when the grid was baked; used when a query passes no profile.</summary>
        public MapNavProfile DefaultProfile => profiles != null && profiles.Count > 0 ? profiles[0] : MapNavProfile.Character();

        // ------------------------------------------------------------------------------------------ data

        public void SetBakedData(MapNavBakeData data)
        {
            int count = data.width * data.depth;
            if (data.heights.Length != count || data.slopes.Length != count || data.surfaces.Length != count ||
                data.cover.Length != count || data.holes.Length != count || data.edgeSlopeEast.Length != count ||
                data.edgeSlopeNorth.Length != count)
                throw new ArgumentException("Navigation bake data arrays do not match the grid size.");
            origin = data.origin;
            cellSize = data.cellSize;
            width = data.width;
            depth = data.depth;
            terrainSize = data.terrainSize;
            heights = data.heights;
            slopes = data.slopes;
            edgeSlopeEast = data.edgeSlopeEast;
            edgeSlopeNorth = data.edgeSlopeNorth;
            surfaces = data.surfaces;
            cover = data.cover;
            holes = data.holes;
            objects = data.objects;
            profiles = new List<MapNavProfile>();
            if (data.profiles != null)
                foreach (var profile in data.profiles)
                    if (profile != null)
                        profiles.Add(profile.Clone());
            if (profiles.Count == 0)
                profiles.Add(MapNavProfile.Character());
            recordedStep = data.recordedStep != null ? (float[])data.recordedStep.Clone() : null;
            bakedAreas = new List<MapNavAreaBake>();
            version = CurrentVersion;
            views = null;
            Subscribe();
        }

        /// <summary>
        /// Per <see cref="MapNavKind"/> bit, the lowest Max Step of the profiles blocked by that kind (infinity when
        /// none is). An occupant no taller than this blocks no profile, so the bake leaves it out.
        /// </summary>
        public static float[] RecordThresholds(IEnumerable<MapNavProfile> profiles)
        {
            var result = new float[KindCount];
            for (int k = 0; k < KindCount; k++)
                result[k] = float.PositiveInfinity;
            if (profiles != null)
                foreach (var profile in profiles)
                    if (profile != null)
                        for (int k = 0; k < KindCount; k++)
                            if (((int)profile.blockedBy & 1 << k) != 0)
                                result[k] = Mathf.Min(result[k], profile.maxStep);
            return result;
        }

        /// <summary>Lowest recording threshold among the kinds set in <paramref name="kind"/>.</summary>
        public static float RecordThreshold(float[] thresholds, MapNavKind kind)
        {
            float result = float.PositiveInfinity;
            for (int k = 0; k < KindCount; k++)
                if (((int)kind & 1 << k) != 0)
                    result = Mathf.Min(result, thresholds[k]);
            return result;
        }

        /// <summary>
        /// False when the bake left out occupants this profile would be blocked by: it is blocked by a kind no baked
        /// profile was blocked by, or steps lower than they did. Rebake after changing profiles like that.
        /// </summary>
        public bool Represents(MapNavProfile profile)
        {
            if (profile == null || NeedsRebake || recordedStep == null || recordedStep.Length < KindCount)
                return true;
            for (int k = 0; k < KindCount; k++)
                if (((int)profile.blockedBy & 1 << k) != 0 && profile.maxStep < recordedStep[k] - 1e-4f)
                    return false;
            return true;
        }

        private void OnValidate() => views = null;

        private void OnEnable() => Subscribe();

        private void OnDisable() => Unsubscribe();

        /// <summary>Follows the object index's changes; views are only patched, never rebuilt, when an object changes.</summary>
        private void Subscribe()
        {
            if (subscribed == objects)
                return;
            Unsubscribe();
            if (objects == null)
                return;
            objects.Changed += OnObjectsChanged;
            objects.RuntimeReset += ClearViews;
            subscribed = objects;
        }

        private void Unsubscribe()
        {
            if (subscribed == null)
                return;
            subscribed.Changed -= OnObjectsChanged;
            subscribed.RuntimeReset -= ClearViews;
            subscribed = null;
        }

        private void OnObjectsChanged(MapObjectChange change)
        {
            if (views == null)
                return;
            // Moving actors never change areas; a removed, restored or opened object can join or split them.
            bool state = objects == null || !objects.IsActor(change.id);
            foreach (var view in views.Values)
            {
                RestampRegion(view, change.area);
                if (state)
                {
                    view.areas = null;
                    view.areaSizes = null;
                    view.areasBaked = false;
                }
            }
        }

        // ------------------------------------------------------------------------------------------ cells

        public Vector3 CellCenter(int x, int z) =>
            new Vector3(origin.x + (x + 0.5f) * cellSize, heights[z * width + x], origin.z + (z + 0.5f) * cellSize);

        public bool TryGetCell(Vector3 world, out int x, out int z) => TryCell(world, out x, out z);

        /// <summary>The cell containing the point, or the nearest edge cell for points outside the grid.</summary>
        public void ClampCell(Vector3 world, out int x, out int z)
        {
            x = Mathf.Clamp(Mathf.FloorToInt((world.x - origin.x) / cellSize), 0, Mathf.Max(0, width - 1));
            z = Mathf.Clamp(Mathf.FloorToInt((world.z - origin.z) / cellSize), 0, Mathf.Max(0, depth - 1));
        }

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

        // --------------------------------------------------------------------------------- terrain layer

        public MapNavSurface SurfaceAt(Vector3 world) =>
            !NeedsRebake && TryCell(world, out int x, out int z) ? (MapNavSurface)surfaces[z * width + x] : MapNavSurface.Ground;

        /// <summary>Terrain slope in degrees at the cell containing the point.</summary>
        public float SlopeAt(Vector3 world) =>
            !NeedsRebake && TryCell(world, out int x, out int z) ? slopes[z * width + x] / SlopeScale : 0;

        /// <summary>Ground cover (grass, ferns and other plants without colliders) per square meter.</summary>
        public float CoverAt(Vector3 world) =>
            !NeedsRebake && TryCell(world, out int x, out int z) ? CoverDensity(z * width + x) : 0;

        private float CoverDensity(int index) => cover[index] / (cellSize * cellSize);

        // ------------------------------------------------------------------------------- objects per cell

        /// <summary>
        /// Index parts (see <see cref="MapObjectIndex.GetPart"/>) of active objects standing in a cell: the part's centre is in
        /// it, or its outline is within half a cell of the cell centre. Clears and fills <paramref name="partIndices"/>.
        /// </summary>
        public int GetPartsInCell(int x, int z, List<int> partIndices)
        {
            partIndices.Clear();
            if (objects == null || NeedsRebake || !Inside(x, z))
                return 0;
            return objects.GetPartsInCell(new Rect(origin.x + x * cellSize, origin.z + z * cellSize, cellSize, cellSize), partIndices);
        }

        /// <summary><see cref="GetPartsInCell"/> for the cell containing a world point.</summary>
        public int GetPartsAt(Vector3 world, List<int> partIndices)
        {
            partIndices.Clear();
            return TryCell(world, out int x, out int z) ? GetPartsInCell(x, z, partIndices) : 0;
        }

        // ------------------------------------------------------------------------------------ profile views

        /// <summary>The grid as seen by <paramref name="profile"/> (default profile when null). Cached per profile settings.</summary>
        public MapNavView GetView(MapNavProfile profile = null)
        {
            if (NeedsRebake)
                throw new InvalidOperationException($"'{name}' was baked by an older Map Tool. Bake navigation again (map_bake_navigation).");
            profile ??= DefaultProfile;
            Subscribe();
            objects?.PruneDestroyedActors();
            views ??= new Dictionary<int, MapNavView>();
            int key = profile.SettingsHash();
            if (!views.TryGetValue(key, out var view))
                views[key] = view = BuildView(profile.Clone());
            return view;
        }

        /// <summary>Forgets every built view, e.g. after editing a profile in place.</summary>
        public void ClearViews() => views = null;

        private MapNavView BuildView(MapNavProfile profile)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int count = width * depth;
            var reasons = new byte[count];
            var costs = new float[count];
            var steps = new byte[count];
            float radius = profile.radius;
            float clearance = profile.Clearance;

            for (int z = 0; z < depth; z++)
                for (int x = 0; x < width; x++)
                {
                    float localX = (x + 0.5f) * cellSize, localZ = (z + 0.5f) * cellSize;
                    if (localX < radius || localX + radius >= terrainSize.x || localZ < radius || localZ + radius >= terrainSize.y)
                        reasons[z * width + x] |= (byte)NavigationBlock.Boundary;
                }
            for (int i = 0; i < count; i++)
            {
                float surfaceCost = profile.SurfaceCost((MapNavSurface)surfaces[i]);
                if (holes[i] != 0)
                    StampSquare(reasons, i % width, i / width, clearance, NavigationBlock.Hole);
                if (surfaceCost <= 0)
                    StampSquare(reasons, i % width, i / width, clearance, NavigationBlock.Surface);
                costs[i] = (surfaceCost > 0 ? surfaceCost : 1) +
                    profile.coverCost * Mathf.Clamp01(CoverDensity(i) / 4f);
            }

            var terrainReasons = (byte[])reasons.Clone();
            var everything = new RectInt(0, 0, width, depth);
            StampObjects(reasons, profile, CellRect(everything), everything);
            ComputeSteps(reasons, steps, profile, 0, 0, width - 1, depth - 1);
            return new MapNavView(width, depth, cellSize, reasons, terrainReasons, steps, costs, profile, (float)clock.Elapsed.TotalMilliseconds);
        }

        /// <summary>
        /// Recomputes the step masks of the cells in [minX..maxX] x [minZ..maxZ]: first the four straight steps (limited by
        /// step height and slope), then the diagonals of the same cells grown by one, since a diagonal depends on the
        /// straight steps of its neighbours. Callers pass the changed cells grown by one, so every affected mask is redone.
        /// </summary>
        private void ComputeSteps(byte[] reasons, byte[] steps, MapNavProfile profile, int minX, int minZ, int maxX, int maxZ)
        {
            minX = Mathf.Max(0, minX); minZ = Mathf.Max(0, minZ);
            maxX = Mathf.Min(width - 1, maxX); maxZ = Mathf.Min(depth - 1, maxZ);
            for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                {
                    int index = z * width + x;
                    int mask = 0;
                    if (x + 1 < width && Connectable(index, index + 1, edgeSlopeEast[index], profile, reasons)) mask |= 1 << 0;
                    if (z + 1 < depth && Connectable(index, index + width, edgeSlopeNorth[index], profile, reasons)) mask |= 1 << 1;
                    if (x > 0 && Connectable(index, index - 1, edgeSlopeEast[index - 1], profile, reasons)) mask |= 1 << 2;
                    if (z > 0 && Connectable(index, index - width, edgeSlopeNorth[index - width], profile, reasons)) mask |= 1 << 3;
                    steps[index] = (byte)mask;
                }
            if (!profile.diagonal)
                return;
            // Diagonal steps only where both L-shaped routes around the corner are open, so paths never cut corners.
            int dMinX = Mathf.Max(0, minX - 1), dMinZ = Mathf.Max(0, minZ - 1);
            int dMaxX = Mathf.Min(width - 1, maxX + 1), dMaxZ = Mathf.Min(depth - 1, maxZ + 1);
            for (int z = dMinZ; z <= dMaxZ; z++)
                for (int x = dMinX; x <= dMaxX; x++)
                {
                    int index = z * width + x;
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
            if (x < 0 || z < 0 || x + 1 >= width || z + 1 >= depth)
                return false;
            int index = z * width + x;
            return Has(steps, index, 0) && Has(steps, index + 1, 1) && Has(steps, index, 1) && Has(steps, index + width, 0);
        }

        /// <summary>Both routes from (x, z) to (x - 1, z + 1) open: west then north, and north then west.</summary>
        private bool NorthWestOpen(byte[] steps, int x, int z)
        {
            if (x < 1 || z < 0 || x >= width || z + 1 >= depth)
                return false;
            int index = z * width + x;
            return Has(steps, index, 2) && Has(steps, index - 1, 1) && Has(steps, index, 1) && Has(steps, index + width, 2);
        }

        private static bool Has(byte[] steps, int index, int direction) => (steps[index] & 1 << direction) != 0;

        private bool Connectable(int a, int b, byte edgeSlope, MapNavProfile profile, byte[] reasons, int ignore = 0)
        {
            if ((reasons[a] & ~ignore) != 0 || (reasons[b] & ~ignore) != 0)
                return false;
            float delta = Mathf.Abs(heights[a] - heights[b]);
            if (delta > profile.maxStep || Mathf.Atan2(delta, cellSize) * Mathf.Rad2Deg > profile.maxSlope)
                return false;
            bool road = surfaces[a] == (byte)MapNavSurface.Road && surfaces[b] == (byte)MapNavSurface.Road;
            return road || edgeSlope / SlopeScale <= profile.maxSlope;
        }

        private void StampSquare(byte[] reasons, int cx, int cz, float clearance, NavigationBlock reason)
        {
            float half = cellSize * 0.5f;
            int reach = Mathf.CeilToInt((clearance + half) / cellSize);
            for (int z = Mathf.Max(0, cz - reach); z <= Mathf.Min(depth - 1, cz + reach); z++)
                for (int x = Mathf.Max(0, cx - reach); x <= Mathf.Min(width - 1, cx + reach); x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x - cx) * cellSize - half, 0);
                    float dz = Mathf.Max(Mathf.Abs(z - cz) * cellSize - half, 0);
                    if (dx * dx + dz * dz <= clearance * clearance)
                        reasons[z * width + x] |= (byte)reason;
                }
        }

        private void StampOccupant(byte[] reasons, in MapNavOccupant occupant, float clearance, NavigationBlock reason) =>
            StampOccupant(reasons, occupant, clearance, reason, new RectInt(0, 0, width, depth));

        /// <summary>Marks the cells of <paramref name="clip"/> whose centre is within the clearance of the occupant's outline.</summary>
        private void StampOccupant(byte[] reasons, in MapNavOccupant occupant, float clearance, NavigationBlock reason, RectInt clip)
        {
            Rect bounds = occupant.Bounds(clearance);
            int minX = Mathf.Max(clip.xMin, Mathf.FloorToInt((bounds.xMin - origin.x) / cellSize));
            int maxX = Mathf.Min(clip.xMax - 1, Mathf.FloorToInt((bounds.xMax - origin.x) / cellSize));
            int minZ = Mathf.Max(clip.yMin, Mathf.FloorToInt((bounds.yMin - origin.z) / cellSize));
            int maxZ = Mathf.Min(clip.yMax - 1, Mathf.FloorToInt((bounds.yMax - origin.z) / cellSize));
            for (int z = minZ; z <= maxZ; z++)
                for (int x = minX; x <= maxX; x++)
                {
                    var center = new Vector2(origin.x + (x + 0.5f) * cellSize, origin.z + (z + 0.5f) * cellSize);
                    if (occupant.Distance(center) <= clearance)
                        reasons[z * width + x] |= (byte)reason;
                }
        }

        // ------------------------------------------------------------------------------ object stamps

        private static NavigationBlock ReasonFor(in MapNavOccupant part) =>
            part.source == MapNavSource.Actor ? NavigationBlock.Actor
            : part.source == MapNavSource.Placement ? NavigationBlock.Prefab
            : part.source == MapNavSource.Manual ? NavigationBlock.Manual : NavigationBlock.Obstacle;

        /// <summary>World X/Z rectangle covered by a block of cells.</summary>
        private Rect CellRect(RectInt cells) =>
            Rect.MinMaxRect(origin.x + cells.xMin * cellSize, origin.z + cells.yMin * cellSize,
                origin.x + cells.xMax * cellSize, origin.z + cells.yMax * cellSize);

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
            partScratch ??= new List<int>();
            objects.GetActivePartsInRect(reach, partScratch);
            foreach (int index in partScratch)
            {
                var part = objects.GetPart(index);
                if (profile.Blocks(part))
                    StampOccupant(reasons, part, clearance, ReasonFor(part), clip);
            }
            actorScratch ??= new List<MapNavOccupant>();
            objects.GetActiveActorOccupants(reach, actorScratch);
            foreach (var occupant in actorScratch)
                if (profile.Blocks(occupant))
                    StampOccupant(reasons, occupant, clearance, NavigationBlock.Actor, clip);
        }

        /// <summary>
        /// Rebuilds the cells that an outline in <paramref name="changed"/> (world X/Z) can close for this view's profile:
        /// terrain reasons, then every active object and actor touching them, then the step masks around them. The same
        /// path serves an actor moving, an object removed or put back, and an object made passable.
        /// </summary>
        private void RestampRegion(MapNavView view, Rect changed)
        {
            float grow = view.profile.Clearance + cellSize;
            int minX = Mathf.Max(0, Mathf.FloorToInt((changed.xMin - grow - origin.x) / cellSize));
            int maxX = Mathf.Min(width - 1, Mathf.FloorToInt((changed.xMax + grow - origin.x) / cellSize));
            int minZ = Mathf.Max(0, Mathf.FloorToInt((changed.yMin - grow - origin.z) / cellSize));
            int maxZ = Mathf.Min(depth - 1, Mathf.FloorToInt((changed.yMax + grow - origin.z) / cellSize));
            if (minX > maxX || minZ > maxZ)
                return;
            for (int z = minZ; z <= maxZ; z++)
                Array.Copy(view.terrainReasons, z * width + minX, view.reasons, z * width + minX, maxX - minX + 1);
            var clip = new RectInt(minX, minZ, maxX - minX + 1, maxZ - minZ + 1);
            StampObjects(view.reasons, view.profile, CellRect(clip), clip);
            // Neighbours of changed cells change their steps toward them; ComputeSteps redoes diagonals one ring further.
            ComputeSteps(view.reasons, view.edges, view.profile, minX - 1, minZ - 1, maxX + 1, maxZ + 1);
        }

        // ------------------------------------------------------------------- queries (null profile = default)

        public NavigationBlock BlockAt(MapNavProfile profile, Vector3 world) =>
            TryCell(world, out int x, out int z) ? GetView(profile).Reason(x, z) : NavigationBlock.Boundary;

        public bool IsWalkable(MapNavProfile profile, Vector3 world) => BlockAt(profile, world) == NavigationBlock.None;

        /// <summary>A* from cell to cell; the path holds cell centres from start to end. Uses the profile's costs and diagonal moves.</summary>
        public bool TryFindPath(MapNavProfile profile, Vector3 from, Vector3 to, List<Vector3> path)
        {
            if (path == null)
                throw new ArgumentNullException(nameof(path));
            path.Clear();
            var view = GetView(profile);
            if (!TryCell(from, out int startX, out int startZ) || !TryCell(to, out int endX, out int endZ) ||
                !view.Open(startX, startZ) || !view.Open(endX, endZ))
                return false;
            // Different connected areas: no route can exist, so skip a search that would flood the whole start area.
            EnsureAreas(view);
            if (view.areas[startZ * width + startX] != view.areas[endZ * width + endX])
                return false;
            pathCells ??= new List<int>();
            if (!view.FindPath(startZ * width + startX, endZ * width + endX, pathCells))
                return false;
            foreach (int index in pathCells)
                path.Add(CellCenter(index % width, index / width));
            return true;
        }

        /// <summary>
        /// True when a straight move stays on open cells and every cell crossing is allowed by the profile's slope and
        /// step limits. A crossing through a cell corner passes if either side route is open.
        /// </summary>
        public bool CanTraverse(MapNavProfile profile, Vector3 from, Vector3 to)
        {
            var view = GetView(profile);
            if (!TryCell(from, out int x, out int z) || !TryCell(to, out int endX, out int endZ) || !view.Open(x, z))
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
            var view = GetView(profile);
            cell = world;
            int wanted = 0;
            if (reachableFrom.HasValue && TryCell(reachableFrom.Value, out int fromX, out int fromZ))
            {
                EnsureAreas(view);
                wanted = view.areas[fromZ * width + fromX];
            }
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
        /// Replaces a cell-centre path with straight segments that <see cref="CanTraverse(MapNavProfile, Vector3, Vector3)"/>
        /// accepts, starting from <paramref name="start"/>. The last point stays the path's end.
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

        // ------------------------------------------------------------------------------------- connected areas

        /// <summary>
        /// Connected area of the cell at a point for the profile (1 and up), 0 for a closed cell or outside the grid.
        /// Areas ignore moving actors: actors only add blocks, so points in different areas can never reach each other,
        /// while points in the same area usually can (an actor may still stand in the only way through).
        /// </summary>
        public int AreaAt(MapNavProfile profile, Vector3 world)
        {
            var view = GetLabelledView(profile);
            return TryCell(world, out int x, out int z) ? view.areas[z * width + x] : 0;
        }

        /// <summary>Both points are on open cells of the same connected area (moving actors ignored).</summary>
        public bool AreConnected(MapNavProfile profile, Vector3 a, Vector3 b)
        {
            int area = AreaAt(profile, a);
            return area != 0 && area == AreaAt(profile, b);
        }

        /// <summary>Number of cells in a connected area; 0 for an unknown area.</summary>
        public int AreaSize(MapNavProfile profile, int area)
        {
            var view = GetLabelledView(profile);
            return area > 0 && area < view.areaSizes.Length ? view.areaSizes[area] : 0;
        }

        /// <summary>The profile's view with its connected areas labelled (<see cref="MapNavView.Area"/>).</summary>
        public MapNavView GetLabelledView(MapNavProfile profile = null)
        {
            var view = GetView(profile);
            EnsureAreas(view);
            return view;
        }

        /// <summary>True once the profile's view has been built (by a query or <see cref="MapNavigation.Prepare"/>).</summary>
        public bool HasView(MapNavProfile profile) => views != null && profile != null && views.ContainsKey(profile.SettingsHash());

        /// <summary>Whether the profile's areas came from the bake (true) or a runtime flood fill.</summary>
        public bool AreasFromBake(MapNavProfile profile) => GetLabelledView(profile).areasBaked;

        /// <summary>
        /// Stores the connected areas of every baked profile in the asset, so views take them instead of flooding the grid
        /// at runtime. Runtime object state is reset first: the labels describe the map as baked.
        /// </summary>
        public void BakeAreas()
        {
            if (objects != null && objects.HasStateChanges)
                objects.ResetRuntimeState();
            bakedAreas = new List<MapNavAreaBake>();
            ClearViews();
            foreach (var profile in profiles)
            {
                var view = GetView(profile);
                LabelAreas(view, out int[] labels, out int count);
                if (count >= ushort.MaxValue)
                    continue;
                var packed = new ushort[labels.Length];
                for (int i = 0; i < labels.Length; i++)
                    packed[i] = (ushort)labels[i];
                bakedAreas.Add(new MapNavAreaBake { profileHash = profile.SettingsHash(), count = count, labels = packed });
            }
            ClearViews();
        }

        /// <summary>Gives the view its areas: baked labels when they match the profile and the objects are as baked, else a flood fill.</summary>
        private void EnsureAreas(MapNavView view)
        {
            if (view.areas != null)
                return;
            int cells = width * depth;
            MapNavAreaBake baked = null;
            if (bakedAreas != null && (objects == null || !objects.HasStateChanges))
            {
                int hash = view.profile.SettingsHash();
                foreach (var entry in bakedAreas)
                    if (entry != null && entry.profileHash == hash && entry.labels != null && entry.labels.Length == cells)
                    {
                        baked = entry;
                        break;
                    }
            }
            int count;
            int[] labels;
            if (baked != null)
            {
                count = baked.count;
                labels = new int[cells];
                for (int i = 0; i < cells; i++)
                    labels[i] = baked.labels[i];
            }
            else
                LabelAreas(view, out labels, out count);
            var sizes = new int[count + 1];
            foreach (int label in labels)
                sizes[label]++;
            sizes[0] = 0;
            view.areas = labels;
            view.areaSizes = sizes;
            view.areasBaked = baked != null;
        }

        /// <summary>
        /// Flood fill of the cells open for the view's profile, moving actors ignored, over straight steps allowed by step
        /// height and slope. Straight steps are enough: a diagonal step needs both routes around its corner open.
        /// </summary>
        private void LabelAreas(MapNavView view, out int[] labels, out int count)
        {
            int cells = width * depth;
            labels = new int[cells];
            count = 0;
            if (floodStack == null || floodStack.Length < cells)
                floodStack = new int[cells];
            byte[] reasons = view.reasons;
            var profile = view.profile;
            const int ignore = (int)NavigationBlock.Actor;
            for (int seed = 0; seed < cells; seed++)
            {
                if (labels[seed] != 0 || (reasons[seed] & ~ignore) != 0)
                    continue;
                int label = ++count;
                int top = 0;
                labels[seed] = label;
                floodStack[top++] = seed;
                while (top > 0)
                {
                    int cell = floodStack[--top];
                    int x = cell % width, z = cell / width;
                    if (x + 1 < width && labels[cell + 1] == 0 && Connectable(cell, cell + 1, edgeSlopeEast[cell], profile, reasons, ignore))
                    { labels[cell + 1] = label; floodStack[top++] = cell + 1; }
                    if (x > 0 && labels[cell - 1] == 0 && Connectable(cell, cell - 1, edgeSlopeEast[cell - 1], profile, reasons, ignore))
                    { labels[cell - 1] = label; floodStack[top++] = cell - 1; }
                    if (z + 1 < depth && labels[cell + width] == 0 && Connectable(cell, cell + width, edgeSlopeNorth[cell], profile, reasons, ignore))
                    { labels[cell + width] = label; floodStack[top++] = cell + width; }
                    if (z > 0 && labels[cell - width] == 0 && Connectable(cell, cell - width, edgeSlopeNorth[cell - width], profile, reasons, ignore))
                    { labels[cell - width] = label; floodStack[top++] = cell - width; }
                }
            }
        }

        private bool Open(MapNavView view, int x, int z, int direction) =>
            view.CanStep(x, z, direction) && view.Open(x + MapNavView.DX[direction], z + MapNavView.DZ[direction]);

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
    }
}
