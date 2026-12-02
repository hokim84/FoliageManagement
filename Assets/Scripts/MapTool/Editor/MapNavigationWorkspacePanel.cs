using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace PWTA.MapTool
{
    internal sealed class MapNavigationWorkspacePanel : IDisposable
    {
        private readonly Foldout panel;
        private readonly Action<string, HelpBoxMessageType> message;
        private readonly List<List<Vector3>> routes = new List<List<Vector3>>();
        private readonly Vector2Field from;
        private readonly Vector2Field to;
        private MapTerrainRoot map;

        public MapNavigationWorkspacePanel(Foldout panel, Action<Action> run, Action<string, HelpBoxMessageType> message)
        {
            this.panel = panel;
            this.message = message;
            from = panel.Q<Vector2Field>("routeFrom");
            to = panel.Q<Vector2Field>("routeTo");
            panel.Q<Button>("navigationSettings").clicked += () => run(() =>
            {
                var settings = MapNavigationAuthoring.GetOrCreate(map);
                Selection.activeGameObject = settings.gameObject;
                Show("Edit the Map Navigation component in the Inspector, then bake the grid.");
            });
            panel.Q<Button>("bakeNavigation").clicked += () => run(() =>
            {
                var grid = Bake();
                Show($"Baked {grid.Width} × {grid.Depth} cells. Save the map to keep the bake.");
            });
            panel.Q<Button>("findRoute").clicked += () => run(PreviewRoute);
            panel.Q<Button>("checkRoutes").clicked += () => run(CheckRoutes);
            // The grid itself is drawn by the shared Scene view overlay (MapNavDebugDrawer); this toggle mirrors it.
            var showGrid = panel.Q<Toggle>("showNavigation");
            showGrid.SetValueWithoutNotify(MapNavDebugSettings.Enabled);
            showGrid.RegisterValueChangedCallback(e => MapNavDebugSettings.Enabled = e.newValue);
            MapNavDebugSettings.Changed += SyncToggle;
            panel.Q<Button>("blockAtPivot").clicked += () => run(() =>
            {
                var view = SceneView.lastActiveSceneView;
                if (view == null)
                    throw new InvalidOperationException("Open a Scene view to place the block.");
                float width = panel.Q<FloatField>("manualBlockWidth").value;
                Vector3 center = view.pivot;
                MapNavigationAuthoring.AddManualBlock(map,
                    new Rect(center.x - width / 2, center.z - width / 2, width, width));
                Bake();
                Show("Added a manual block. Edit or remove it in Manual Blocks XZ on the map root.");
            });
            var body = panel.Q<EnumField>("playTesterBody");
            body.Init(MapPlayTester.BodyKind.Character);
            panel.Q<Button>("addPlayTester").clicked += () => run(() =>
            {
                var tester = MapPlayTestAuthoring.Place(map, (MapPlayTester.BodyKind)body.value);
                Selection.activeGameObject = tester.gameObject;
                Show("Added the play tester at the entrance. Press Play; a missing grid is baked first.");
            });
            SceneView.duringSceneGui += Draw;
        }

        public void Bind(MapTerrainRoot current)
        {
            routes.Clear();
            SceneView.RepaintAll();
            if (map == current)
                return;
            map = current;
            if (map == null)
                return;
            if (map.TryGetComponent<MapNavigation>(out var settings))
            {
                from.value = settings.entranceXZ;
                to.value = settings.plazaXZ;
            }
            else if (map.Terrain != null && map.Terrain.terrainData != null)
            {
                var origin = map.Terrain.GetPosition();
                var size = map.Terrain.terrainData.size;
                from.value = new Vector2(origin.x + size.x * 0.5f, origin.z + size.z * 0.025f);
                to.value = new Vector2(origin.x + size.x * 0.5f, origin.z + size.z * 0.39f);
            }
        }

        public void Dispose()
        {
            SceneView.duringSceneGui -= Draw;
            MapNavDebugSettings.Changed -= SyncToggle;
        }

        private void SyncToggle() => panel.Q<Toggle>("showNavigation")?.SetValueWithoutNotify(MapNavDebugSettings.Enabled);

        private MapNavigationGrid Bake()
        {
            routes.Clear();
            var grid = MapNavigationAuthoring.Bake(map);
            SceneView.RepaintAll();
            return grid;
        }

        /// <summary>The baked grid, baking first only when there is none or it is out of date.</summary>
        private MapNavigationGrid BakedGrid()
        {
            var navigation = map.GetComponent<MapNavigation>();
            return navigation != null && navigation.Grid != null && !navigation.Grid.NeedsRebake ? navigation.Grid : Bake();
        }

        private void PreviewRoute()
        {
            routes.Clear();
            var grid = BakedGrid();
            var route = MapNavigationAuthoring.CheckRoute(grid, map.GetComponent<MapNavigation>().GetProfile(null), World(from.value), World(to.value));
            if (route.reachable)
            {
                routes.Add(route.path);
                Show($"Route found: {route.path.Count} cells, {route.Meters:0.#} m.");
            }
            else
            {
                Show($"No route ({route.Reason}). Start: {route.startBlock}. End: {route.destinationBlock}.", HelpBoxMessageType.Warning);
            }
            SceneView.RepaintAll();
        }

        private void CheckRoutes()
        {
            routes.Clear();
            BakedGrid();
            var checks = MapNavigationAuthoring.CheckConnections(map, map.GetComponent<MapNavigation>().GetProfile(null));
            var missing = new List<string>();
            foreach (var route in checks)
                if (route.reachable)
                    routes.Add(route.path);
                else
                    missing.Add($"{route.name} ({route.destination.x:0.##}, {route.destination.z:0.##})");
            Show(missing.Count == 0 ? $"All {routes.Count} destinations are reachable."
                : $"Reachable: {routes.Count}. Unreachable: {string.Join(", ", missing)}.",
                missing.Count == 0 ? HelpBoxMessageType.Info : HelpBoxMessageType.Warning);
            SceneView.RepaintAll();
        }

        private void Draw(SceneView view)
        {
            if (Event.current.type != EventType.Repaint || map == null ||
                !map.TryGetComponent<MapNavigation>(out var settings) || settings.Grid == null)
                return;
            using (new Handles.DrawingScope(Color.cyan))
            {
                foreach (var path in routes)
                    for (int i = 1; i < path.Count; i++)
                        Handles.DrawLine(path[i - 1] + Vector3.up * 0.18f, path[i] + Vector3.up * 0.18f, 3);
            }
        }

        private static Vector3 World(Vector2 xz) => new Vector3(xz.x, 0, xz.y);

        private void Show(string text, HelpBoxMessageType type = HelpBoxMessageType.Info) => message(text, type);
    }
}
