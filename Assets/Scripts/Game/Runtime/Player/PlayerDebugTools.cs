using System.Collections.Generic;
using PWTA.MapTool;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWTA.Game
{
    /// <summary>
    /// Map-testing aids around the <see cref="Player"/>: the planned route and its destination ring (red where a click was
    /// refused), the navigation grid overlay around the body (G; Shift+G changes what it colours), and a
    /// foliage shock wave at the cursor (middle click or F; through the procedural grass too, with the world's kill wave). It handles those keys itself (<see cref="IPlayerCommandHandler"/>);
    /// the player calls <see cref="Refresh"/> after it moves.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerDebugTools : MonoBehaviour, IPlayerCommandHandler
    {
        private const float ActorRedrawInterval = 0.05f;

        [Header("Grid overlay (G)")]
        [SerializeField] private bool showGrid;
        [SerializeField, Min(2)] private float gridOverlayRadius = 10;
        [SerializeField, Tooltip("What the overlay colours cells by. Shift+G cycles.")] private MapNavDebugMode gridOverlayMode = MapNavDebugMode.Blocking;
        [Header("Foliage shock wave (middle click or F at the cursor)")]
        [SerializeField, Min(0)] private float shockStrength = FoliageShockwaves.DefaultStrength;
        [SerializeField, Min(1)] private float shockRadius = FoliageShockwaves.DefaultRadius;
        [SerializeField, Min(1)] private float shockSpeed = FoliageShockwaves.DefaultSpeed;
        private FoliageEffects foliage;

        private Player owner;
        private LineRenderer routeLine, marker;
        private Material lineMaterial;
        private MeshFilter gridOverlay;
        private Vector2Int overlayCell = new Vector2Int(int.MinValue, 0);
        private int overlayObjectsVersion;
        private int overlayActorVersion;
        private float nextActorRedraw;
        private readonly List<int> occupantScratch = new List<int>();

        public bool ShowGrid => showGrid;
        public MapNavDebugMode GridMode => gridOverlayMode;
        private Player Owner => owner != null ? owner : owner = GetComponent<Player>();

        public void Handle(in PlayerCommands commands, Ray? cursorRay)
        {
            if (commands.toggleGrid)
                ToggleGrid();
            if (commands.cycleGridMode)
                Owner.Status.Show(CycleGridMode(), 2);
            if (commands.shockwaveAtCursor && cursorRay.HasValue && !ShockwaveAt(cursorRay.Value))
                Owner.Status.Show("Point at the ground for a shock wave.", 2);
        }

        public void ToggleGrid()
        {
            showGrid = !showGrid;
            Redraw();
        }

        /// <summary>Shows the overlay and colours it by the next mode.</summary>
        public string CycleGridMode()
        {
            showGrid = true;
            gridOverlayMode = (MapNavDebugMode)(((int)gridOverlayMode + 1) % System.Enum.GetValues(typeof(MapNavDebugMode)).Length);
            Redraw();
            return $"Grid overlay: {gridOverlayMode}";
        }

        /// <summary>The overlay is rebuilt on the next <see cref="Refresh"/> (the body or its profile changed).</summary>
        public void Redraw() => overlayCell.x = int.MinValue;

        /// <summary>A shock wave where <paramref name="ray"/> hits the ground or anything with a collider. False when it hits nothing.</summary>
        public bool ShockwaveAt(Ray ray)
        {
            if (!Physics.Raycast(ray, out RaycastHit hit, 2000, ~0, QueryTriggerInteraction.Ignore))
                return false;
            if (foliage == null)
                foliage = FoliageEffects.For(this); // the scene's effects, found on the first wave
            foliage?.Shockwaves.Trigger(hit.point + Vector3.up * 0.5f, shockStrength, shockRadius, shockSpeed);
            Owner.World?.Effects.GrassShock(hit.point);
            return true;
        }

        private void Build()
        {
            Shader unlit = Shader.Find("Sprites/Default");
            lineMaterial = new Material(unlit != null ? unlit : Shader.Find("Universal Render Pipeline/Unlit")) { hideFlags = HideFlags.DontSave };
            routeLine = Line("Route", 0.14f, false);
            marker = Line("Destination", 0.08f, true);
            var overlay = new GameObject("Grid Overlay");
            gridOverlay = overlay.AddComponent<MeshFilter>();
            overlay.AddComponent<MeshRenderer>().sharedMaterial = lineMaterial;
            gridOverlay.sharedMesh = new Mesh { name = "Grid Overlay", hideFlags = HideFlags.DontSave };
        }

        private LineRenderer Line(string name, float width, bool loop)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.sharedMaterial = lineMaterial;
            line.widthMultiplier = width;
            line.loop = loop;
            line.numCornerVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            return line;
        }

        /// <summary>Redraws the route, the destination ring and the grid overlay for the player's state.</summary>
        public void Refresh()
        {
            if (routeLine == null)
                Build();
            Player player = Owner;
            MapNavigationGrid grid = player.Motor?.Grid;
            RouteFollower route = player.Route;
            if (route != null && route.Active && grid != null)
            {
                var points = route.Points;
                int from = route.Index;
                routeLine.positionCount = points.Count - from + 1;
                routeLine.SetPosition(0, transform.position + Vector3.up * 0.2f);
                for (int i = from; i < points.Count; i++)
                    routeLine.SetPosition(i - from + 1, new Vector3(points[i].x, grid.SampleHeight(points[i]) + 0.2f, points[i].z));
                routeLine.startColor = routeLine.endColor = new Color(0.3f, 0.9f, 1f, 0.9f);
                Circle(route.Destination, new Color(0.3f, 0.9f, 1f, 1f), grid);
            }
            else
            {
                routeLine.positionCount = 0;
                if (route != null && route.TryGetRejectedPoint(out Vector3 rejected)) Circle(rejected, new Color(1f, 0.25f, 0.2f, 1f), grid);
                else marker.positionCount = 0;
            }
            UpdateGridOverlay(grid);
        }

        private void Circle(Vector3 center, Color color, MapNavigationGrid grid)
        {
            const int segments = 24;
            marker.positionCount = segments;
            marker.startColor = marker.endColor = color;
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                var point = center + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 0.7f;
                point.y = (grid != null ? grid.SampleHeight(point) : center.y) + 0.15f;
                marker.SetPosition(i, point);
            }
        }

        // Nearby cells as the current body's profile sees them, in the Scene overlay's colours (MapNavDebug).
        private void UpdateGridOverlay(MapNavigationGrid grid)
        {
            var renderer = gridOverlay.GetComponent<MeshRenderer>();
            renderer.enabled = showGrid && grid != null;
            if (!renderer.enabled || !grid.TryGetCell(transform.position, out int cx, out int cz))
                return;
            int actorVersion = gridOverlayMode == MapNavDebugMode.Blocking ? grid.Objects?.ActorVersion ?? 0 : 0;
            float now = Time.unscaledTime;
            if (overlayCell == new Vector2Int(cx, cz) && overlayObjectsVersion == grid.ObjectsVersion &&
                (overlayActorVersion == actorVersion || now < nextActorRedraw))
                return;
            overlayCell = new Vector2Int(cx, cz);
            overlayObjectsVersion = grid.ObjectsVersion;
            overlayActorVersion = actorVersion;
            nextActorRedraw = now + ActorRedrawInterval;
            int reach = Mathf.CeilToInt(gridOverlayRadius / grid.CellSize);
            var cells = new RectInt(cx - reach, cz - reach, reach * 2 + 1, reach * 2 + 1);
            MapNavDebug.BuildMesh(gridOverlay.sharedMesh, grid, grid.GetView(Owner.Motor.Profile), gridOverlayMode, cells, 0.06f, 1, occupantScratch, 0.05f);
        }

        private void OnDestroy()
        {
            if (lineMaterial != null) Destroy(lineMaterial);
            if (routeLine != null) Destroy(routeLine.gameObject);
            if (marker != null) Destroy(marker.gameObject);
            if (gridOverlay != null) { Destroy(gridOverlay.sharedMesh); Destroy(gridOverlay.gameObject); }
        }
    }
}
