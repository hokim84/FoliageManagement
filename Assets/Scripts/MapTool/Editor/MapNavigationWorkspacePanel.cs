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
            panel.Q<Toggle>("showNavigation").RegisterValueChangedCallback(_ => SceneView.RepaintAll());
            panel.Q<Button>("blockAtPivot").clicked += () => run(() =>
            {
                var view = SceneView.lastActiveSceneView;
                if (view == null)
                    throw new InvalidOperationException("Open a Scene view to place the mask.");
                float width = panel.Q<FloatField>("manualBlockWidth").value;
                Vector3 center = view.pivot;
                MapNavigationAuthoring.AddManualBlock(map,
                    new Rect(center.x - width / 2, center.z - width / 2, width, width));
                Bake();
                Show("Added manual mask. Select the map root to edit or remove it.");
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

        public void Dispose() => SceneView.duringSceneGui -= Draw;

        private MapNavigationGrid Bake()
        {
            routes.Clear();
            var grid = MapNavigationAuthoring.Bake(map);
            SceneView.RepaintAll();
            return grid;
        }

        private void PreviewRoute()
        {
            var grid = Bake();
            var path = new List<Vector3>();
            if (grid.TryFindPath(World(from.value), World(to.value), path))
            {
                routes.Add(path);
                Show($"Route found across {path.Count} cells.");
            }
            else
            {
                Show($"No route. Start mask: {grid.BlockAt(World(from.value))}. End mask: {grid.BlockAt(World(to.value))}.",
                    HelpBoxMessageType.Warning);
            }
        }

        private void CheckRoutes()
        {
            var grid = Bake();
            var settings = map.GetComponent<MapNavigation>();
            var start = World(settings.entranceXZ);
            var missing = new List<string>();
            Check("Plaza", World(settings.plazaXZ));
            foreach (var placement in map.GetComponentsInChildren<MapPrefabPlacement>())
                if (placement.Settings.hasEntrance)
                    Check(placement.name, placement.EntrancePosition);
            Show(missing.Count == 0 ? $"All {routes.Count} destinations are reachable."
                : $"Reachable: {routes.Count}. Unreachable: {string.Join(", ", missing)}.",
                missing.Count == 0 ? HelpBoxMessageType.Info : HelpBoxMessageType.Warning);

            void Check(string label, Vector3 destination)
            {
                var path = new List<Vector3>();
                if (grid.TryFindPath(start, destination, path))
                    routes.Add(path);
                else
                    missing.Add($"{label} ({destination.x:0.##}, {destination.z:0.##})");
            }
        }

        private void Draw(SceneView view)
        {
            if (Event.current.type != EventType.Repaint || map == null ||
                !map.TryGetComponent<MapNavigation>(out var settings) || settings.Grid == null)
                return;
            var grid = settings.Grid;
            using (new Handles.DrawingScope(Color.cyan))
            {
                foreach (var path in routes)
                    for (int i = 1; i < path.Count; i++)
                        Handles.DrawLine(path[i - 1] + Vector3.up * 0.18f, path[i] + Vector3.up * 0.18f, 3);
                if (!panel.Q<Toggle>("showNavigation").value)
                    return;

                // Keep the overlay responsive when zoomed out by limiting it to a region around the pivot.
                Vector3 pivot = view.pivot;
                Vector3 first = grid.CellCenter(0, 0);
                int centerX = Mathf.RoundToInt((pivot.x - first.x) / grid.CellSize);
                int centerZ = Mathf.RoundToInt((pivot.z - first.z) / grid.CellSize);
                float half = grid.CellSize * 0.42f;
                var quad = new Vector3[4];
                for (int z = Mathf.Max(0, centerZ - 30); z < Mathf.Min(grid.Depth, centerZ + 31); z++)
                    for (int x = Mathf.Max(0, centerX - 30); x < Mathf.Min(grid.Width, centerX + 31); x++)
                    {
                        var reason = grid.BlockAt(x, z);
                        Vector3 center = grid.CellCenter(x, z) + Vector3.up * 0.12f;
                        if (reason != NavigationBlock.None)
                        {
                            Color color = Color.gray;
                            if ((reason & NavigationBlock.Prefab) != 0) color = Color.red;
                            if ((reason & NavigationBlock.Hole) != 0) color = Color.blue;
                            if ((reason & NavigationBlock.Manual) != 0) color = Color.magenta;
                            color.a = 0.42f;
                            quad[0] = center + new Vector3(-half, 0, -half);
                            quad[1] = center + new Vector3(-half, 0, half);
                            quad[2] = center + new Vector3(half, 0, half);
                            quad[3] = center + new Vector3(half, 0, -half);
                            Handles.DrawSolidRectangleWithOutline(quad, color, Color.clear);
                            continue;
                        }

                        using (new Handles.DrawingScope(new Color(1, 0.55f, 0)))
                        {
                            if (!grid.CanStep(x, z, 0) && grid.BlockAt(x + 1, z) == NavigationBlock.None)
                                Handles.DrawLine(center + new Vector3(half, 0, -half), center + new Vector3(half, 0, half));
                            if (!grid.CanStep(x, z, 1) && grid.BlockAt(x, z + 1) == NavigationBlock.None)
                                Handles.DrawLine(center + new Vector3(-half, 0, half), center + new Vector3(half, 0, half));
                        }
                    }
            }
        }

        private static Vector3 World(Vector2 xz) => new Vector3(xz.x, 0, xz.y);

        private void Show(string text, HelpBoxMessageType type = HelpBoxMessageType.Info) => message(text, type);
    }
}
