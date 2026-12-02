using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>Maps a Terrain Layer to the navigation surface it represents.</summary>
    [Serializable]
    public sealed class MapNavSurfaceRule
    {
        public TerrainLayer layer;
        public MapNavSurface surface;
    }

    [DisallowMultipleComponent, RequireComponent(typeof(MapTerrainRoot))]
    public sealed class MapNavigation : MonoBehaviour
    {
        [Min(0.1f)] public float cellSize = 0.5f;
        [Tooltip("Where route checks start (map_check_connections, the play tester's spawn).")]
        public Vector2 entranceXZ = new Vector2(64, 3);
        [Tooltip("A destination every route check expects to reach.")]
        public Vector2 plazaXZ = new Vector2(64, 50);
        [Tooltip("Rectangles (world X/Z) closed to every mover.")]
        public List<Rect> manualBlocksXZ = new List<Rect>();
        [Tooltip("Movers that share the grid. The first one answers the queries that take no profile.")]
        public List<MapNavProfile> profiles = new List<MapNavProfile> { MapNavProfile.Character(), MapNavProfile.Vehicle() };
        [Tooltip("Terrain Layer → surface. Layers not listed are guessed from their name (mud, rock, gravel, sand), else Ground.")]
        public List<MapNavSurfaceRule> surfaceRules = new List<MapNavSurfaceRule>();
        [Tooltip("Profiles whose views are built in Awake when Play starts, on top of those requested with PreloadProfiles.")]
        public List<string> preloadProfiles = new List<string>();
        [SerializeField] private MapNavigationGrid grid;

        // Profile names handed over before a map scene loads; every MapNavigation prepares them in Awake.
        private static readonly List<string> requestedProfiles = new List<string>();

        /// <summary>
        /// Names the profiles the next map scenes need, before loading them. Each <see cref="MapNavigation"/> builds those
        /// views (and their connected areas) in Awake, so the first route query does not pay for them. Replaces the
        /// previous request; it stays until replaced or <see cref="ClearPreloadProfiles"/>.
        /// </summary>
        public static void PreloadProfiles(params string[] names)
        {
            requestedProfiles.Clear();
            if (names != null)
                foreach (string name in names)
                    if (!string.IsNullOrWhiteSpace(name) && !requestedProfiles.Contains(name))
                        requestedProfiles.Add(name);
        }

        public static void ClearPreloadProfiles() => requestedProfiles.Clear();

        /// <summary>The names <see cref="PreloadProfiles"/> currently requests.</summary>
        public static IReadOnlyList<string> RequestedProfiles => requestedProfiles;

        // Domain reload may be off: start every Play session with no request.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRequests() => requestedProfiles.Clear();

        private void Awake()
        {
            if (!Application.isPlaying || grid == null || grid.NeedsRebake)
                return;
            var names = new List<string>(requestedProfiles);
            foreach (string name in preloadProfiles)
                if (!string.IsNullOrWhiteSpace(name) && !names.Exists(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
                    names.Add(name);
            if (names.Count > 0)
                Prepare(names);
        }

        /// <summary>
        /// Builds the named profiles' views and connected areas now (unknown names are skipped with a warning). Returns the
        /// milliseconds spent; views already built cost nothing.
        /// </summary>
        public float Prepare(IEnumerable<string> names)
        {
            if (grid == null || grid.NeedsRebake || names == null)
                return 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (string name in names)
            {
                var profile = FindProfile(name);
                if (profile == null)
                {
                    Debug.LogWarning($"[MapNavigation] '{this.name}' has no navigation profile '{name}' to prepare. Profiles: {string.Join(", ", ProfileNames())}.", this);
                    continue;
                }
                grid.GetLabelledView(profile);
            }
            return (float)clock.Elapsed.TotalMilliseconds;
        }

        public MapNavigationGrid Grid => grid;
        public void SetGrid(MapNavigationGrid value) => grid = value;
        /// <summary>The map's objects as data (the grid's <see cref="MapNavigationGrid.Objects"/>).</summary>
        public MapObjectIndex Objects => grid != null ? grid.Objects : null;

        /// <summary>
        /// The profile with this name (case-insensitive); the first profile for null or empty. Throws for an unknown name.
        /// </summary>
        public MapNavProfile GetProfile(string name)
        {
            var profile = FindProfile(name);
            if (profile == null)
                throw new ArgumentException($"Unknown navigation profile '{name}'. Profiles: {string.Join(", ", ProfileNames())}.");
            return profile;
        }

        /// <summary>Like <see cref="GetProfile"/> but returns null for an unknown name.</summary>
        public MapNavProfile FindProfile(string name)
        {
            EnsureProfile();
            if (string.IsNullOrEmpty(name))
                return profiles[0];
            foreach (var profile in profiles)
                if (profile != null && string.Equals(profile.name, name, StringComparison.OrdinalIgnoreCase))
                    return profile;
            return null;
        }

        public IEnumerable<string> ProfileNames()
        {
            EnsureProfile();
            foreach (var profile in profiles)
                if (profile != null)
                    yield return profile.name;
        }

        /// <summary>A* route for the named profile (the first profile for null). False without a baked grid.</summary>
        public bool TryFindPath(string profile, Vector3 from, Vector3 to, List<Vector3> path)
        {
            var navProfile = GetProfile(profile);
            if (grid != null)
                return grid.TryFindPath(navProfile, from, to, path);
            path.Clear();
            return false;
        }

        /// <summary>Puts a moving actor on the map where it is now; see <see cref="MapObjectIndex.UpdatePosition"/>. No-op without a bake.</summary>
        public void UpdatePosition(INaviActor actor) => Objects?.UpdatePosition(actor);

        /// <summary>Takes a moving actor off the map; see <see cref="MapObjectIndex.RemoveActor"/>.</summary>
        public bool RemoveActor(INaviActor actor) => Objects != null && Objects.RemoveActor(actor);

        private void EnsureProfile()
        {
            profiles ??= new List<MapNavProfile>();
            profiles.RemoveAll(profile => profile == null);
            if (profiles.Count == 0)
                profiles.Add(MapNavProfile.Character());
        }

        private void OnValidate() => EnsureProfile();
    }
}
