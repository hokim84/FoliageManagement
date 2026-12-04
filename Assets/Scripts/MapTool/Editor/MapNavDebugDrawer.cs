using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Draws the active map's navigation grid in one Scene view: one coloured mesh for the cells (rebuilt only when the
    /// grid, profile, mode or range changes), occupant outlines, and a hover box describing the cell under the mouse.
    /// Each Scene view's <see cref="MapNavDebugOverlay"/> owns one; <see cref="Dispose"/> frees its mesh and material.
    /// </summary>
    public sealed class MapNavDebugDrawer
    {
        private const float Lift = 0.08f;
        private const int MaxOutlines = 2000;
        private const double ActorRedrawInterval = 0.1;

        private readonly List<int> scratch = new List<int>();
        private readonly List<MapNavOccupant> outlines = new List<MapNavOccupant>();
        private readonly List<MapNavOccupant> actorOutlines = new List<MapNavOccupant>();
        private readonly List<int> partIndices = new List<int>();
        private Mesh mesh;
        private Material material;
        private (MapNavigationGrid grid, MapNavView view, MapNavDebugMode mode, RectInt cells, float opacity,
            int dirty, int objectsVersion, int actorVersion) built;
        private double nextActorRedraw;
        private Vector2Int hoverCell = new Vector2Int(-1, -1);

        public int LastQuadCount { get; private set; }
        public float LastBuildMilliseconds { get; private set; }
        /// <summary>What the last draw showed, or why it showed nothing.</summary>
        public string Status { get; private set; } = "";

        /// <summary>The active map's navigation, its grid and the profile the overlay should show (false when there is no grid).</summary>
        public static bool TryGetTarget(out MapNavigation navigation, out MapNavigationGrid grid, out MapNavProfile profile)
        {
            navigation = null;
            grid = null;
            profile = null;
            var map = MapWorkspace.ActiveMap;
            if (map == null || !map.TryGetComponent(out navigation) || navigation.Grid == null)
                return false;
            grid = navigation.Grid;
            profile = navigation.FindProfile(MapNavDebugSettings.Profile) ?? navigation.GetProfile(null);
            return true;
        }

        /// <summary>Cells the overlay covers for a Scene view centred on <paramref name="pivot"/> (centre snapped to 16-cell steps).</summary>
        public static RectInt CellRange(MapNavigationGrid grid, Vector3 pivot, float radius)
        {
            if (radius <= 0)
                return new RectInt(0, 0, grid.Width, grid.Depth);
            int reach = Mathf.CeilToInt(radius / grid.CellSize);
            int cx = Mathf.FloorToInt((pivot.x - grid.Origin.x) / grid.CellSize), cz = Mathf.FloorToInt((pivot.z - grid.Origin.z) / grid.CellSize);
            // Move the range in steps of 16 cells so panning the camera does not rebuild the mesh every frame.
            cx = Mathf.RoundToInt(cx / 16f) * 16;
            cz = Mathf.RoundToInt(cz / 16f) * 16;
            int xMin = Mathf.Clamp(cx - reach, 0, grid.Width), zMin = Mathf.Clamp(cz - reach, 0, grid.Depth);
            int xMax = Mathf.Clamp(cx + reach + 1, 0, grid.Width), zMax = Mathf.Clamp(cz + reach + 1, 0, grid.Depth);
            return new RectInt(xMin, zMin, xMax - xMin, zMax - zMin);
        }

        /// <summary>Draws into <paramref name="sceneView"/> (call from its duringSceneGui).</summary>
        public void Draw(SceneView sceneView)
        {
            if (!MapNavDebugSettings.Enabled)
                return;
            if (!TryGetTarget(out _, out var grid, out var profile))
            {
                Status = MapWorkspace.ActiveMap == null ? "No map in the active scene." : "Bake navigation to see the grid.";
                return;
            }
            if (grid.NeedsRebake)
            {
                Status = "This grid was baked by an older Map Tool. Bake navigation again.";
                return;
            }
            var view = grid.GetView(profile);
            var cells = CellRange(grid, sceneView.pivot, MapNavDebugSettings.Radius);
            Event current = Event.current;

            if (MapNavDebugSettings.ShowHover)
            {
                sceneView.wantsMouseMove = true;
                if (current.type == EventType.MouseMove)
                {
                    var cell = CellUnderMouse(grid, current.mousePosition);
                    if (cell != hoverCell)
                    {
                        hoverCell = cell;
                        sceneView.Repaint();
                    }
                }
            }
            if (current.type != EventType.Repaint)
                return;

            EnsureMesh(grid, view, cells);
            EnsureMaterial();
            material.SetPass(0);
            Graphics.DrawMeshNow(mesh, Matrix4x4.identity);

            if (MapNavDebugSettings.ShowOccupants)
                DrawOccupants(grid, view, cells);
            if (MapNavDebugSettings.ShowHover && hoverCell.x >= 0)
                DrawHover(grid, view, current.mousePosition, sceneView);
            Status = $"{profile.name} · {MapNavDebugSettings.Mode} · {LastQuadCount:N0} cells drawn · view {view.buildMilliseconds:0} ms · mesh {LastBuildMilliseconds:0} ms" +
                (!grid.Represents(profile) ? " · profile changed since the bake (lower step or more blocking kinds): rebake, low objects were not recorded" : "");
        }

        /// <summary>Rebuilds the cell mesh when anything it shows has changed. Public so tools and tests can inspect it.</summary>
        public Mesh EnsureMesh(MapNavigationGrid grid, MapNavView view, RectInt cells)
        {
            var mode = MapNavDebugSettings.Mode;
            float opacity = MapNavDebugSettings.Opacity;
            int dirty = EditorUtility.GetDirtyCount(grid);
            int objectsVersion = grid.ObjectsVersion;
            int actorVersion = mode == MapNavDebugMode.Blocking ? grid.Objects?.ActorVersion ?? 0 : 0;
            double now = EditorApplication.timeSinceStartup;
            if (mesh != null && built.grid == grid && built.view == view && built.mode == mode &&
                built.cells.Equals(cells) && Mathf.Approximately(built.opacity, opacity) && built.dirty == dirty &&
                built.objectsVersion == objectsVersion && (built.actorVersion == actorVersion || now < nextActorRedraw))
                return mesh;
            if (mesh == null)
                mesh = new Mesh { name = "Navigation grid overlay", hideFlags = HideFlags.HideAndDontSave };
            var clock = System.Diagnostics.Stopwatch.StartNew();
            LastQuadCount = MapNavDebug.BuildMesh(mesh, grid, view, mode, cells, Lift, opacity, scratch);
            LastBuildMilliseconds = (float)clock.Elapsed.TotalMilliseconds;
            built = (grid, view, mode, cells, opacity, dirty, objectsVersion, actorVersion);
            nextActorRedraw = now + ActorRedrawInterval;
            return mesh;
        }

        /// <summary>Frees the mesh and material.</summary>
        public void Dispose()
        {
            if (mesh != null)
                Object.DestroyImmediate(mesh);
            if (material != null)
                Object.DestroyImmediate(material);
            mesh = null;
            material = null;
            built = default;
        }

        private void EnsureMaterial()
        {
            if (material != null)
                return;
            material = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
            material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            material.SetInt("_ZWrite", 0);
            material.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual);
        }

        private void DrawOccupants(MapNavigationGrid grid, MapNavView view, RectInt cells)
        {
            float size = grid.CellSize;
            var area = new Rect(grid.Origin.x + cells.xMin * size, grid.Origin.z + cells.yMin * size, cells.width * size, cells.height * size);
            var objects = grid.Objects;
            if (objects == null)
                return;
            outlines.Clear();
            objects.GetActivePartsInRect(area, partIndices);
            foreach (int index in partIndices)
                outlines.Add(objects.GetPart(index));
            objects.GetActiveActorOccupants(area, actorOutlines);
            outlines.AddRange(actorOutlines);
            int drawn = 0;
            foreach (var occupant in outlines)
            {
                if (drawn >= MaxOutlines)
                    break;
                drawn++;
                Color color = MapNavDebug.KindColor(occupant.kind);
                color.a = view.profile != null && view.profile.Blocks(occupant) ? 1 : 0.45f;
                Handles.color = color;
                float y = grid.SampleHeight(new Vector3(occupant.center.x, 0, occupant.center.y)) + Lift + 0.04f;
                if (occupant.shape == MapNavShape.Circle)
                {
                    Handles.DrawWireDisc(new Vector3(occupant.center.x, y, occupant.center.y), Vector3.up, Mathf.Max(0.05f, occupant.halfExtents.x), 2);
                    continue;
                }
                Quaternion rotation = Quaternion.Euler(0, occupant.yaw, 0);
                var c = new Vector3(occupant.center.x, y, occupant.center.y);
                Vector3 right = rotation * Vector3.right * occupant.halfExtents.x, forward = rotation * Vector3.forward * occupant.halfExtents.y;
                Handles.DrawAAPolyLine(2, c - right - forward, c - right + forward, c + right + forward, c + right - forward, c - right - forward);
            }
        }

        private void DrawHover(MapNavigationGrid grid, MapNavView view, Vector2 mouse, SceneView sceneView)
        {
            Vector3 center = grid.CellCenter(hoverCell.x, hoverCell.y);
            float half = grid.CellSize * 0.5f;
            Handles.color = Color.yellow;
            Vector3 Corner(float dx, float dz)
            {
                var p = new Vector3(center.x + dx, 0, center.z + dz);
                p.y = grid.SampleHeight(p) + Lift + 0.05f;
                return p;
            }
            Handles.DrawAAPolyLine(3, Corner(-half, -half), Corner(-half, half), Corner(half, half), Corner(half, -half), Corner(-half, -half));

            string text = MapNavDebug.Describe(grid, view, hoverCell.x, hoverCell.y, scratch);
            Handles.BeginGUI();
            var style = new GUIStyle(EditorStyles.helpBox) { fontSize = 11, richText = false, wordWrap = false };
            Vector2 size = style.CalcSize(new GUIContent(text));
            var rect = new Rect(mouse.x + 18, mouse.y + 18, size.x + 8, size.y + 4);
            rect.x = Mathf.Min(rect.x, sceneView.position.width - rect.width - 4);
            rect.y = Mathf.Min(rect.y, sceneView.position.height - rect.height - 24);
            GUI.Box(rect, text, style);
            Handles.EndGUI();
        }

        /// <summary>The grid cell under a GUI point, found by marching the mouse ray down to the walking surface.</summary>
        public static Vector2Int CellUnderMouse(MapNavigationGrid grid, Vector2 guiPoint)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(guiPoint);
            float step = Mathf.Max(0.1f, grid.CellSize * 0.5f);
            Vector3 previous = ray.origin;
            for (float t = step; t < 2000; t += step)
            {
                Vector3 point = ray.GetPoint(t);
                if (point.y <= grid.SampleHeight(point))
                {
                    // Refine between the last point above and this one below the surface.
                    Vector3 above = previous, below = point;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 middle = (above + below) * 0.5f;
                        if (middle.y <= grid.SampleHeight(middle)) below = middle; else above = middle;
                    }
                    return grid.TryGetCell(below, out int x, out int z) ? new Vector2Int(x, z) : new Vector2Int(-1, -1);
                }
                previous = point;
                // Speed up while far above the ground.
                if (point.y - grid.SampleHeight(point) > 20) t += step * 4;
            }
            return new Vector2Int(-1, -1);
        }
    }
}
