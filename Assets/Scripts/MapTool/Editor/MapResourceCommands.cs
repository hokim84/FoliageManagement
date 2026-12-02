using System;
using System.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    public static class MapResourceCommands
    {
        [CliCommand("map_apply_resource_theme", "Apply catalog surfaces, palette and foliage rules to an empty map. Preview first.", Effect = CommandEffect.Additive)]
        public static object ApplyTheme([CliArg("id", "Theme ID", Required = true)] string id)
        {
            var catalog = MapResourceLibrary.Load() ?? throw new ArgumentException("No resource catalog.");
            var theme = catalog.themes.FirstOrDefault(item => item.id == id) ?? throw new ArgumentException("Unknown theme.");
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var map = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<MapTerrainRoot>()).FirstOrDefault()
                ?? throw new InvalidOperationException("Open a map first.");
            if (map.PrefabPalette != null || map.GetComponent<MapFoliageLayer>() != null)
                throw new InvalidOperationException("Apply a generation theme to a fresh map.");
            if (theme.surfaceIds.Count == 0 || theme.surfaceIds.Count > 4)
                throw new ArgumentException("Choose one to four surface IDs.");
            var surfaces = theme.surfaceIds.Select(surface => Resolve(surface).asset as TerrainLayer
                ?? throw new ArgumentException("Missing Terrain Layer.")).ToArray();
            if (!string.IsNullOrEmpty(theme.mudSurfaceId) && !theme.surfaceIds.Contains(theme.mudSurfaceId))
                throw new ArgumentException("Mud surface must be one of the theme channels.");
            var records = catalog.resources.Where(record => record.asset is GameObject && record.kind != MapResourceKind.Unclassified &&
                (MapResourceLibrary.Contains(record.themes, theme.label) || record.tags.Any(tag => MapResourceLibrary.Contains(theme.preferredTags, tag))) &&
                !record.tags.Any(tag => MapResourceLibrary.Contains(theme.excludedTags, tag)) &&
                (theme.climates.Length == 0 || record.climates.Any(climate => MapResourceLibrary.Contains(theme.climates, climate)))).ToArray();
            if (records.Length == 0) throw new ArgumentException("No suitable prefab resources for this theme.");
            string folder = System.IO.Path.GetDirectoryName(scene.path).Replace('\\', '/');
            var palette = ScriptableObject.CreateInstance<MapPrefabPalette>();
            foreach (var record in records)
                palette.Add(new MapPrefabEntry { label = record.label, prefab = (GameObject)record.asset, tags = record.tags.ToArray(), settings = record.placement });
            AssetDatabase.CreateAsset(palette, AssetDatabase.GenerateUniqueAssetPath(folder + "/Theme Palette.asset"));
            Undo.RecordObject(map, "Apply resource theme");
            Undo.RecordObject(map.Terrain.terrainData, "Apply theme surfaces");
            map.SetPrefabPalette(palette);
            var data = map.Terrain.terrainData;
            data.terrainLayers = surfaces;
            var weights = new float[data.alphamapHeight, data.alphamapWidth, surfaces.Length];
            for (int z = 0; z < data.alphamapHeight; z++)
                for (int x = 0; x < data.alphamapWidth; x++) weights[z, x, 0] = 1;
            data.SetAlphamaps(0, 0, weights);
            foreach (var record in records.Where(record => (record.kind == MapResourceKind.Grass || record.kind == MapResourceKind.Tree) && !record.instancePlacement))
            {
                int channel = theme.surfaceIds.IndexOf(record.preferredSurfaceId);
                if (channel < 0) continue;
                MapFoliageAuthoring.AddRegion(map, new MapFoliageRegion
                {
                    label = record.label, prefab = (GameObject)record.asset, surface = surfaces[channel], density = record.density,
                    minimumSpacing = Mathf.Max(0.15f, record.placement.minimumSpacing), maximumSlope = record.placement.maximumSlope,
                    scaleRange = record.scaleRange,
                    // Trees become prefab objects (editable one by one, bakeable to terrain trees); grass stays instanced.
                    output = record.kind == MapResourceKind.Tree ? MapFoliageOutput.PrefabObjects : MapFoliageOutput.Instanced
                });
            }
            var tracks = map.Terrain.GetComponent<MapGroundSurface>();
            if (tracks != null && !string.IsNullOrEmpty(theme.mudSurfaceId))
            {
                Undo.RecordObject(tracks, "Set theme mud surface");
                var serialized = new SerializedObject(tracks);
                serialized.FindProperty("mudLayer").objectReferenceValue = surfaces[theme.surfaceIds.IndexOf(theme.mudSurfaceId)];
                serialized.ApplyModifiedProperties();
            }
            if (tracks != null)
                MapGround.RefreshDirectionalLayers(tracks, data);
            EditorUtility.SetDirty(map);
            EditorUtility.SetDirty(data);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
            return new { palette = AssetDatabase.GetAssetPath(palette), resources = records.Length, channels = theme.surfaceIds };
        }
        [CliCommand("map_search_resources", "Search the shared map resource catalog by name, category, theme, climate and tag.", Effect = CommandEffect.ReadOnly)]
        public static object Search(
            [CliArg("query", "Name or tag words")] string query = "",
            [CliArg("kind", "Tree, Grass, Prop, Building, Surface or Unclassified")] string kind = "",
            [CliArg("theme", "Theme label")] string theme = "",
            [CliArg("climate", "Climate label")] string climate = "",
            [CliArg("tag", "Required tag")] string tag = "") =>
            MapResourceLibrary.Search(MapResourceLibrary.Load(), query, kind, theme, climate, tag).Select(Describe).ToArray();

        public static object Describe(MapResourceRecord record) => new
        {
            record.id, record.label, kind = record.kind.ToString(), record.description, record.tags, record.themes, record.climates,
            path = AssetDatabase.GetAssetPath(record.asset), missing = record.asset == null,
            placement = DescribeSettings(record.placement), record.density,
            scaleRange = new { min = record.scaleRange.x, max = record.scaleRange.y },
            record.preferredSurfaceId, record.instancePlacement
        };

        // Unity vectors expose self-referencing properties (normalized), so they are written out field by field.
        private static object DescribeSettings(MapPrefabSettings settings) => new
        {
            footprint = new
            {
                x = settings.footprintXZ.x, z = settings.footprintXZ.y,
                width = settings.footprintXZ.width, depth = settings.footprintXZ.height
            },
            settings.maximumSlope, settings.minimumSpacing, settings.snapToTerrain, settings.blocksMovement,
            settings.foliageExclusion, settings.hasEntrance,
            entrance = new
            {
                x = settings.entranceLocalPosition.x, y = settings.entranceLocalPosition.y,
                z = settings.entranceLocalPosition.z, yaw = settings.entranceLocalYaw
            }
        };

        [CliCommand("map_scan_resources", "Preview unregistered prefabs and Terrain Layers in an Assets folder.", Effect = CommandEffect.ReadOnly)]
        public static object Scan([CliArg("folder", "Assets folder", Required = true)] string folder) => MapResourceLibrary.Scan(folder).Select(Describe).ToArray();

        [CliCommand("map_register_resource", "Register an inspected prefab or Terrain Layer.", Effect = CommandEffect.Additive)]
        public static object Register(
            [CliArg("path", "Project asset path", Required = true)] string path,
            [CliArg("kind", "Resource category", Required = true)] string kind,
            [CliArg("tags", "Comma separated tags")] string tags = "",
            [CliArg("themes", "Comma separated themes")] string themes = "",
            [CliArg("climates", "Comma separated climates")] string climates = "")
        {
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            if (!(asset is TerrainLayer) && !(asset is GameObject prefab && PrefabUtility.IsPartOfPrefabAsset(prefab)))
                throw new ArgumentException("Expected a prefab asset or Terrain Layer.");
            var record = new MapResourceRecord
            {
                id = AssetDatabase.AssetPathToGUID(path), asset = asset, label = asset.name,
                kind = asset is TerrainLayer ? MapResourceKind.Surface : (MapResourceKind)Enum.Parse(typeof(MapResourceKind), kind, true),
                tags = MapResourceLibrary.Terms(tags), themes = MapResourceLibrary.Terms(themes), climates = MapResourceLibrary.Terms(climates)
            };
            MapResourceLibrary.Register(new[] { record });
            return Describe(MapResourceLibrary.Load().resources.Single(item => item.id == record.id));
        }

        [CliCommand("map_inspect_resource", "Inspect resource settings by stable catalog ID.", Effect = CommandEffect.ReadOnly)]
        public static object Inspect([CliArg("id", "Resource ID", Required = true)] string id) => Describe(Resolve(id));

        public static MapResourceRecord Resolve(string id) => MapResourceLibrary.Load()?.resources.FirstOrDefault(record => record.id == id)
            ?? throw new ArgumentException("Unknown catalog resource ID.");

        [CliCommand("map_edit_resource", "Replace tags, themes and climates on a registered resource.", Effect = CommandEffect.Idempotent)]
        public static object Edit([CliArg("id", "Resource ID", Required = true)] string id,
            [CliArg("tags", "Comma separated tags")] string tags = "",
            [CliArg("themes", "Comma separated themes")] string themes = "",
            [CliArg("climates", "Comma separated climates")] string climates = "")
        {
            var record = Resolve(id);
            var catalog = MapResourceLibrary.Load();
            Undo.RecordObject(catalog, "Edit resource metadata");
            record.tags = MapResourceLibrary.Terms(tags);
            record.themes = MapResourceLibrary.Terms(themes);
            record.climates = MapResourceLibrary.Terms(climates);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return Describe(record);
        }

        [CliCommand("map_resource_themes", "List map generation resource themes.", Effect = CommandEffect.ReadOnly)]
        public static object Themes() => MapResourceLibrary.Load()?.themes.ToArray() ?? Array.Empty<MapResourceTheme>();

        [CliCommand("map_preview_resource_theme", "Resolve suitable resources and ordered terrain channels for a theme.", Effect = CommandEffect.ReadOnly)]
        public static object PreviewTheme([CliArg("id", "Theme ID", Required = true)] string id)
        {
            var catalog = MapResourceLibrary.Load() ?? throw new ArgumentException("No resource catalog.");
            var theme = catalog.themes.FirstOrDefault(item => item.id == id) ?? throw new ArgumentException("Unknown theme.");
            var candidates = catalog.resources.Where(record => record.asset != null && record.kind != MapResourceKind.Unclassified &&
                !record.tags.Any(tag => MapResourceLibrary.Contains(theme.excludedTags, tag)) &&
                (MapResourceLibrary.Contains(record.themes, theme.label) || record.tags.Any(tag => MapResourceLibrary.Contains(theme.preferredTags, tag))) &&
                (theme.climates.Length == 0 || record.climates.Any(climate => MapResourceLibrary.Contains(theme.climates, climate))))
                .OrderByDescending(record => record.tags.Count(tag => MapResourceLibrary.Contains(theme.preferredTags, tag))).ThenBy(record => record.id).ToArray();
            var errors = theme.surfaceIds.Count == 0 || theme.surfaceIds.Count > 4 ? new[] { "Choose one to four surface channels." } :
                theme.surfaceIds.Where(surface => !catalog.resources.Any(record => record.id == surface && record.asset is TerrainLayer)).Select(surface => "Missing Terrain Layer " + surface).ToArray();
            return new { theme, resources = candidates.Select(Describe).ToArray(), errors };
        }

        [CliCommand("map_edit_resource_theme", "Create or edit a generation theme. Surface IDs are ordered R,G,B,A.", Effect = CommandEffect.Idempotent)]
        public static object EditTheme(
            [CliArg("name", "Theme label", Required = true)] string name,
            [CliArg("surfaces", "Comma separated surface IDs", Required = true)] string surfaces,
            [CliArg("preferred_tags", "Preferred tags")] string preferredTags = "",
            [CliArg("excluded_tags", "Excluded tags")] string excludedTags = "",
            [CliArg("climates", "Climate labels")] string climates = "",
            [CliArg("mud", "Mud surface ID")] string mud = "")
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Enter a theme name.");
            var ids = MapResourceLibrary.Terms(surfaces);
            if (ids.Length == 0 || ids.Length > 4 || ids.Any(id => !(Resolve(id).asset is TerrainLayer)))
                throw new ArgumentException("Choose one to four registered Terrain Layers.");
            if (!string.IsNullOrEmpty(mud) && !ids.Contains(mud)) throw new ArgumentException("Mud must be a selected channel.");
            var catalog = MapResourceLibrary.Load(true);
            Undo.RecordObject(catalog, "Edit generation theme");
            var theme = catalog.themes.FirstOrDefault(item => item.label == name);
            if (theme == null) { theme = new MapResourceTheme { label = name }; catalog.themes.Add(theme); }
            theme.surfaceIds = ids.ToList();
            theme.mudSurfaceId = mud;
            theme.preferredTags = MapResourceLibrary.Terms(preferredTags);
            theme.excludedTags = MapResourceLibrary.Terms(excludedTags);
            theme.climates = MapResourceLibrary.Terms(climates);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return theme;
        }
    }
}

