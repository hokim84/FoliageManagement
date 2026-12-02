using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.UIElements;

namespace PWTA.MapTool
{
    /// <summary>Navigation grid overlay settings, kept in EditorPrefs.</summary>
    public static class MapNavDebugSettings
    {
        private const string Prefix = "PWTA.MapTool.NavDebug.";
        public static event Action Changed;

        public static bool Enabled { get => EditorPrefs.GetBool(Prefix + "Enabled", false); set => Set("Enabled", value); }
        public static MapNavDebugMode Mode { get => (MapNavDebugMode)EditorPrefs.GetInt(Prefix + "Mode", 0); set => Set("Mode", (int)value); }
        /// <summary>Profile name; empty means the map's first profile.</summary>
        public static string Profile { get => EditorPrefs.GetString(Prefix + "Profile", ""); set => Set("Profile", value ?? ""); }
        /// <summary>Meters around the Scene view pivot; 0 draws the whole map.</summary>
        public static float Radius { get => EditorPrefs.GetFloat(Prefix + "Radius", 40); set => Set("Radius", Mathf.Max(0, value)); }
        public static float Opacity { get => EditorPrefs.GetFloat(Prefix + "Opacity", 1); set => Set("Opacity", Mathf.Clamp(value, 0.1f, 1.5f)); }
        public static bool ShowOccupants { get => EditorPrefs.GetBool(Prefix + "ShowOccupants", true); set => Set("ShowOccupants", value); }
        public static bool ShowHover { get => EditorPrefs.GetBool(Prefix + "ShowHover", true); set => Set("ShowHover", value); }

        private static void Set(string key, bool value) { if (EditorPrefs.GetBool(Prefix + key) == value && EditorPrefs.HasKey(Prefix + key)) return; EditorPrefs.SetBool(Prefix + key, value); Notify(); }
        private static void Set(string key, int value) { if (EditorPrefs.GetInt(Prefix + key) == value && EditorPrefs.HasKey(Prefix + key)) return; EditorPrefs.SetInt(Prefix + key, value); Notify(); }
        private static void Set(string key, float value) { if (Mathf.Approximately(EditorPrefs.GetFloat(Prefix + key), value) && EditorPrefs.HasKey(Prefix + key)) return; EditorPrefs.SetFloat(Prefix + key, value); Notify(); }
        private static void Set(string key, string value) { if (EditorPrefs.GetString(Prefix + key) == value && EditorPrefs.HasKey(Prefix + key)) return; EditorPrefs.SetString(Prefix + key, value); Notify(); }

        private static void Notify()
        {
            Changed?.Invoke();
            SceneView.RepaintAll();
        }
    }

    /// <summary>
    /// Draws the active map's navigation grid in every Scene view: one coloured mesh for the cells (rebuilt only when
    /// the grid, profile, mode or range changes), occupant outlines, and a hover box describing the cell under the mouse.
    /// </summary>
    [InitializeOnLoad]
    public static class MapNavDebugDrawer
    {
        private const float Lift = 0.08f;
        private const int MaxOutlines = 2000;

        private static Mesh mesh;
        private static Material material;
        private static readonly List<int> scratch = new List<int>();
        private static (MapNavigationGrid grid, MapNavView view, MapNavDebugMode mode, RectInt cells, float opacity, int dirty) built;
        private static Vector2Int hoverCell = new Vector2Int(-1, -1);

        public static int LastQuadCount { get; private set; }
        public static float LastBuildMilliseconds { get; private set; }
        public static string Status { get; private set; } = "";

        static MapNavDebugDrawer()
        {
            SceneView.duringSceneGui -= OnSceneGui;
            SceneView.duringSceneGui += OnSceneGui;
            MapNavDebugSettings.Changed += () => built.grid = null;
        }

        /// <summary>The active map's navigation, its grid and the profile the overlay should show (null when there is no grid).</summary>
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

        private static void OnSceneGui(SceneView sceneView)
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
                DrawHover(grid, view, current.mousePosition);
            Status = $"{profile.name} · {MapNavDebugSettings.Mode} · {LastQuadCount:N0} cells drawn · view {view.buildMilliseconds:0} ms · mesh {LastBuildMilliseconds:0} ms" +
                (!grid.Represents(profile) ? " · profile changed since the bake (lower step or more blocking kinds): rebake, low objects were not recorded" : "");
        }

        /// <summary>Rebuilds the cell mesh when anything it shows has changed. Public so tools and tests can inspect it.</summary>
        public static Mesh EnsureMesh(MapNavigationGrid grid, MapNavView view, RectInt cells)
        {
            var mode = MapNavDebugSettings.Mode;
            float opacity = MapNavDebugSettings.Opacity;
            int dirty = EditorUtility.GetDirtyCount(grid);
            if (mesh != null && built.grid == grid && built.view == view && built.mode == mode &&
                built.cells.Equals(cells) && Mathf.Approximately(built.opacity, opacity) && built.dirty == dirty)
                return mesh;
            if (mesh == null)
                mesh = new Mesh { name = "Navigation grid overlay", hideFlags = HideFlags.HideAndDontSave };
            var clock = System.Diagnostics.Stopwatch.StartNew();
            LastQuadCount = MapNavDebug.BuildMesh(mesh, grid, view, mode, cells, Lift, opacity, scratch);
            LastBuildMilliseconds = (float)clock.Elapsed.TotalMilliseconds;
            built = (grid, view, mode, cells, opacity, dirty);
            return mesh;
        }

