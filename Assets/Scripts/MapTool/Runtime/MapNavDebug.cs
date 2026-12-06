using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWTA.MapTool
{
    /// <summary>What a navigation debug overlay colours cells by.</summary>
    public enum MapNavDebugMode
    {
        /// <summary>Why a cell is closed (and what stands there); orange where slope or step stops a move.</summary>
        Blocking,
        /// <summary>Surface type: road, mud, water...</summary>
        Surface,
        /// <summary>The profile's movement cost per cell, green (cheap) to red (expensive).</summary>
        Cost,
        /// <summary>Ground cover density (grass, ferns without colliders).</summary>
        Cover,
        /// <summary>Terrain slope relative to the profile's limit.</summary>
        Slope
    }

    /// <summary>
    /// Shared colours, cell descriptions and overlay meshes for navigation debugging. Used by the Scene view overlay in
    /// the editor and by the play tester's in-game grid.
    /// </summary>
    public static class MapNavDebug
    {
        /// <summary>What the colours of each mode mean, for panels and captures.</summary>
        public static string Legend(MapNavDebugMode mode)
        {
            switch (mode)
            {
                case MapNavDebugMode.Surface: return "Tan road · brown mud · ochre farmland · grey rock · yellow sand · cyan shallow · navy deep water (dark = closed)";
                case MapNavDebugMode.Cost: return "Green cheap → yellow 1× → red 3×+ · dark grey closed";
                case MapNavDebugMode.Cover: return "Green intensity = plants per m² (full at 4)";
                case MapNavDebugMode.Slope: return "Green ≤ half the profile's max slope · yellow at the limit · red above";
                default:
                    return "Green tree · grey rock · olive bush · red building · brown prop (pale = clearance around it)\n" +
                        "Blue hole · cyan surface it cannot enter · magenta manual block · dark grey map edge · orange slope/step limit\n" +
                        "Amber moving actor or position marker (pale = clearance around a blocker)";
            }
        }

        public static readonly Color Open = new Color(0.4f, 1f, 0.5f, 0.12f);
        public static readonly Color StepLimited = new Color(1f, 0.6f, 0.1f, 0.5f);
        public static readonly Color Hole = new Color(0.2f, 0.45f, 1f, 0.55f);
        public static readonly Color Manual = new Color(1f, 0.2f, 0.9f, 0.55f);
        public static readonly Color BlockedSurface = new Color(0.1f, 0.85f, 0.95f, 0.55f);
        public static readonly Color Boundary = new Color(0.3f, 0.3f, 0.3f, 0.5f);
        public static readonly Color Closed = new Color(0.18f, 0.18f, 0.2f, 0.6f);
        public static readonly Color Actor = new Color(1f, 0.72f, 0.05f, 0.75f);

        /// <summary>Alpha of cells that are closed only because they lie inside an occupant's clearance ring.</summary>
        public const float RingAlpha = 0.3f;
        /// <summary>Alpha of cells an occupant actually stands on.</summary>
        public const float OccupantAlpha = 0.65f;

        public static Color KindColor(MapNavKind kind)
        {
            switch (kind)
            {
                case MapNavKind.Tree: return new Color(0.1f, 0.55f, 0.15f, OccupantAlpha);
                case MapNavKind.Rock: return new Color(0.62f, 0.62f, 0.66f, OccupantAlpha);
                case MapNavKind.Bush: return new Color(0.58f, 0.62f, 0.12f, OccupantAlpha);
                case MapNavKind.Building: return new Color(1f, 0.22f, 0.16f, OccupantAlpha);
                case MapNavKind.Manual: return Manual;
                default: return new Color(0.62f, 0.38f, 0.16f, OccupantAlpha);
            }
        }

        public static Color SurfaceColor(MapNavSurface surface)
        {
            switch (surface)
            {
                case MapNavSurface.Road: return new Color(0.88f, 0.72f, 0.45f, 0.45f);
                case MapNavSurface.Mud: return new Color(0.45f, 0.29f, 0.14f, 0.5f);
                case MapNavSurface.Rock: return new Color(0.6f, 0.6f, 0.62f, 0.45f);
                case MapNavSurface.Sand: return new Color(0.95f, 0.88f, 0.45f, 0.45f);
                case MapNavSurface.ShallowWater: return new Color(0.1f, 0.85f, 0.95f, 0.5f);
                case MapNavSurface.DeepWater: return new Color(0.1f, 0.25f, 0.75f, 0.6f);
                case MapNavSurface.Farmland: return new Color(0.68f, 0.46f, 0.18f, 0.58f);
                default: return new Color(0.35f, 0.75f, 0.35f, 0.18f);
            }
        }

        /// <summary>Overlay colour of one cell as <paramref name="view"/>'s profile sees it. Alpha 0 means "draw nothing".</summary>
        public static Color CellColor(MapNavigationGrid grid, MapNavView view, int x, int z, MapNavDebugMode mode, List<int> scratch)
        {
            if (!view.Inside(x, z))
                return Color.clear;
            NavigationBlock reason = view.Reason(x, z);
            Vector3 center = grid.CellCenter(x, z);
            switch (mode)
            {
                case MapNavDebugMode.Surface:
                {
                    Color color = SurfaceColor(grid.SurfaceAt(center));
                    return reason != NavigationBlock.None ? Darken(color) : color;
                }
                case MapNavDebugMode.Cost:
                {
                    if (reason != NavigationBlock.None)
                        return Closed;
                    // 0.5 (fast road) → green, 1 → yellow, 3 or more → red.
                    float cost = view.costs[z * view.width + x];
                    float t = Mathf.Clamp01(Mathf.InverseLerp(0.5f, 3f, cost));
                    return Heat(t, 0.45f);
                }
                case MapNavDebugMode.Cover:
                {
                    float density = Mathf.Clamp01(grid.CoverAt(center) / 4f);
                    if (density <= 0)
                        return reason != NavigationBlock.None ? new Color(0, 0, 0, 0.15f) : Color.clear;
                    return new Color(0.25f, 0.95f, 0.3f, 0.08f + 0.6f * density);
                }
                case MapNavDebugMode.Slope:
                {
                    float limit = view.profile != null ? Mathf.Max(1, view.profile.maxSlope) : 40;
                    float ratio = grid.SlopeAt(center) / limit;
                    // Up to half the limit green, at the limit yellow, beyond it red.
                    Color color = ratio <= 0.5f ? Color.Lerp(new Color(0.3f, 0.85f, 0.35f), new Color(0.75f, 0.9f, 0.3f), ratio * 2)
                        : ratio <= 1 ? Color.Lerp(new Color(0.75f, 0.9f, 0.3f), new Color(1f, 0.85f, 0.15f), (ratio - 0.5f) * 2)
                        : new Color(0.95f, 0.2f, 0.12f);
                    color.a = ratio > 1 ? 0.6f : 0.3f;
                    return color;
                }
                default:
                    return BlockingColor(grid, view, x, z, center, reason, scratch);
            }
        }

        private static Color BlockingColor(MapNavigationGrid grid, MapNavView view, int x, int z, Vector3 center, NavigationBlock reason,
            List<int> scratch)
        {
            // Half the cell diagonal also picks up markers whose centre is near a cell corner.
            if (grid.Objects != null && grid.Objects.HasActorMarkerInRadius(center, grid.CellSize * 0.707107f))
                return Actor;
            if (reason == NavigationBlock.None)
                return view.StepLimited(x, z) ? StepLimited : Open;
            if ((reason & NavigationBlock.Hole) != 0) return Hole;
            if ((reason & NavigationBlock.Manual) != 0) return Manual;
            if ((reason & NavigationBlock.Surface) != 0) return BlockedSurface;
            if ((reason & NavigationBlock.Actor) != 0)
            {
                // Full colour where an actor stands, pale in its clearance ring.
                if (grid.Objects != null && grid.Objects.HasActorInRadius(center, grid.CellSize * 0.5f))
                    return Actor;
                Color ring = Actor;
                ring.a = RingAlpha;
                return ring;
            }
            if ((reason & (NavigationBlock.Obstacle | NavigationBlock.Prefab)) != 0)
            {
                // The blocking occupant standing in the cell decides the colour; cells only in the clearance ring are paler.
                MapNavKind kind = MapNavKind.None;
                if (scratch != null && grid.Objects != null)
                {
                    grid.GetPartsInCell(x, z, scratch);
                    foreach (int index in scratch)
                    {
                        var occupant = grid.Objects.GetPart(index);
                        if (view.profile != null && view.profile.Blocks(occupant)) { kind = occupant.kind; break; }
                    }
                }
                if (kind != MapNavKind.None)
                    return KindColor(kind);
                Color ring = (reason & NavigationBlock.Prefab) != 0 ? KindColor(MapNavKind.Building) : new Color(0.25f, 0.5f, 0.3f);
                ring.a = RingAlpha;
                return ring;
            }
            return Boundary;
        }

        private static Color Darken(Color color) => new Color(color.r * 0.45f, color.g * 0.45f, color.b * 0.45f, Mathf.Max(color.a, 0.5f));

        private static Color Heat(float t, float alpha)
        {
            Color color = t < 0.2f ? Color.Lerp(new Color(0.2f, 0.85f, 0.3f), new Color(0.85f, 0.9f, 0.25f), t / 0.2f)
                : Color.Lerp(new Color(0.85f, 0.9f, 0.25f), new Color(0.95f, 0.2f, 0.12f), (t - 0.2f) / 0.8f);
            color.a = alpha;
            return color;
        }

        /// <summary>Everything the grid knows about one cell, for a hover box or HUD.</summary>
        public static string Describe(MapNavigationGrid grid, MapNavView view, int x, int z, List<int> scratch)
        {
            if (!view.Inside(x, z))
                return "Outside the grid";
            var text = new StringBuilder();
            Vector3 center = grid.CellCenter(x, z);
            NavigationBlock reason = view.Reason(x, z);
            text.Append($"Cell {x}, {z}  ({center.x:0.0}, {center.z:0.0})  h {center.y:0.00} m\n");
            text.Append($"{view.profile?.name ?? "Default"}: {(reason == NavigationBlock.None ? "open" : "closed — " + reason)}");
            if (reason == NavigationBlock.None)
            {
                string blocked = "";
                for (int d = 0; d < 8; d++)
                    if (view.Inside(x + MapNavView.DX[d], z + MapNavView.DZ[d]) && !view.CanStep(x, z, d))
                        blocked += (blocked.Length > 0 ? " " : "") + DirectionName(d);
                text.Append($", cost {view.costs[z * view.width + x]:0.00}");
                if (blocked.Length > 0)
                    text.Append($", no step {blocked}");
                int area = view.Area(x, z);
                if (area != 0)
                    text.Append($", area #{area} ({view.areaSizes[area]} cells of {view.AreaCount} areas)");
            }
            text.Append('\n');
            text.Append($"Surface {grid.SurfaceAt(center)}, slope {grid.SlopeAt(center):0.#}°, cover {grid.CoverAt(center):0.#}/m²");
            if (scratch != null && grid.Objects != null && grid.GetPartsInCell(x, z, scratch) > 0)
            {
                text.Append($"\nOccupants ({scratch.Count}):");
                int shown = 0;
                foreach (int index in scratch)
                {
                    if (shown++ == 4) { text.Append($"\n  … {scratch.Count - 4} more"); break; }
                    var occupant = grid.Objects.GetPart(index);
                    bool blocks = view.profile != null && view.profile.Blocks(occupant);
                    text.Append($"\n  {occupant.kind} '{occupant.label}' {occupant.source}, h {occupant.height:0.0} m, r {occupant.Radius:0.00} m" +
                        (blocks ? " — blocks" : occupant.blocks && occupant.height <= (view.profile?.maxStep ?? 0) ? " — stepped over" : " — passable"));
                }
            }
            float reach = view.profile != null ? view.profile.Clearance : grid.CellSize;
            var actors = new List<INaviActor>();
            if (grid.Objects != null && grid.Objects.GetActorsInRadius(center, reach, actors) > 0)
            {
                text.Append($"\nMoving actors ({actors.Count}):");
                foreach (var actor in actors)
                {
                    if (!grid.Objects.TryGetActorOccupant(actor, out var occupant))
                        continue;
                    bool blocks = view.profile != null && view.profile.Blocks(occupant);
                    text.Append($"\n  {occupant.kind} '{occupant.label}', h {occupant.height:0.0} m, r {occupant.Radius:0.00} m" +
                        (blocks ? " — blocks" : " — passable"));
                }
            }
            return text.ToString();
        }

        private static string DirectionName(int direction) => new[] { "E", "N", "W", "S", "NE", "NW", "SW", "SE" }[direction];

        /// <summary>
        /// Fills <paramref name="mesh"/> with one coloured quad per visible cell of <paramref name="cells"/>, following the
        /// walking surface and raised by <paramref name="lift"/>. Returns the number of quads.
        /// </summary>
        public static int BuildMesh(Mesh mesh, MapNavigationGrid grid, MapNavView view, MapNavDebugMode mode, RectInt cells,
            float lift, float opacity, List<int> scratch, float inset = 0.04f)
        {
            int xMin = Mathf.Max(0, cells.xMin), xMax = Mathf.Min(grid.Width, cells.xMax);
            int zMin = Mathf.Max(0, cells.yMin), zMax = Mathf.Min(grid.Depth, cells.yMax);
            int capacity = Mathf.Max(0, (xMax - xMin) * (zMax - zMin));
            var vertices = new List<Vector3>(capacity * 4);
            var colors = new List<Color32>(capacity * 4);
            var indices = new List<int>(capacity * 6);
            float size = grid.CellSize;
            float half = size * (0.5f - inset);
            for (int z = zMin; z < zMax; z++)
                for (int x = xMin; x < xMax; x++)
                {
                    Color color = CellColor(grid, view, x, z, mode, scratch);
                    color.a *= opacity;
                    if (color.a <= 0.003f)
                        continue;
                    Vector3 c = grid.CellCenter(x, z);
                    int start = vertices.Count;
                    vertices.Add(Corner(grid, c, -half, -half, lift));
                    vertices.Add(Corner(grid, c, -half, half, lift));
                    vertices.Add(Corner(grid, c, half, half, lift));
                    vertices.Add(Corner(grid, c, half, -half, lift));
                    Color32 packed = color;
                    colors.Add(packed); colors.Add(packed); colors.Add(packed); colors.Add(packed);
                    indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
                    indices.Add(start); indices.Add(start + 2); indices.Add(start + 3);
                }
            mesh.Clear();
            mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
            return vertices.Count / 4;
        }

        private static Vector3 Corner(MapNavigationGrid grid, Vector3 center, float dx, float dz, float lift)
        {
            var point = new Vector3(center.x + dx, 0, center.z + dz);
            point.y = grid.SampleHeight(point) + lift;
            return point;
        }
    }
}
