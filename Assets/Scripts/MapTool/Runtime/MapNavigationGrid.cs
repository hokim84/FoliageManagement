using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Baked navigation data of a map, in two layers plus the objects it reads:
    /// <list type="bullet">
    /// <item>terrain: height, slope, surface type, ground cover and holes per cell;</item>
    /// <item>objects: not stored here but in the map's <see cref="MapObjectIndex"/> (trees, rocks, buildings, moving actors),
    /// whose outlines the views stamp and whose changes they follow;</item>
    /// <item>views: per <see cref="MapNavProfile"/>, which cells that mover may use and what they cost, built on demand.</item>
    /// </list>
    /// The asset keeps the data and the views; the work is done by parts it makes over the data: the terrain reader
    /// (<c>MapNavTerrain</c>), the view builder, the connected-area labeler and the router (folder Navigation/).
    /// Grids baked by an older Map Tool (<see cref="NeedsRebake"/>) answer no queries until they are baked again.
    /// </summary>
    public sealed class MapNavigationGrid : ScriptableObject
    {
        public const int CurrentVersion = 3;
        private const float SlopeScale = MapNavTerrain.SlopeScale;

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
        // The index the views are subscribed to.
        [NonSerialized] private MapObjectIndex subscribed;
        // Parts made over the serialized data on first use, dropped when the data changes.
        [NonSerialized] private MapNavTerrain terrain;
        [NonSerialized] private MapNavViewBuilder builder;
        [NonSerialized] private MapNavAreaLabeler labeler;
        [NonSerialized] private MapNavRouter router;
        // Runtime surface overrides (0 = use baked surfaces[i], n > 0 = (MapNavSurface)(n - 1)). Never serialized.
        [NonSerialized] private byte[] surfaceOverrides;
        [NonSerialized] private int surfaceVersion;

        public int Width => width;
        public int Depth => depth;
        public float CellSize => cellSize;
        /// <summary>World position of the grid's minimum corner.</summary>
        public Vector3 Origin => origin;
        /// <summary>True for grids baked by an older Map Tool; they answer no queries until baked again.</summary>
        public bool NeedsRebake => version < CurrentVersion;
        /// <summary>The map's objects (outlines, state, moving actors). Null on grids baked without one.</summary>
        public MapObjectIndex Objects => objects;
        /// <summary>Goes up whenever an object change or runtime surface override can affect paths or overlays.</summary>
        public int ObjectsVersion => (objects != null ? objects.Version : 0) + surfaceVersion;
        /// <summary>Goes up on every runtime surface override change.</summary>
        public int SurfaceVersion => surfaceVersion;
        /// <summary>The first profile when the grid was baked; used when a query passes no profile.</summary>
        public MapNavProfile DefaultProfile => profiles != null && profiles.Count > 0 ? profiles[0] : MapNavProfile.Character();

        private MapNavTerrain Terrain
        {
            get
            {
                if (terrain == null)
                {
                    terrain = new MapNavTerrain(origin, cellSize, width, depth, terrainSize, heights,
                        edgeSlopeEast, edgeSlopeNorth, surfaces, cover, holes);
                    terrain.SetSurfaceOverrides(surfaceOverrides);
                }
                return terrain;
            }
        }
        private MapNavViewBuilder Builder => builder ??= new MapNavViewBuilder(Terrain, objects);
        private MapNavAreaLabeler Labeler => labeler ??= new MapNavAreaLabeler(Terrain);
        private MapNavRouter Router => router ??= new MapNavRouter(this, Terrain);

        // The data changed: the parts read the old arrays, and the views were built from them.
        private void ForgetParts()
        {
            terrain = null;
            builder = null;
            labeler = null;
            router = null;
            views = null;
            surfaceOverrides = null;
        }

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
            ForgetParts();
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

        private void OnValidate() => ForgetParts();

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
                Builder.Restamp(view, change.area);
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
            !NeedsRebake && TryCell(world, out int x, out int z) ? SurfaceAtCell(x, z) : MapNavSurface.Ground;

        /// <summary>Surface type at grid cell (<paramref name="x"/>, <paramref name="z"/>), applying any runtime override.</summary>
        public MapNavSurface SurfaceAtCell(int x, int z)
        {
            if (NeedsRebake || !Inside(x, z))
                return MapNavSurface.Ground;
            int index = z * width + x;
            if (surfaceOverrides != null && index < surfaceOverrides.Length && surfaceOverrides[index] > 0)
                return (MapNavSurface)(surfaceOverrides[index] - 1);
            return (MapNavSurface)surfaces[index];
        }

        /// <summary>
        /// Sets a non-serialized runtime surface override on cell (<paramref name="x"/>, <paramref name="z"/>).
        /// Pass null to revert the cell back to its baked surface.
        /// </summary>
        public void SetSurfaceOverride(int x, int z, MapNavSurface? surface)
        {
            if (NeedsRebake || !Inside(x, z))
                return;
            int index = z * width + x;
            byte encoded = surface.HasValue ? (byte)((int)surface.Value + 1) : (byte)0;
            if (encoded == 0 && surfaceOverrides == null)
                return;
            if (surfaceOverrides == null)
            {
                surfaceOverrides = new byte[width * depth];
                terrain?.SetSurfaceOverrides(surfaceOverrides);
            }
            if (surfaceOverrides[index] == encoded)
                return;
            surfaceOverrides[index] = encoded;
            surfaceVersion++;
            UpdateViewsForSurfaceCell(index);
        }

        /// <summary>Sets a runtime surface override on every cell whose center lies inside <paramref name="worldBoundsXZ"/>.</summary>
        public void SetSurfaceOverrideRect(Rect worldBoundsXZ, MapNavSurface? surface)
        {
            if (NeedsRebake || cellSize <= 0 || width <= 0 || depth <= 0)
                return;
            int minX = Mathf.Clamp(Mathf.FloorToInt((worldBoundsXZ.xMin - origin.x) / cellSize), 0, width - 1);
            int maxX = Mathf.Clamp(Mathf.FloorToInt((worldBoundsXZ.xMax - origin.x) / cellSize), 0, width - 1);
            int minZ = Mathf.Clamp(Mathf.FloorToInt((worldBoundsXZ.yMin - origin.z) / cellSize), 0, depth - 1);
            int maxZ = Mathf.Clamp(Mathf.FloorToInt((worldBoundsXZ.yMax - origin.z) / cellSize), 0, depth - 1);
            byte encoded = surface.HasValue ? (byte)((int)surface.Value + 1) : (byte)0;
            if (encoded == 0 && surfaceOverrides == null)
                return;

            bool changed = false;
            bool rebuildViews = false;
            for (int z = minZ; z <= maxZ; z++)
            {
                float cz = origin.z + (z + 0.5f) * cellSize;
                if (cz < worldBoundsXZ.yMin || cz > worldBoundsXZ.yMax)
                    continue;
                for (int x = minX; x <= maxX; x++)
                {
                    float cx = origin.x + (x + 0.5f) * cellSize;
                    if (cx < worldBoundsXZ.xMin || cx > worldBoundsXZ.xMax)
                        continue;
                    int index = z * width + x;
                    if (surfaceOverrides == null)
                    {
                        surfaceOverrides = new byte[width * depth];
                        terrain?.SetSurfaceOverrides(surfaceOverrides);
                    }
                    if (surfaceOverrides[index] == encoded)
                        continue;
                    surfaceOverrides[index] = encoded;
                    changed = true;
                    if (UpdateViewsForSurfaceCell(index))
                        rebuildViews = true;
                }
            }
            if (changed)
            {
                surfaceVersion++;
                if (rebuildViews)
                    views = null;
            }
        }

        /// <summary>Clears every runtime surface override, reverting all cells to their baked surfaces.</summary>
        public void ClearSurfaceOverrides()
        {
            if (surfaceOverrides == null)
                return;
            surfaceOverrides = null;
            terrain?.SetSurfaceOverrides(null);
            views = null;
            surfaceVersion++;
        }

        // Updates cached view costs for one cell. Returns true if a view's walkability changed (requires full rebuild).
        private bool UpdateViewsForSurfaceCell(int index)
        {
            if (views == null)
                return false;
            MapNavSurface surface = Terrain.Surface(index);
            float coverTerm = Mathf.Clamp01(Terrain.CoverDensity(index) / 4f);
            foreach (MapNavView view in views.Values)
            {
                if (view.profile == null)
                    continue;
                float newCost = view.profile.SurfaceCost(surface);
                bool wasBlocked = (view.terrainReasons[index] & (byte)NavigationBlock.Surface) != 0;
                bool nowBlocked = newCost <= 0f;
                if (wasBlocked != nowBlocked)
                    return true;
                view.costs[index] = (newCost > 0f ? newCost : 1f) + view.profile.coverCost * coverTerm;
            }
            return false;
        }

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
                views[key] = view = Builder.Build(profile.Clone());
            return view;
        }

        /// <summary>Forgets every built view, e.g. after editing a profile in place.</summary>
        public void ClearViews() => views = null;

        // ------------------------------------------------------------------- queries (null profile = default)

        public NavigationBlock BlockAt(MapNavProfile profile, Vector3 world) =>
            TryCell(world, out int x, out int z) ? GetView(profile).Reason(x, z) : NavigationBlock.Boundary;

        public bool IsWalkable(MapNavProfile profile, Vector3 world) => BlockAt(profile, world) == NavigationBlock.None;

        /// <summary>A* from cell to cell; the path holds cell centres from start to end. Uses the profile's costs and diagonal moves.</summary>
        public bool TryFindPath(MapNavProfile profile, Vector3 from, Vector3 to, List<Vector3> path) =>
            Router.TryFindPath(profile, from, to, path);

        /// <summary>
        /// True when a straight move stays on open cells and every cell crossing is allowed by the profile's slope and
        /// step limits. A crossing through a cell corner passes if either side route is open.
        /// </summary>
        public bool CanTraverse(MapNavProfile profile, Vector3 from, Vector3 to) => Router.CanTraverse(profile, from, to);

        /// <summary>
        /// Centre of the nearest open cell within a radius in meters, searching outward ring by ring. With
        /// <paramref name="reachableFrom"/>, only cells in the same connected area as that point count (no filter when the
        /// point itself is on a closed cell).
        /// </summary>
        public bool TryFindOpenCell(MapNavProfile profile, Vector3 world, float radius, out Vector3 cell, Vector3? reachableFrom = null) =>
            Router.TryFindOpenCell(profile, world, radius, out cell, reachableFrom);

        /// <summary>
        /// Replaces a cell-centre path with straight segments that <see cref="CanTraverse(MapNavProfile, Vector3, Vector3)"/>
        /// accepts, starting from <paramref name="start"/>. The last point stays the path's end.
        /// </summary>
        public void Smooth(MapNavProfile profile, Vector3 start, List<Vector3> path) => Router.Smooth(profile, start, path);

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
                MapNavAreaBake baked = Labeler.Bake(GetView(profile));
                if (baked != null)
                    bakedAreas.Add(baked);
            }
            ClearViews();
        }

        /// <summary>Gives the view its areas: baked labels when they match the profile and the objects are as baked, else a flood fill.</summary>
        private void EnsureAreas(MapNavView view) =>
            Labeler.Ensure(view, bakedAreas, objects == null || !objects.HasStateChanges);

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