        private static void EnsureMaterial()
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

        private static void DrawOccupants(MapNavigationGrid grid, MapNavView view, RectInt cells)
        {
            float size = grid.CellSize;
            var area = new Rect(grid.Origin.x + cells.xMin * size, grid.Origin.z + cells.yMin * size, cells.width * size, cells.height * size);
            var objects = grid.Objects;
            if (objects == null)
                return;
            var outlines = new List<MapNavOccupant>();
            var partIndices = new List<int>();
            objects.GetActivePartsInRect(area, partIndices);
            foreach (int index in partIndices)
                outlines.Add(objects.GetPart(index));
            var actorOutlines = new List<MapNavOccupant>();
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

        private static void DrawHover(MapNavigationGrid grid, MapNavView view, Vector2 mouse)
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
            var view2 = SceneView.currentDrawingSceneView;
            if (view2 != null)
            {
                rect.x = Mathf.Min(rect.x, view2.position.width - rect.width - 4);
                rect.y = Mathf.Min(rect.y, view2.position.height - rect.height - 24);
            }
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

        [MenuItem("Map Tool/Navigation Grid Overlay", priority = 40)]
        private static void ToggleFromMenu()
        {
            MapNavDebugSettings.Enabled = !MapNavDebugSettings.Enabled;
            var sceneView = SceneView.lastActiveSceneView;
            if (MapNavDebugSettings.Enabled && sceneView != null && sceneView.TryGetOverlay(MapNavDebugOverlay.Id, out var overlay))
                overlay.displayed = true;
        }

        [MenuItem("Map Tool/Navigation Grid Overlay", true)]
        private static bool ToggleFromMenuCheck()
        {
            Menu.SetChecked("Map Tool/Navigation Grid Overlay", MapNavDebugSettings.Enabled);
            return true;
        }
    }

    /// <summary>Scene view panel with the overlay's settings, a legend and status.</summary>
    [Overlay(typeof(SceneView), Id, "Navigation Grid")]
    public sealed class MapNavDebugOverlay : Overlay
    {
        public const string Id = "map-navigation-grid";

        private Toggle show, outlines, hover;
        private DropdownField profile;
        private EnumField mode;
        private Slider radius, opacity;
        private Label legend, status;

        public override VisualElement CreatePanelContent()
        {
            var root = new VisualElement { style = { width = 300, paddingLeft = 4, paddingRight = 4, paddingBottom = 4 } };
            show = new Toggle("Show grid") { value = MapNavDebugSettings.Enabled };
            show.RegisterValueChangedCallback(e => MapNavDebugSettings.Enabled = e.newValue);
            profile = new DropdownField("Profile");
            profile.RegisterValueChangedCallback(e => MapNavDebugSettings.Profile = e.newValue);
            mode = new EnumField("Mode", MapNavDebugSettings.Mode);
            mode.RegisterValueChangedCallback(e => MapNavDebugSettings.Mode = (MapNavDebugMode)e.newValue);
            radius = new Slider("Radius (0 = all)", 0, 128) { value = MapNavDebugSettings.Radius, showInputField = true };
            radius.RegisterValueChangedCallback(e => MapNavDebugSettings.Radius = Mathf.Round(e.newValue));
            opacity = new Slider("Opacity", 0.1f, 1.5f) { value = MapNavDebugSettings.Opacity };
            opacity.RegisterValueChangedCallback(e => MapNavDebugSettings.Opacity = e.newValue);
            outlines = new Toggle("Occupant outlines") { value = MapNavDebugSettings.ShowOccupants };
            outlines.RegisterValueChangedCallback(e => MapNavDebugSettings.ShowOccupants = e.newValue);
            hover = new Toggle("Cell info under mouse") { value = MapNavDebugSettings.ShowHover };
            hover.RegisterValueChangedCallback(e => MapNavDebugSettings.ShowHover = e.newValue);
            legend = new Label { style = { whiteSpace = WhiteSpace.Normal, fontSize = 10, marginTop = 4 } };
            status = new Label { style = { whiteSpace = WhiteSpace.Normal, fontSize = 10, color = new Color(0.75f, 0.75f, 0.75f), marginTop = 2 } };
            foreach (var element in new VisualElement[] { show, profile, mode, radius, opacity, outlines, hover, legend, status })
                root.Add(element);
            Refresh();
            root.schedule.Execute(Refresh).Every(1000);
            return root;
        }

        private void Refresh()
        {
            if (show == null)
                return;
            show.SetValueWithoutNotify(MapNavDebugSettings.Enabled);
            mode.SetValueWithoutNotify(MapNavDebugSettings.Mode);
            var names = new List<string>();
            if (MapNavDebugDrawer.TryGetTarget(out var navigation, out var grid, out var current))
            {
                names.AddRange(navigation.ProfileNames());
            }
            profile.choices = names;
            profile.SetValueWithoutNotify(current != null ? current.name : "(no grid)");
            profile.SetEnabled(names.Count > 0);
            legend.text = MapNavDebug.Legend(MapNavDebugSettings.Mode);
            status.text = MapNavDebugSettings.Enabled ? MapNavDebugDrawer.Status : "Hidden. Turn on Show grid.";
        }
    }
}
