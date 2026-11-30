using System;
using System.Linq;
using Unity.Pipeline.Commands;

namespace PWTA.MapTool
{
    public static partial class MapPipelineCommands
    {
        private const string ProfileHelp = "flat, crowned (paved, higher in the middle), rutted (dirt track with two wheel ruts), " +
            "curbed (street with raised curbs) or embankment (raised causeway with sloped sides)";

        [CliCommand("map_add_road",
            "Lay a road along a smooth spline through world XZ points. The road is its own mesh above the terrain " +
            "(textured with a Terrain Layer) with a cross-section profile; only the spline and settings are saved, so it stays " +
            "editable. Foliage is kept off it; bake navigation afterwards to walk on it. Edit the spline in the Scene view or " +
            "with map_edit_road.",
            Effect = CommandEffect.Additive)]
        public static object AddRoad(
            [CliArg("points", "World points 'x,z; x,z; ...' (at least two) the road passes through", Required = true)] string points,
            [CliArg("width", "Road surface width in meters, 1-30")] float width = 4,
            [CliArg("profile", ProfileHelp)] string profile = "crowned",
            [CliArg("surface", "Terrain Layer for the texture: layer index, .terrainlayer path or catalog ID; empty picks a road-like layer")] string surface = "",
            [CliArg("name", "Object name")] string name = "",
            [CliArg("closed", "Join the last point back to the first (a loop)")] bool closed = false,
            [CliArg("lift", "Height above the highest ground under the road in meters, 0-2")] float lift = 0.06f,
            [CliArg("shoulder", "Width of the sloped shoulders down into the ground in meters, 0.2-10")] float shoulder = 1.2f)
        {
            var map = Active(out _);
            var road = MapRoadAuthoring.Create(map, name, MapRoadAuthoring.ParsePoints(points), closed,
                MapRoadAuthoring.ParseProfile(profile), width, lift, shoulder, MapRoadAuthoring.ResolveSurface(map, surface));
            return new { mapId = map.MapId, road = MapRoadAuthoring.Describe(road), needsNavigationBake = true, needsFoliageBake = true };
        }

        [CliCommand("map_edit_road",
            "Change a road: its points, loop, profile, width, lift, shoulder or surface. Leave a value empty or -1 to keep it.",
            Effect = CommandEffect.Idempotent)]
        public static object EditRoad(
            [CliArg("id", "Road ID from map_inspect or map_add_road", Required = true)] string id,
            [CliArg("points", "New world points 'x,z; x,z; ...'")] string points = "",
            [CliArg("closed", "true or false; empty keeps")] string closed = "",
            [CliArg("profile", ProfileHelp)] string profile = "",
            [CliArg("width", "Road width in meters")] float width = -1,
            [CliArg("lift", "Height above the ground in meters")] float lift = -1,
            [CliArg("shoulder", "Shoulder width in meters")] float shoulder = -1,
            [CliArg("surface", "Terrain Layer: index, path or catalog ID")] string surface = "")
        {
            var map = Active(out _);
            var road = MapRoadAuthoring.Find(map, id);
            bool? loop = string.IsNullOrWhiteSpace(closed) ? (bool?)null
                : bool.TryParse(closed.Trim(), out bool value) ? value : throw new ArgumentException("closed must be true or false.");
            MapRoadAuthoring.Edit(map, road, string.IsNullOrWhiteSpace(points) ? null : MapRoadAuthoring.ParsePoints(points), loop,
                string.IsNullOrWhiteSpace(profile) ? (MapRoadProfile?)null : MapRoadAuthoring.ParseProfile(profile),
                width, lift, shoulder, MapRoadAuthoring.ResolveSurface(map, surface));
            return new { mapId = map.MapId, road = MapRoadAuthoring.Describe(road), needsNavigationBake = true, needsFoliageBake = true };
        }

        [CliCommand("map_remove_road", "Delete a road.", Effect = CommandEffect.Destructive)]
        public static object RemoveRoad([CliArg("id", "Road ID", Required = true)] string id)
        {
            var map = Active(out _);
            MapRoadAuthoring.Remove(map, MapRoadAuthoring.Find(map, id));
            return new { mapId = map.MapId, removed = id, roads = MapRoadAuthoring.Roads(map).Select(MapRoadAuthoring.Describe).ToArray() };
        }

        [CliCommand("map_rebuild_roads", "Rebuild every road mesh, for example after the terrain heights changed.", Effect = CommandEffect.Idempotent)]
        public static object RebuildRoads()
        {
            var map = Active(out _);
            return new { mapId = map.MapId, rebuilt = MapRoadAuthoring.RebuildAll(map) };
        }
    }
}
