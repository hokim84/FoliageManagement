using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PWTA.MapTool
{
    public static partial class MapPipelineCommands
    {
        [CliCommand("map_add_foliage_region", "Add a seeded foliage region for a prefab and a Terrain Layer.", Effect = CommandEffect.Additive)]
        public static object AddFoliageRegion(
            [CliArg("name", "Foliage region name", Required = true)] string name,
            [CliArg("prefab", "Project .prefab path or meadow_grass sample", Required = true)] string prefab,
            [CliArg("surface", "Terrain Layer index", Required = true)] int surface,
            [CliArg("x", "Normalized minimum X")] float x = 0,
            [CliArg("z", "Normalized minimum Z")] float z = 0,
            [CliArg("width", "Normalized width")] float width = 1,
            [CliArg("depth", "Normalized depth")] float depth = 1,
            [CliArg("seed", "Placement seed")] int seed = 397,
            [CliArg("density", "Probability multiplier from 0 to 1")] float density = 0.65f,
            [CliArg("spacing", "Minimum spacing in meters")] float spacing = 0.65f,
            [CliArg("maximum_slope", "Maximum terrain slope in degrees")] float maximumSlope = 35,
            [CliArg("clustering", "0 = even spread, 1 = dense clumps with clearings between")] float clustering = 0.5f,
            [CliArg("cluster_scale", "Typical clump size in meters (at least 1)")] float clusterScale = 14,
            [CliArg("edge_falloff", "Meters over which density fades at region edges inside the terrain")] float edgeFalloff = 3,
            [CliArg("scale_min", "Smallest instance scale")] float scaleMin = 0.75f,
            [CliArg("scale_max", "Largest instance scale; clumps grow toward it")] float scaleMax = 1.3f,
            [CliArg("output", "instanced = layer instances (grass, cheap); objects = prefab objects under the Foliage Trees root (trees, editable one by one)")] string output = "instanced",
            [CliArg("object_clearance", "Meters around each prefab object kept free of other generated foliage")] float objectClearance = 0.8f)
        {
            var map = Active(out var data);
            var bounds = NormalizedRect(x, z, width, depth);
            var layer = Surface(data, surface);
            var outputMode = ParseFoliageOutput(output);
            var asset = FoliagePrefab(prefab);
            var rule = new MapFoliageRegion
            {
                label = name, prefab = asset, normalizedBounds = bounds, surface = layer,
                seed = seed, density = density, minimumSpacing = spacing, maximumSlope = maximumSlope,
                clustering = clustering, clusterScale = clusterScale, edgeFalloff = edgeFalloff,
                scaleRange = new Vector2(scaleMin, scaleMax), output = outputMode, objectClearance = objectClearance
            };
            MapFoliageAuthoring.AddRegion(map, rule);
            string terrainTreeProblem = outputMode == MapFoliageOutput.PrefabObjects ? MapFoliageAuthoring.TerrainTreeProblem(asset) : null;
            return new
            {
                mapId = map.MapId, id = rule.Id, name, bounds = Bounds(bounds), output = outputMode.ToString(),
                warning = terrainTreeProblem != null ? $"These objects cannot be baked into terrain trees later: {terrainTreeProblem}" : null
            };
        }

        private static MapFoliageOutput ParseFoliageOutput(string value)
        {
            switch ((value ?? "instanced").Trim().ToLowerInvariant())
            {
                case "instanced": return MapFoliageOutput.Instanced;
                case "objects": return MapFoliageOutput.PrefabObjects;
                default: throw new ArgumentException("Output must be 'instanced' or 'objects'.");
            }
        }

        [CliCommand("map_bake_foliage", "Preview or regenerate a foliage region by ID.", Effect = CommandEffect.Destructive)]
        public static object BakeFoliage(
            [CliArg("id", "Foliage region ID", Required = true)] string id,
            [CliArg("preview", "Count candidates without changing baked instances")] bool preview = false)
        {
            var map = Active(out _);
            var layer = map.GetComponent<MapFoliageLayer>();
            var rule = layer?.regions.Find(region => region != null && region.Id == id);
            if (rule == null)
                throw new ArgumentException("Unknown foliage region ID in the active map.");
            int count = preview ? MapFoliageAuthoring.Preview(map, layer, rule).Count
                : MapFoliageAuthoring.Generate(map, layer, rule);
            return new { mapId = map.MapId, id, count, preview, needsTerrainTreeBake = !preview && NeedsTerrainTreeBake(layer, rule.output) };
        }

        [CliCommand("map_plant_foliage", "Plant a manual instance at the terrain surface; region bakes preserve it.", Effect = CommandEffect.Additive)]
        public static object PlantFoliage(
            [CliArg("prefab", "Project .prefab path or meadow_grass sample", Required = true)] string prefab,
            [CliArg("x", "World X in meters", Required = true)] float x,
            [CliArg("z", "World Z in meters", Required = true)] float z,
            [CliArg("yaw", "World yaw in degrees")] float yaw = 0,
            [CliArg("scale", "Uniform instance scale")] float scale = 1)
        {
            var map = Active(out var data);
            var origin = map.Terrain.GetPosition();
            float u = (x - origin.x) / data.size.x, v = (z - origin.z) / data.size.z;
            if (!(u >= 0 && u <= 1 && v >= 0 && v <= 1) ||
                data.IsHole(Index(u, data.holesResolution), Index(v, data.holesResolution)) ||
                !(scale > 0 && float.IsFinite(scale) && float.IsFinite(yaw)))
                throw new ArgumentException("Choose a solid terrain position, finite rotation and positive scale.");
            var position = new Vector3(x, origin.y + data.GetInterpolatedHeight(u, v), z);
            var asset = FoliagePrefab(prefab);
            MapFoliageAuthoring.AddManual(map, new[] { new MapFoliageInstance { prefab = asset, position = position, yaw = yaw, scale = scale } });
            return new { mapId = map.MapId, position = Point(position), needsTerrainTreeBake = NeedsTerrainTreeBake(map.GetComponent<MapFoliageLayer>(), MapFoliageOutput.Instanced) };
        }

        [CliCommand("map_exclude_foliage", "Preserve a world XZ rectangle free of generated foliage.", Effect = CommandEffect.Destructive)]
        public static object ExcludeFoliage(
            [CliArg("x", "Minimum world X", Required = true)] float x,
            [CliArg("z", "Minimum world Z", Required = true)] float z,
            [CliArg("width", "Width in meters", Required = true)] float width,
            [CliArg("depth", "Depth in meters", Required = true)] float depth)
        {
            var map = Active(out _);
            var bounds = new Rect(x, z, width, depth);
            MapFoliageAuthoring.Exclude(map, bounds);
            return new { mapId = map.MapId, bounds = Bounds(bounds) };
        }

        [CliCommand("map_bake_terrain_trees", "Bake layer foliage and/or tree objects into terrain trees. Repeating replaces the previous bake; hand-painted trees are untouched. Options left out keep the Foliage Trees root's settings.", Effect = CommandEffect.Destructive)]
        public static object BakeTerrainTrees(
            [CliArg("include_foliage", "true or false: bake the Foliage Layer instances (grass and ground cover); default true")] string includeFoliage = null,
            [CliArg("include_trees", "true or false: also bake the prefab tree objects under the Foliage Trees root (they stop being editable one by one); default false")] string includeTrees = null,
            [CliArg("hide_sources", "true or false: deactivate baked tree objects so they are not drawn twice; default true")] string hideSources = null,
            [CliArg("bend_factor", "Bend Factor for terrain tree prototypes this bake adds (0 to 1; negative keeps)")] float bendFactor = -1,
            [CliArg("preview", "Dry run: report what would be baked without changing the map")] bool preview = false)
        {
            var map = Active(out _);
            if (bendFactor > 1)
                throw new ArgumentException("Bend factor must be between 0 and 1.");
            var root = MapFoliageAuthoring.GetOrCreateTreeRoot(map);
            Undo.RecordObject(root, "Set terrain bake options");
            if (!string.IsNullOrWhiteSpace(includeFoliage)) root.includeLayerFoliage = bool.Parse(includeFoliage.Trim());
            if (!string.IsNullOrWhiteSpace(includeTrees)) root.includePrefabTrees = bool.Parse(includeTrees.Trim());
            if (!string.IsNullOrWhiteSpace(hideSources)) root.hideSourcesAfterBake = bool.Parse(hideSources.Trim());
            if (bendFactor >= 0) root.bendFactor = bendFactor;
            return DescribeBake(map, MapFoliageTerrainBake.Bake(root, preview), preview);
        }

        /// <summary>
        /// True when layer foliage just changed while the layer is baked into terrain trees: the renderer does not draw a
        /// baked layer, so the change stays invisible until map_bake_terrain_trees runs again.
        /// </summary>
        private static bool NeedsTerrainTreeBake(MapFoliageLayer layer, MapFoliageOutput output) =>
            layer != null && layer.TerrainBaked && output == MapFoliageOutput.Instanced;

        [CliCommand("map_unbake_terrain_trees", "Remove the terrain trees a bake added and restore the layer foliage and tree objects.", Effect = CommandEffect.Destructive)]
        public static object UnbakeTerrainTrees()
        {
            var map = Active(out _);
            var root = MapFoliageAuthoring.FindTreeRoot(map) ??
                throw new InvalidOperationException("This map has no Foliage Trees root, so nothing was baked into terrain trees.");
            return DescribeBake(map, MapFoliageTerrainBake.Unbake(root), false);
        }

        [CliCommand("map_import_terrain_trees", "Turn terrain trees of the given prototype indices into prefab objects under the Foliage Trees root (same positions).", Effect = CommandEffect.Destructive)]
        public static object ImportTerrainTrees(
            [CliArg("prototypes", "Comma-separated terrain tree prototype indices", Required = true)] string prototypes,
            [CliArg("clearance", "Meters around each imported object kept free of generated foliage")] float clearance = 0.8f)
        {
            var map = Active(out var data);
            var indices = new List<int>();
            foreach (var part in (prototypes ?? "").Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(part, out int index))
                    indices.Add(index);
                else
                    throw new ArgumentException($"'{part}' is not a prototype index.");
            if (!(clearance >= 0 && float.IsFinite(clearance)))
                throw new ArgumentException("The clearance must be zero or more meters.");
            var root = MapFoliageAuthoring.GetOrCreateTreeRoot(map);
            int count = MapFoliageTerrainBake.ImportTerrainTrees(root, indices, clearance);
            return new { mapId = map.MapId, imported = count, terrainTrees = data.treeInstanceCount };
        }

        private static object DescribeBake(MapTerrainRoot map, MapFoliageBakeReport report, bool preview) => new
        {
            mapId = map.MapId, preview, report.kind, report.bakedLayerInstances, report.bakedObjects, report.removedPrevious,
            report.totalTerrainTrees, report.outsideTerrain, report.snappedOverTenCm, report.maxSnapMeters,
            skipped = report.skipped.Select(note => new { note.label, note.count }).ToArray(), report.warnings
        };

        [CliCommand("map_set_route_landmarks", "Set the entrance and plaza used by connectivity checks.", Effect = CommandEffect.Idempotent)]
        public static object SetRouteLandmarks(
            [CliArg("entrance_x", "Entrance world X", Required = true)] float entranceX,
            [CliArg("entrance_z", "Entrance world Z", Required = true)] float entranceZ,
            [CliArg("plaza_x", "Plaza world X", Required = true)] float plazaX,
            [CliArg("plaza_z", "Plaza world Z", Required = true)] float plazaZ)
        {
            var map = Active(out var data);
            var origin = map.Terrain.GetPosition();
            if (!Unit((entranceX - origin.x) / data.size.x) || !Unit((entranceZ - origin.z) / data.size.z) ||
                !Unit((plazaX - origin.x) / data.size.x) || !Unit((plazaZ - origin.z) / data.size.z))
                throw new ArgumentException("The entrance and plaza must be inside the map.");
            var navigation = MapNavigationAuthoring.GetOrCreate(map);
            Undo.RecordObject(navigation, "Set route landmarks");
            navigation.entranceXZ = new Vector2(entranceX, entranceZ);
            navigation.plazaXZ = new Vector2(plazaX, plazaZ);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return new { mapId = map.MapId, entrance = PointXZ(navigation.entranceXZ), plaza = PointXZ(navigation.plazaXZ) };
        }

        [CliCommand("map_configure_navigation", "Set the grid cell size and one navigation profile's settings. Arguments left out keep their current values; an unknown profile name is created from the Character defaults.", Effect = CommandEffect.Idempotent)]
        public static object ConfigureNavigation(
            [CliArg("profile", "Profile to configure (default: the first profile)")] string profile = null,
            [CliArg("cell_size", "Grid cell size in meters, at least 0.1 (needs a rebake)")] float cell = -1,
            [CliArg("radius", "Mover radius in meters")] float radius = -1,
            [CliArg("max_slope", "Maximum slope in degrees")] float slope = -1,
            [CliArg("max_step", "Maximum step in meters; objects no taller than this are stepped over")] float step = -1,
            [CliArg("clearance_margin", "Distance kept from obstacles beyond the radius, meters")] float clearanceMargin = -1,
            [CliArg("blocked_by", "Comma-separated occupant kinds that block: tree, rock, bush, building, prop, manual, all, none")] string blockedBy = null,
            [CliArg("surface_costs", "Comma-separated surface=cost pairs, e.g. road=0.6,shallowwater=0 (0 = cannot enter)")] string surfaceCosts = null,
            [CliArg("cover_cost", "Extra cost at full ground cover")] float coverCost = -1,
            [CliArg("diagonal", "true or false to allow diagonal steps")] string diagonal = null)
        {
            var map = Active(out _);
            var navigation = MapNavigationAuthoring.GetOrCreate(map);
            Undo.RecordObject(navigation, "Configure map navigation");
            bool cellChanged = cell >= 0 && !Mathf.Approximately(cell, navigation.cellSize);
            if (cell >= 0)
            {
                MapNavigationAuthoring.ValidateCellSize(cell);
                navigation.cellSize = cell;
            }
            var target = navigation.FindProfile(profile);
            if (target == null)
            {
                target = MapNavProfile.Character();
                target.name = profile.Trim();
                navigation.profiles.Add(target);
            }
            if (radius >= 0) target.radius = radius;
            if (slope >= 0) target.maxSlope = slope;
            if (step >= 0) target.maxStep = step;
            if (clearanceMargin >= 0) target.clearanceMargin = clearanceMargin;
            if (!string.IsNullOrWhiteSpace(blockedBy)) target.blockedBy = ParseKinds(blockedBy);
            if (!string.IsNullOrWhiteSpace(surfaceCosts)) ApplySurfaceCosts(target, surfaceCosts);
            if (coverCost >= 0) target.coverCost = coverCost;
            if (!string.IsNullOrWhiteSpace(diagonal)) target.diagonal = bool.Parse(diagonal.Trim());
            MapNavigationAuthoring.ValidateProfiles(navigation.profiles);
            navigation.Grid?.ClearViews();
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return new
            {
                mapId = map.MapId, navigation.cellSize, profile = DescribeProfile(target),
                // Views are rebuilt from the bake on demand; only a new cell size or objects the bake left out need a rebake.
                needsNavigationBake = navigation.Grid == null || cellChanged || !navigation.Grid.Represents(target),
                safeClearanceMargin = Mathf.Round(target.SafeClearanceMargin(navigation.cellSize) * 1000) / 1000,
                warnings = MapNavigationAuthoring.ClearanceWarnings(new[] { target }, navigation.cellSize)
            };
        }

        [CliCommand("map_set_navigation_surface", "Say which navigation surface a Terrain Layer is (ground, road, mud, rock, sand, shallowwater, deepwater).", Effect = CommandEffect.Idempotent)]
        public static object SetNavigationSurface(
            [CliArg("layer", "Terrain Layer index", Required = true)] int layer,
            [CliArg("surface", "ground, road, mud, rock, sand, shallowwater or deepwater", Required = true)] string surface)
        {
            var map = Active(out var data);
            var terrainLayer = Surface(data, layer);
            var value = ParseSurface(surface);
            var navigation = MapNavigationAuthoring.GetOrCreate(map);
            Undo.RecordObject(navigation, "Set navigation surface");
            navigation.surfaceRules.RemoveAll(rule => rule == null || rule.layer == terrainLayer);
            navigation.surfaceRules.Add(new MapNavSurfaceRule { layer = terrainLayer, surface = value });
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            return new { mapId = map.MapId, layer, layerName = terrainLayer.name, surface = value.ToString(), needsNavigationBake = true };
        }

        [CliCommand("map_set_nav_footprint", "Give a prefab asset a navigation footprint: fit one to its colliders/mesh, set shapes, mark it passable or ground cover, or remove it. Applies to every map on the next bake.", Effect = CommandEffect.Idempotent)]
        public static object SetNavFootprint(
            [CliArg("prefab", "Project .prefab path or resource ID", Required = true)] string prefab,
            [CliArg("mode", "fit, shapes, passable, cover or remove")] string mode = "fit",
            [CliArg("shapes", "For mode=shapes: box:cx,cz,width,depth,yaw,height; circle:cx,cz,radius,height (prefab-local meters)")] string shapes = null,
            [CliArg("kind", "tree, rock, bush, building or prop (empty guesses)")] string kind = null,
            [CliArg("from_height", "For mode=fit: ignore everything below this height above the pivot (negative keeps; default 0.25)")] float fromHeight = -1)
        {
            var asset = FoliagePrefab(prefab);
            string value = (mode ?? "fit").Trim().ToLowerInvariant();
            if (value != "fit" && value != "shapes" && value != "passable" && value != "cover" && value != "remove")
                throw new ArgumentException("Mode must be fit, shapes, passable, cover or remove.");
            var parsedShapes = value == "shapes" ? MapNavFootprintAuthoring.ParseShapes(shapes) : null;
            MapNavKind? parsedKind = null;
            if (!string.IsNullOrWhiteSpace(kind))
            {
                var k = ParseKinds(kind);
                if (k == MapNavKind.None || ((int)k & ((int)k - 1)) != 0)
                    throw new ArgumentException("Give exactly one kind: tree, rock, bush, building or prop.");
                parsedKind = k;
            }
            object result = null;
            MapNavFootprintAuthoring.EditPrefab(asset, footprint =>
            {
                if (value == "remove")
                    return false;
                if (parsedKind.HasValue)
                    footprint.kind = parsedKind.Value;
                if (fromHeight >= 0)
                    footprint.fitFromHeight = fromHeight;
                switch (value)
                {
                    case "fit": MapNavFootprintAuthoring.Fit(footprint); break;
                    case "shapes": footprint.mode = MapNavFootprintMode.Shapes; footprint.shapes = parsedShapes; break;
                    case "passable": footprint.mode = MapNavFootprintMode.Passable; break;
                    case "cover": footprint.mode = MapNavFootprintMode.GroundCover; break;
                }
                result = new
                {
                    mode = footprint.mode.ToString(), kind = footprint.kind.ToString(), footprint.fitFromHeight,
                    shapes = footprint.shapes.Select(shape => new
                    {
                        shape = shape.shape.ToString(), center = PointXZ(shape.center),
                        size = new { width = Mathf.Round(shape.size.x * 100) / 100, depth = Mathf.Round(shape.size.y * 100) / 100 },
                        yaw = Mathf.Round(shape.yaw * 10) / 10, height = Mathf.Round(shape.height * 100) / 100,
                        areaSquareMeters = Mathf.Round(MapNavFootprintAuthoring.AreaMeters(footprint, shape) * 100) / 100
                    }).ToArray()
                };
                return true;
            });
            return new { prefab = AssetDatabase.GetAssetPath(asset), footprint = result ?? "removed", needsNavigationBake = true };
        }

        [CliCommand("map_navigation_query", "What is at a world point on the baked grid: surface, slope, ground cover, occupants and whether each profile can stand there.", Effect = CommandEffect.ReadOnly)]
        public static object NavigationQuery(
            [CliArg("x", "World X", Required = true)] float x,
            [CliArg("z", "World Z", Required = true)] float z,
            [CliArg("radius", "Also list occupants within this many meters")] float radius = 2)
        {
            var map = Active(out _);
            var navigation = BakedNavigation(map);
            var grid = navigation.Grid;
            if (grid.NeedsRebake)
                throw new InvalidOperationException("This navigation grid was baked by an older Map Tool. Run map_bake_navigation again.");
            var point = new Vector3(x, 0, z);
            if (!grid.TryGetCell(point, out int cx, out int cz))
                throw new ArgumentException("The point is outside the navigation grid.");
            var objects = RequireObjects(grid);
            var root = map.GetComponent<MapObjectRoot>();
            var inCell = new List<int>();
            grid.GetPartsAt(point, inCell);
            var near = new List<int>();
            objects.QueryRadius(point, Mathf.Max(0, radius), near);
            var profiles = navigation.profiles;
            // One outline part of an object standing in the cell.
            object DescribePart(int partIndex)
            {
                var occupant = objects.GetPart(partIndex);
                int id = objects.ObjectOfPart(partIndex);
                return new
                {
                    id, part = partIndex, kind = occupant.kind.ToString(), occupant.label, source = occupant.source.ToString(), occupant.sourceKey,
                    occupant.resourceId, shape = occupant.shape.ToString(), center = PointXZ(occupant.center),
                    radius = Mathf.Round(occupant.Radius * 100) / 100, height = Mathf.Round(occupant.height * 100) / 100,
                    distance = Mathf.Round(occupant.Distance(new Vector2(x, z)) * 100) / 100,
                    blocks = profiles.Where(profile => profile != null && profile.Blocks(occupant)).Select(profile => profile.name).ToArray()
                };
            }
            return new
            {
                mapId = map.MapId, cell = new { x = cx, z = cz }, height = grid.SampleHeight(point),
                surface = grid.SurfaceAt(point).ToString(), slope = grid.SlopeAt(point), coverPerSquareMeter = grid.CoverAt(point),
                profiles = profiles.Where(profile => profile != null).Select(profile => new
                {
                    profile.name, open = grid.IsWalkable(profile, point), reason = grid.BlockAt(profile, point).ToString(),
                    area = grid.AreaAt(profile, point), areaSize = grid.AreaSize(profile, grid.AreaAt(profile, point))
                }).ToArray(),
                occupantsInCell = inCell.Select(DescribePart).ToArray(),
                occupantsNearby = near.Take(20).Select(id => DescribeObject(objects, root, id, new Vector2(x, z), profiles)).ToArray(),
                totalOccupants = objects.Count
            };
        }

        private static MapObjectIndex RequireObjects(MapNavigationGrid grid) =>
            grid.Objects != null ? grid.Objects : throw new InvalidOperationException("This map has no object index yet. Run map_bake_navigation.");

        /// <summary>An object of the index for command output: what it is, where, its state, scene link and which profiles it stops.</summary>
        private static object DescribeObject(MapObjectIndex objects, MapObjectRoot root, int id, Vector2 from, IEnumerable<MapNavProfile> profiles)
        {
            var record = objects.Get(id);
            var parts = new List<MapNavOccupant>();
            objects.GetParts(id, parts);
            int sourceIndex = -1;
            UnityEngine.Object scene = null;
            if (root != null)
                scene = root.Resolve(id, out sourceIndex);
            return new
            {
                id, kind = record.kind.ToString(), record.label, source = record.source.ToString(), record.sourceKey, record.resourceId,
                position = new { x = Mathf.Round(record.position.x * 100) / 100, y = Mathf.Round(record.position.y * 100) / 100, z = Mathf.Round(record.position.z * 100) / 100 },
                yaw = Mathf.Round(record.yaw * 10) / 10, distance = Mathf.Round(objects.Distance(id, from) * 100) / 100,
                active = objects.IsActive(id), parts = parts.Count,
                height = parts.Count > 0 ? Mathf.Round(parts.Max(part => part.height) * 100) / 100 : 0,
                entrance = record.hasEntrance ? new { x = Mathf.Round(record.entrancePosition.x * 100) / 100, z = Mathf.Round(record.entrancePosition.z * 100) / 100 } : null,
                sceneObject = scene != null ? scene.name : null, sourceIndex = sourceIndex >= 0 ? sourceIndex : (int?)null,
                blocks = profiles.Where(profile => profile != null && parts.Any(part => profile.Blocks(part))).Select(profile => profile.name).ToArray()
            };
        }

        [CliCommand("map_object_query", "Find map objects as data (placements, tree objects, terrain trees, layer foliage, manual blocks, moving actors): near a point, by source key, or by id.", Effect = CommandEffect.ReadOnly)]
        public static object ObjectQuery(
            [CliArg("x", "World X of the search centre")] float x = float.NaN,
            [CliArg("z", "World Z of the search centre")] float z = float.NaN,
            [CliArg("radius", "Meters around the point")] float radius = 5,
            [CliArg("kinds", "tree, rock, bush, building, prop, manual (comma separated; default all)")] string kinds = null,
            [CliArg("source_key", "Placement ID, tree:<index>, layer:<index>... instead of a point")] string sourceKey = null,
            [CliArg("id", "Object id instead of a point")] int id = -1,
            [CliArg("limit", "Most objects to list")] int limit = 50)
        {
            var map = Active(out _);
            var navigation = BakedNavigation(map);
            var objects = RequireObjects(navigation.Grid);
            var root = map.GetComponent<MapObjectRoot>();
            var filter = string.IsNullOrWhiteSpace(kinds) ? MapNavKind.All : ParseKinds(kinds);
            var ids = new List<int>();
            var from = new Vector2(float.IsNaN(x) ? 0 : x, float.IsNaN(z) ? 0 : z);
            if (id >= 0)
            {
                if (!objects.IsValid(id))
                    throw new ArgumentException($"No object {id}. Ids go up to {objects.Count - 1} (moving actors above).");
                ids.Add(id);
            }
            else if (!string.IsNullOrWhiteSpace(sourceKey))
            {
                int found = objects.FindBySourceKey(sourceKey.Trim());
                if (found < 0)
                    throw new ArgumentException($"No object with source key '{sourceKey}'.");
                ids.Add(found);
            }
            else
            {
                if (float.IsNaN(x) || float.IsNaN(z))
                    throw new ArgumentException("Give x and z, a source_key or an id.");
                objects.QueryRadius(new Vector3(x, 0, z), Mathf.Max(0, radius), ids, filter);
            }
            return new
            {
                mapId = map.MapId, totalObjects = objects.Count, movingActors = objects.ActorCount, found = ids.Count,
                objects = ids.Take(Mathf.Max(1, limit)).Select(found => DescribeObject(objects, root, found, from, navigation.profiles)).ToArray()
            };
        }

        private static object DescribeProfile(MapNavProfile profile) => new
        {
            profile.name, profile.radius, profile.clearanceMargin, profile.maxSlope, profile.maxStep, blockedBy = profile.blockedBy.ToString(),
            surfaceCosts = Enumerable.Range(0, MapNavProfile.SurfaceCount)
                .ToDictionary(i => ((MapNavSurface)i).ToString(), i => profile.SurfaceCost((MapNavSurface)i)),
            profile.coverCost, profile.diagonal
        };

        private static MapNavKind ParseKinds(string value)
        {
            MapNavKind kinds = MapNavKind.None;
            foreach (var part in value.Split(new[] { ',', ' ', '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string word = part.Trim().ToLowerInvariant();
                if (word == "none") continue;
                if (word == "all") { kinds |= MapNavKind.All; continue; }
                if (!Enum.TryParse(word, true, out MapNavKind kind) || kind == MapNavKind.None || kind == MapNavKind.All)
                    throw new ArgumentException($"Unknown occupant kind '{part}'. Use tree, rock, bush, building, prop, manual, all or none.");
                kinds |= kind;
            }
            return kinds;
        }

        private static MapNavSurface ParseSurface(string value)
        {
            if (!Enum.TryParse((value ?? "").Replace("_", "").Replace(" ", ""), true, out MapNavSurface surface) ||
                !Enum.IsDefined(typeof(MapNavSurface), surface))
                throw new ArgumentException("Surface must be ground, road, mud, rock, sand, shallowwater or deepwater.");
            return surface;
        }

        private static void ApplySurfaceCosts(MapNavProfile profile, string pairs)
        {
            var costs = new float[MapNavProfile.SurfaceCount];
            for (int i = 0; i < costs.Length; i++)
                costs[i] = profile.SurfaceCost((MapNavSurface)i);
            foreach (var pair in pairs.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = pair.Split('=');
                if (parts.Length != 2 || !float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float cost) || !(cost >= 0 && float.IsFinite(cost)))
                    throw new ArgumentException($"'{pair}' is not surface=cost with a cost of 0 or more.");
                costs[(int)ParseSurface(parts[0].Trim())] = cost;
            }
            profile.surfaceCosts = costs;
        }

        [CliCommand("map_add_navigation_mask", "Add a manual world XZ block to use on the next navigation bake.", Effect = CommandEffect.Additive)]
        public static object AddNavigationMask(
            [CliArg("x", "Minimum world X", Required = true)] float x,
            [CliArg("z", "Minimum world Z", Required = true)] float z,
            [CliArg("width", "Width in meters", Required = true)] float width,
            [CliArg("depth", "Depth in meters", Required = true)] float depth)
        {
            var map = Active(out _);
            var bounds = new Rect(x, z, width, depth);
            MapNavigationAuthoring.AddManualBlock(map, bounds);
            return new { mapId = map.MapId, bounds = Bounds(bounds), needsNavigationBake = true };
        }

        [CliCommand("map_bake_navigation", "Bake the map's object index (prefabs, tree objects, terrain trees, layer foliage, manual masks) and the navigation grid (terrain, surfaces) that reads it.", Effect = CommandEffect.Destructive)]
        public static object BakeNavigation()
        {
            var map = Active(out _);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var grid = MapNavigationAuthoring.Bake(map, out var summary);
            float bakeMs = (float)clock.Elapsed.TotalMilliseconds;
            var kinds = new Dictionary<string, int>();
            var objects = grid.Objects;
            int blocking = 0;
            for (int i = 0; i < objects.Count; i++)
            {
                var record = objects.Get(i);
                if (record.partCount == 0)
                    continue;
                blocking++;
                string kind = record.kind.ToString();
                kinds[kind] = (kinds.TryGetValue(kind, out int n) ? n : 0) + 1;
            }
            var navigation = map.GetComponent<MapNavigation>();
            var profiles = navigation.profiles.Select(profile =>
            {
                var view = grid.GetLabelledView(profile);
                int open = view.reasons.Count(reason => reason == 0);
                int largest = 0;
                for (int area = 1; area <= view.AreaCount; area++)
                    largest = Mathf.Max(largest, grid.AreaSize(profile, area));
                return (object)new
                {
                    profile.name, profile.radius, openPercent = Mathf.Round(open * 1000f / view.reasons.Length) / 10,
                    viewBuildMs = Mathf.Round(view.buildMilliseconds), areas = view.AreaCount,
                    largestAreaPercent = Mathf.Round(largest * 1000f / Mathf.Max(1, open)) / 10, areasBaked = grid.AreasFromBake(profile)
                };
            }).ToArray();
            return new { mapId = map.MapId, grid.Width, grid.Depth, grid.CellSize, asset = AssetDatabase.GetAssetPath(grid),
                objectsAsset = AssetDatabase.GetAssetPath(objects), objects = objects.Count,
                occupants = blocking, occupantParts = objects.PartCount, occupantKinds = kinds,
                passableObjects = summary.passableObjects, footprintPrefabs = summary.footprintPrefabs, fittedPrefabs = summary.fittedPrefabs,
                profiles, warnings = summary.warnings, bakeMs = Mathf.Round(bakeMs) };
        }

        [CliCommand("map_find_route", "Query a world XZ route on the last baked grid.", Effect = CommandEffect.ReadOnly)]
        public static object FindRoute(
            [CliArg("start_x", "Start world X", Required = true)] float startX,
            [CliArg("start_z", "Start world Z", Required = true)] float startZ,
            [CliArg("end_x", "Destination world X", Required = true)] float endX,
            [CliArg("end_z", "Destination world Z", Required = true)] float endZ,
            [CliArg("include_points", "Return path points as well as connectivity and length")] bool includePoints = false,
            [CliArg("profile", "Navigation profile (Character, Vehicle...; default the first)")] string profile = null)
        {
            var navigation = BakedNavigation(Active(out _));
            var navProfile = navigation.GetProfile(profile);
            var route = MapNavigationAuthoring.CheckRoute(navigation.Grid, navProfile, new Vector3(startX, 0, startZ), new Vector3(endX, 0, endZ));
            var result = DescribeRoute(route, includePoints);
            result.warning = RebakeWarning(navigation, navProfile);
            return result;
        }

        [CliCommand("map_check_connections", "Check baked routes from the entrance to the plaza and each prefab entrance.", Effect = CommandEffect.ReadOnly)]
        public static object CheckConnections(
            [CliArg("include_points", "Include path points for each destination")] bool includePoints = false,
            [CliArg("profile", "Navigation profile (Character, Vehicle...; default the first)")] string profile = null)
        {
            var map = Active(out _);
            var navigation = BakedNavigation(map);
            var navProfile = navigation.GetProfile(profile);
            var routes = MapNavigationAuthoring.CheckConnections(map, navProfile).Select(route => DescribeRoute(route, includePoints)).ToList();
            return new
            {
                mapId = map.MapId, profile = navProfile.name, reachable = routes.Count(route => route.reachable), total = routes.Count, routes,
                warning = RebakeWarning(navigation, navProfile)
            };
        }

        private static GameObject FoliagePrefab(string path)
        {
            var resource = MapResourceLibrary.Load()?.resources.FirstOrDefault(record => record.id == path);
            if (resource != null) path = AssetDatabase.GetAssetPath(resource.asset);
            var prefab = path == "meadow_grass" ? MapFoliageSample.GetPrefab() : LoadAsset<GameObject>(path, ".prefab");
            MapFoliageAuthoring.ValidatePrefab(prefab);
            return prefab;
        }

        private static bool Unit(float value) => value >= 0 && value <= 1;

        private static MapNavigation BakedNavigation(MapTerrainRoot map)
        {
            var navigation = map.GetComponent<MapNavigation>();
            if (navigation == null || navigation.Grid == null)
                throw new InvalidOperationException("Bake navigation before checking connections.");
            return navigation;
        }

        private sealed class RouteResult
        {
            public string name, placementId, reason, startMask, destinationMask, warning;
            public object start, destination;
            public bool reachable;
            public int cells;
            public float meters;
            public object[] points;
        }

        private static RouteResult DescribeRoute(MapNavigationAuthoring.RouteCheck route, bool includePoints) => new RouteResult
        {
            name = route.name, placementId = route.placementId, start = Point(route.start), destination = Point(route.destination),
            reachable = route.reachable, reason = route.Reason, startMask = route.startBlock.ToString(),
            destinationMask = route.destinationBlock.ToString(), cells = route.path.Count,
            meters = route.reachable ? Mathf.Round(route.Meters * 100) / 100 : 0,
            points = includePoints ? route.path.Select(Point).ToArray() : null
        };

        private static string RebakeWarning(MapNavigation navigation, MapNavProfile profile) =>
            navigation.Grid.Represents(profile) ? null
                : $"Profile '{profile.name}' steps lower or is blocked by more kinds than when the grid was baked; objects it would stop at were left out. Run map_bake_navigation.";
    }
}
