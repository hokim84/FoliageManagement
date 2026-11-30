using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    public enum MapResourceKind { Unclassified, Tree, Grass, Prop, Building, Surface }

    [Serializable]
    public sealed class MapResourceRecord
    {
        public string id;
        public UnityEngine.Object asset;
        public string label;
        public string description;
        public MapResourceKind kind;
        public string[] tags = Array.Empty<string>();
        public string[] themes = Array.Empty<string>();
        public string[] climates = Array.Empty<string>();
        public MapPrefabSettings placement = MapPrefabSettings.Default;
        public float density = 0.65f;
        public Vector2 scaleRange = new Vector2(0.75f, 1.3f);
        public string preferredSurfaceId;
        public bool instancePlacement;
    }

    [Serializable]
    public sealed class MapResourceTheme
    {
        public string id = Guid.NewGuid().ToString("N");
        public string label = "New theme";
        public string[] climates = Array.Empty<string>();
        public string[] preferredTags = Array.Empty<string>();
        public string[] excludedTags = Array.Empty<string>();
        public List<string> surfaceIds = new List<string>();
        public string mudSurfaceId;
    }

    public sealed class MapResourceCatalog : ScriptableObject
    {
        public List<MapResourceRecord> resources = new List<MapResourceRecord>();
        public List<MapResourceTheme> themes = new List<MapResourceTheme>();
    }

    public static class MapResourceLibrary
    {
        public const string CatalogPath = "Assets/Map Resources/Map Resource Catalog.asset";

        public static MapResourceCatalog Load(bool create = false)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<MapResourceCatalog>(CatalogPath);
            if (catalog != null || !create) return catalog;
            if (!AssetDatabase.IsValidFolder("Assets/Map Resources"))
                AssetDatabase.CreateFolder("Assets", "Map Resources");
            catalog = ScriptableObject.CreateInstance<MapResourceCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
            return catalog;
        }

        public static string[] Terms(string text) => (text ?? "").Split(new[] { ',', '\n', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(value => value.Trim()).Where(value => value.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        public static IEnumerable<MapResourceRecord> Search(MapResourceCatalog catalog, string query = "", string kind = "", string theme = "", string climate = "", string tag = "")
        {
            if (catalog == null) return Enumerable.Empty<MapResourceRecord>();
            var words = (query ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return catalog.resources.Where(record =>
                (string.IsNullOrEmpty(kind) || record.kind.ToString().Equals(kind, StringComparison.OrdinalIgnoreCase)) &&
                (string.IsNullOrEmpty(theme) || Contains(record.themes, theme)) &&
                (string.IsNullOrEmpty(climate) || Contains(record.climates, climate)) &&
                (string.IsNullOrEmpty(tag) || Contains(record.tags, tag)) &&
                words.All(word => string.Join(" ", new[] { record.label, record.description, record.asset != null ? record.asset.name : "" }
                    .Concat(record.tags).Concat(record.themes).Concat(record.climates)).IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0))
                .OrderBy(record => record.label, StringComparer.OrdinalIgnoreCase);
        }

        public static bool Contains(IEnumerable<string> values, string value) => values.Any(item => item.Equals(value, StringComparison.OrdinalIgnoreCase));

        public static List<MapResourceRecord> Scan(string folder)
        {
            if (!AssetDatabase.IsValidFolder(folder) || !(folder == "Assets" || folder.StartsWith("Assets/", StringComparison.Ordinal)))
                throw new ArgumentException("Choose a project Assets folder.");
            var catalog = Load();
            var known = new HashSet<string>(catalog == null ? Enumerable.Empty<string>() : catalog.resources.Select(record => record.id));
            var palettes = AssetDatabase.FindAssets("t:MapPrefabPalette", new[] { folder })
                .Select(guid => AssetDatabase.LoadAssetAtPath<MapPrefabPalette>(AssetDatabase.GUIDToAssetPath(guid))).ToArray();
            return AssetDatabase.FindAssets("t:Prefab t:TerrainLayer", new[] { folder }).Distinct()
                .Where(guid => !known.Contains(guid)).Select(guid =>
                {
                    var asset = AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                    var existing = palettes.SelectMany(palette => palette.Entries).FirstOrDefault(entry => entry.prefab == asset);
                    return new MapResourceRecord
                    {
                        id = guid, asset = asset, label = asset.name,
                        kind = asset is TerrainLayer ? MapResourceKind.Surface : MapResourceKind.Unclassified,
                        tags = existing?.tags.ToArray() ?? Array.Empty<string>(),
                        placement = existing?.settings ?? MapPrefabSettings.Default
                    };
                }).OrderBy(record => record.label).ToList();
        }

        public static void Register(IEnumerable<MapResourceRecord> records)
        {
            var items = records.ToArray();
            if (items.Any(item => item.asset == null || !(item.asset is TerrainLayer || item.asset is GameObject)))
                throw new ArgumentException("Only prefabs and Terrain Layers can be registered.");
            var catalog = Load(true);
            Undo.RecordObject(catalog, "Register map resources");
            foreach (var item in items)
                if (!catalog.resources.Any(existing => existing.id == item.id)) catalog.resources.Add(item);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }
    }
}
