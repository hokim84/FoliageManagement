using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// The baked navigation grid for one profile: walkable cells reachable from the entrance, walkable cells cut off from
    /// it, closed cells in the Scene overlay's colours, and the routes from the entrance.
    /// </summary>
    internal sealed class NavigationCapture : MapCaptureMode
    {
        public override string Name => "navigation";

        public override Color32[] Draw(CaptureRequest request, MapCapture.Result result)
        {
            MapTerrainRoot map = request.Map;
            var navigation = map.GetComponent<MapNavigation>();
            var grid = navigation != null ? navigation.Grid : null;
            if (grid == null)
                throw new InvalidOperationException("Bake navigation before capturing the navigation layer.");
            var profile = navigation.GetProfile(request.NavigationProfile);
            var navView = grid.GetLabelledView(profile);
            var occupantsInCell = new List<int>();

            // Walkable cells outside the entrance's connected area stand out.
            var reachable = new bool[grid.Width * grid.Depth];
            var entrance = new Vector3(navigation.entranceXZ.x, 0, navigation.entranceXZ.y);
            bool entranceOpen = grid.TryGetCell(entrance, out int startX, out int startZ) && navView.Open(startX, startZ);
            int entranceArea = entranceOpen ? navView.Area(startX, startZ) : 0;
            for (int z = 0; z < grid.Depth; z++)
                for (int x = 0; x < grid.Width; x++)
                    reachable[z * grid.Width + x] = entranceArea != 0 && navView.Open(x, z) && navView.Area(x, z) == entranceArea;

            int walkable = 0, reached = 0, edgeLimited = 0;
            var cellColors = new Color[grid.Width * grid.Depth];
            for (int z = 0; z < grid.Depth; z++)
                for (int x = 0; x < grid.Width; x++)
                {
                    int i = z * grid.Width + x;
                    NavigationBlock block = navView.Reason(x, z);
                    if (block != NavigationBlock.None)
                    {
                        // Closed cells use the Scene overlay's colours, made opaque over a dark base.
                        Color overlay = MapNavDebug.CellColor(grid, navView, x, z, MapNavDebugMode.Blocking, occupantsInCell);
                        cellColors[i] = Color.Lerp(new Color(0.16f, 0.17f, 0.16f), new Color(overlay.r, overlay.g, overlay.b), Mathf.Max(overlay.a, 0.45f) / 0.65f);
                        continue;
                    }
                    walkable++;
                    bool limited = navView.StepLimited(x, z);
                    if (limited) edgeLimited++;
                    if (reachable[i]) reached++;
                    cellColors[i] = limited ? new Color(0.95f, 0.58f, 0.18f) :
                        reachable[i] ? new Color(0.3f, 0.62f, 0.36f) : new Color(0.33f, 0.24f, 0.45f);
                }

            int width = request.Width, height = request.Height;
            var pixels = new Color32[width * height];
            Vector3 origin = request.Origin;
            Vector3 size = request.Size;
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                {
                    var world = new Vector3(origin.x + (x + 0.5f) / width * size.x, 0, origin.z + (z + 0.5f) / height * size.z);
                    grid.ClampCell(world, out int cellX, out int cellZ);
                    Color color = cellColors[cellZ * grid.Width + cellX];
                    color *= Mathf.Lerp(0.8f, 1.05f, request.Shade(x, z));
                    color.a = 1;
                    pixels[z * width + x] = (Color32)color;
                }

            // Routes from the entrance to the plaza and each prefab entrance.
            var frame = new CaptureFrame(map, request.Data, width, height);
            var routes = new List<object>();
            foreach (var route in MapNavigationAuthoring.CheckConnections(map, profile))
            {
                for (int i = 1; i < route.path.Count; i++)
                    frame.Line(pixels, route.path[i - 1], route.path[i], new Color32(255, 255, 255, 255), 2);
                bool destinationReachable = grid.TryGetCell(route.destination, out int dx, out int dz) && reachable[dz * grid.Width + dx];
                routes.Add(new { route.name, route.reachable, inReachableArea = destinationReachable });
            }

            result.legend = new
            {
                green = "walkable and reachable from the entrance",
                orange = "walkable, but slope or step blocks moving to at least one neighbour",
                purple = "walkable but NOT reachable from the entrance (look here for breaks)",
                closedCells = MapNavDebug.Legend(MapNavDebugMode.Blocking),
                whiteLines = "routes from the entrance"
            };
            result.metrics = new
            {
                profile = profile.name,
                profileRadius = profile.radius,
                occupants = grid.Objects != null ? grid.Objects.Count : 0,
                viewBuildMs = CaptureShading.Round(navView.buildMilliseconds),
                cellSize = grid.CellSize,
                percentWalkable = CaptureShading.Round(walkable * 100f / Mathf.Max(1, grid.Width * grid.Depth)),
                percentOfWalkableReachable = CaptureShading.Round(reached * 100f / Mathf.Max(1, walkable)),
                slopeOrStepLimitedCells = edgeLimited,
                entranceOpen,
                routes = routes.ToArray()
            };
            return pixels;
        }
    }
}
