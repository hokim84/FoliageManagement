using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace PWTA.MapTool
{
    public sealed class MapResourceManagerWindow : EditorWindow
    {
        private MapResourceCatalog catalog;
        private List<MapResourceRecord> results = new List<MapResourceRecord>();
        [NonSerialized] private List<MapResourceRecord> candidates;
        private readonly HashSet<MapResourceRecord> selected = new HashSet<MapResourceRecord>();
        private ListView list;
        private ToolbarSearchField search;
        private ScrollView navigation;
        private ScrollView details;
        private Label count;
        private string query = "", kind = "", theme = "", climate = "", tag = "";
        private bool missing;
        private bool table;

        [MenuItem("Map Tool/Map Resource Manager")]
        public static void Open()
        {
            var window = GetWindow<MapResourceManagerWindow>("Map Resources");
            window.minSize = new Vector2(800, 500);
            if (window.position.width < 1100) window.position = new Rect(40, 40, 1440, 900);
            window.Show();
        }

        private void OnEnable() => Undo.undoRedoPerformed += Refresh;
        private void OnDisable() => Undo.undoRedoPerformed -= Refresh;

        public void CreateGUI()
        {
            catalog = MapResourceLibrary.Load();
            var root = rootVisualElement;
            root.Clear();
            root.style.backgroundColor = new Color(0.12f, 0.13f, 0.15f);
            var sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>("Assets/Scripts/MapTool/Editor/MapResourceManagerWindow.uss");
            if (sheet != null) root.styleSheets.Add(sheet);
            var toolbar = new Toolbar();
            toolbar.AddToClassList("library-toolbar");
            toolbar.Add(new Label("MAP RESOURCES") { name = "brand" });
            search = new ToolbarSearchField { value = query };
            search.style.flexGrow = 1;
            search.RegisterValueChangedCallback(evt => { query = evt.newValue; Refresh(); });
            toolbar.Add(search);
            var import = new ToolbarButton(Scan) { text = "+  Import folder" };
            import.AddToClassList("primary-action");
            toolbar.Add(import);
            toolbar.Add(new ToolbarButton(MapWorkspaceWindow.Open) { text = "Map Workspace" });
            toolbar.Add(new ToolbarButton(RegisterSelection) { text = "Register selection" });
            toolbar.Add(new ToolbarButton(() => { table = !table; list.fixedItemHeight = table ? 52 : 112; list.Rebuild(); }) { text = "Compact / preview" });
            root.Add(toolbar);
            var leftSplit = new TwoPaneSplitView(0, 210, TwoPaneSplitViewOrientation.Horizontal);
            leftSplit.style.flexGrow = 1;
            navigation = new ScrollView();
            navigation.AddToClassList("navigation");
            navigation.style.minWidth = 150;
            leftSplit.Add(navigation);
            var rightSplit = new TwoPaneSplitView(1, 350, TwoPaneSplitViewOrientation.Horizontal);
            var browser = new VisualElement();
            browser.AddToClassList("browser");
            browser.style.flexGrow = 1;
            browser.style.minWidth = 230;
            count = new Label();
            count.AddToClassList("section-title");
            browser.Add(count);
            list = new ListView { selectionType = SelectionType.Multiple, fixedItemHeight = 112 };
            list.style.flexGrow = 1;
            list.makeItem = () => new VisualElement();
            list.bindItem = BindRow;
            list.selectionChanged += values =>
            {
                selected.Clear();
                foreach (var value in values.Cast<MapResourceRecord>()) selected.Add(value);
                ShowDetails();
            };
            browser.Add(list);
            rightSplit.Add(browser);
            details = new ScrollView();
            details.AddToClassList("inspector");
            details.style.minWidth = 250;
            rightSplit.Add(details);
            leftSplit.Add(rightSplit);
            root.Add(leftSplit);
            root.RegisterCallback<DragUpdatedEvent>(evt => { DragAndDrop.visualMode = DragAndDropVisualMode.Copy; });
            root.RegisterCallback<DragPerformEvent>(evt => { DragAndDrop.AcceptDrag(); RegisterSelection(DragAndDrop.objectReferences); });
            Refresh();
        }

        private void BindRow(VisualElement row, int index)
        {
            row.Clear();
            row.AddToClassList("resource-row");
            var record = results[index];
            if (!table)
            {
                var preview = new Image { image = record.asset is TerrainLayer surface ? surface.diffuseTexture : AssetPreview.GetAssetPreview(record.asset) ?? AssetPreview.GetMiniThumbnail(record.asset), scaleMode = ScaleMode.ScaleToFit };
                preview.AddToClassList("resource-preview");
                row.Add(preview);
            }
            var text = new VisualElement();
            text.AddToClassList("resource-copy");
            text.style.flexGrow = 1;
            var title = new Label(record.label) { tooltip = AssetDatabase.GetAssetPath(record.asset) };
            title.AddToClassList("resource-title");
            text.Add(title);
            var subtitle = new Label(record.kind + (record.climates.Length > 0 ? "   /   " + string.Join(" · ", record.climates) : ""));
            subtitle.AddToClassList("muted");
            text.Add(subtitle);
            if (!table)
            {
                var chips = new VisualElement();
                chips.AddToClassList("tag-chips");
                foreach (string value in record.tags.Take(4))
                {
                    var chip = new Label(value);
                    chip.AddToClassList("tag-chip");
                    chips.Add(chip);
                }
                text.Add(chips);
            }
            if (record.asset == null) text.Add(new Label("Missing asset — reconnect in details"));
            row.Add(text);
        }

        private void Refresh()
        {
            if (list == null) return;
            catalog = MapResourceLibrary.Load();
            var previous = selected.ToArray();
            results = candidates ?? MapResourceLibrary.Search(catalog, query, kind, theme, climate, tag)
                .Where(record => !missing || record.asset == null).ToList();
            list.itemsSource = results;
            list.Rebuild();
            list.SetSelectionWithoutNotify(previous.Select(record => results.IndexOf(record)).Where(index => index >= 0));
            count.text = candidates != null ? $"Review import · {results.Count} candidates" : $"{results.Count} resources   {kind} {theme} {climate} {tag}";
            BuildNavigation();
            ShowDetails();
        }

        private bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        // Every filter is a toggle: clicking the highlighted entry again clears it. A filter set in one group
        // stays visible (highlighted) so the user can always see why a list is narrowed or empty.
        private void BuildNavigation()
        {
            navigation.Clear();
            Nav("All resources", string.IsNullOrEmpty(kind + theme + climate + tag) && !missing, () => ClearFilters(false), () => { });
            NavigationHeading("ASSET TYPES");
            foreach (MapResourceKind value in Enum.GetValues(typeof(MapResourceKind)))
            {
                string name = value.ToString();
                Nav(name + "  " + (catalog?.resources.Count(record => record.kind == value) ?? 0), Same(kind, name), () => kind = name, () => kind = "");
            }
            Nav("Missing references", missing, () => missing = true, () => missing = false);
            NavigationHeading("THEMES");
            foreach (var value in catalog?.themes ?? new List<MapResourceTheme>())
            {
                string label = value.label;
                Nav(label, Same(theme, label), () => theme = label, () => theme = "");
                var edit = new Button(() => ShowTheme(value)) { text = "Theme settings" };
                edit.AddToClassList("theme-edit");
                navigation.Add(edit);
            }
            navigation.Add(new Button(() => { catalog = MapResourceLibrary.Load(true); Undo.RecordObject(catalog, "Create theme"); var value = new MapResourceTheme(); catalog.themes.Add(value); EditorUtility.SetDirty(catalog); ShowTheme(value); }) { text = "+ Theme" });
            var clear = new Button(() => { ClearFilters(true); Refresh(); }) { text = "Clear filters" };
            clear.AddToClassList("clear-filters");
            clear.SetEnabled(candidates != null || missing || !string.IsNullOrEmpty(query + kind + theme + climate + tag));
            navigation.Add(clear);
            AddFacet("CLIMATES", record => record.climates, () => climate, value => climate = value);
            AddFacet("TAGS", record => record.tags, () => tag, value => tag = value);
        }

        private void ClearFilters(bool includeSearch)
        {
            candidates = null;
            kind = theme = climate = tag = "";
            missing = false;
            if (includeSearch)
            {
                query = "";
                search?.SetValueWithoutNotify("");
            }
        }

        private void NavigationHeading(string text)
        {
            var heading = new Label(text);
            heading.AddToClassList("nav-heading");
            navigation.Add(heading);
        }

        private void Nav(string text, bool active, Action select, Action clear)
        {
            var button = new Button(() => { candidates = null; if (active) clear(); else select(); Refresh(); }) { text = text };
            button.AddToClassList("nav-item");
            button.EnableInClassList("nav-selected", active);
            navigation.Add(button);
        }

        private void AddFacet(string title, Func<MapResourceRecord, string[]> selector, Func<string> current, Action<string> setter)
        {
            NavigationHeading(title);
            foreach (string value in (catalog?.resources ?? new List<MapResourceRecord>()).SelectMany(selector).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(value => value))
            {
                string facet = value;
                Nav(facet, Same(current(), facet), () => setter(facet), () => setter(""));
            }
        }

        private void ShowDetails()
        {
            details.Clear();
            if (candidates != null)
                details.Add(new Button(() => { MapResourceLibrary.Register(selected); candidates.RemoveAll(record => selected.Contains(record)); selected.Clear(); Refresh(); }) { text = "Register selected candidates" });
            var record = selected.FirstOrDefault();
            if (record == null)
            {
                var empty = new VisualElement();
                empty.AddToClassList("empty-selection");
                var icon = new Image { image = EditorGUIUtility.IconContent("Prefab Icon").image };
                icon.style.width = 40; icon.style.height = 40;
                empty.Add(icon);
                empty.Add(new Label("Resource details") { name = "empty-title" });
                empty.Add(new Label("Select an asset to preview and edit its properties.") { name = "empty-description" });
                details.Add(empty);
                return;
            }
            var heading = new Label(selected.Count > 1 ? selected.Count + " selected" : record.label);
            heading.AddToClassList("detail-title");
            details.Add(heading);
            if (selected.Count == 1 && record.asset != null)
            {
                var image = new Image { image = record.asset is TerrainLayer surface ? surface.diffuseTexture : AssetPreview.GetAssetPreview(record.asset) ?? AssetPreview.GetMiniThumbnail(record.asset), scaleMode = ScaleMode.ScaleToFit };
                image.style.height = 180;
                image.AddToClassList("detail-preview");
                details.Add(image);
            }
            if (selected.Count == 1 && candidates == null)
            {
                var serialized = new SerializedObject(catalog);
                var property = serialized.FindProperty("resources").GetArrayElementAtIndex(catalog.resources.IndexOf(record));
                AddFields(details, serialized, property, "RESOURCE", "asset", "label", "description", "kind");
                AddFields(details, serialized, property, "CLASSIFICATION", "tags", "themes", "climates");
                AddFields(details, serialized, property, "PLACEMENT", "placement", "density", "scaleRange", "preferredSurfaceId", "instancePlacement");
                details.Add(new Button(() => { Selection.activeObject = record.asset; EditorGUIUtility.PingObject(record.asset); }) { text = "Locate original" });
                if (record.asset is TerrainLayer)
                {
                    var surfaceFields = new VisualElement();
                    var surface = new SerializedObject(record.asset);
                    foreach (string name in new[] { "m_DiffuseTexture", "m_NormalMapTexture", "m_MaskMapTexture", "m_TileSize", "m_TileOffset", "m_NormalScale", "m_Metallic", "m_Smoothness" })
                    {
                        var surfaceProperty = surface.FindProperty(name);
                        if (surfaceProperty != null) surfaceFields.Add(new PropertyField(surfaceProperty));
                    }
                    surfaceFields.Bind(surface);
                    details.Add(surfaceFields);
                }
            }
            else
            {
                var category = new EnumField("Category", record.kind);
                details.Add(category);
                var tags = new TextField("Tags (comma separated)");
                var themes = new TextField("Themes");
                var climates = new TextField("Climates");
                details.Add(tags); details.Add(themes); details.Add(climates);
                details.Add(new Button(() =>
                {
                    if (catalog != null) Undo.RecordObject(catalog, "Edit map resources");
                    foreach (var item in selected)
                    {
                        item.kind = item.asset is TerrainLayer ? MapResourceKind.Surface : (MapResourceKind)category.value;
                        if (!string.IsNullOrWhiteSpace(tags.value)) item.tags = MapResourceLibrary.Terms(tags.value);
                        if (!string.IsNullOrWhiteSpace(themes.value)) item.themes = MapResourceLibrary.Terms(themes.value);
                        if (!string.IsNullOrWhiteSpace(climates.value)) item.climates = MapResourceLibrary.Terms(climates.value);
                    }
                    if (catalog != null) EditorUtility.SetDirty(catalog);
                    Refresh();
                }) { text = "Apply to selected" });
            }
            if (candidates == null) details.Add(new Button(() => { Undo.RecordObject(catalog, "Unregister resources"); catalog.resources.RemoveAll(item => selected.Contains(item)); EditorUtility.SetDirty(catalog); selected.Clear(); Refresh(); }) { text = "Unregister selected" });
            details.Add(new Button(() => { AssetDatabase.SaveAssets(); Refresh(); }) { text = "Save and refresh" });
        }

        private static void AddFields(VisualElement parent, SerializedObject serialized, SerializedProperty property, string title, params string[] names)
        {
            var section = new VisualElement();
            section.AddToClassList("detail-section");
            var heading = new Label(title);
            heading.AddToClassList("nav-heading");
            section.Add(heading);
            foreach (string name in names) section.Add(new PropertyField(property.FindPropertyRelative(name)));
            section.Bind(serialized);
            parent.Add(section);
        }

        private void ShowTheme(MapResourceTheme value)
        {
            details.Clear();
            var serialized = new SerializedObject(catalog);
            var field = new PropertyField(serialized.FindProperty("themes").GetArrayElementAtIndex(catalog.themes.IndexOf(value)));
            field.Bind(serialized);
            details.Add(field);
            var surfaces = catalog.resources.Where(record => record.asset is TerrainLayer).ToList();
            var labels = new List<string> { "None" };
            labels.AddRange(surfaces.Select(record => record.label));
            for (int index = 0; index < 4; index++)
            {
                int channel = index;
                string current = index < value.surfaceIds.Count ? value.surfaceIds[index] : "";
                int chosen = surfaces.FindIndex(record => record.id == current) + 1;
                var selector = new PopupField<string>("Channel " + "RGBA"[index], labels, chosen);
                selector.RegisterValueChangedCallback(evt =>
                {
                    Undo.RecordObject(catalog, "Set terrain channel");
                    while (value.surfaceIds.Count <= channel) value.surfaceIds.Add("");
                    value.surfaceIds[channel] = selector.index == 0 ? "" : surfaces[selector.index - 1].id;
                    while (value.surfaceIds.Count > 0 && string.IsNullOrEmpty(value.surfaceIds.Last())) value.surfaceIds.RemoveAt(value.surfaceIds.Count - 1);
                    EditorUtility.SetDirty(catalog);
                });
                details.Add(selector);
            }
            details.Add(new Button(() =>
            {
                theme = value.label; candidates = null; Refresh();
            }) { text = "Preview theme" });
            var mapName = new TextField("New map name");
            details.Add(mapName);
            details.Add(new Button(() =>
            {
                try { MapPipelineCommands.Create(mapName.value, theme: value.id); }
                catch (Exception exception) { EditorUtility.DisplayDialog("Create themed map", exception.Message, "OK"); }
            }) { text = "Create map with theme" });
            details.Add(new Button(() =>
            {
                try { MapResourceCommands.ApplyTheme(value.id); }
                catch (Exception exception) { EditorUtility.DisplayDialog("Apply theme", exception.Message, "OK"); }
            }) { text = "Apply to fresh active map" });
            details.Add(new Button(() => { AssetDatabase.SaveAssets(); Refresh(); }) { text = "Save theme" });
        }

        private void Scan()
        {
            string path = EditorUtility.OpenFolderPanel("Scan map resources", Application.dataPath, "");
            if (string.IsNullOrEmpty(path)) return;
            string relative = FileUtil.GetProjectRelativePath(path);
            try { candidates = MapResourceLibrary.Scan(relative); selected.Clear(); Refresh(); }
            catch (Exception exception) { EditorUtility.DisplayDialog("Resource scan", exception.Message, "OK"); }
        }

        private void RegisterSelection() => RegisterSelection(Selection.objects);
        private void RegisterSelection(UnityEngine.Object[] assets)
        {
            var items = assets.Where(asset => asset is TerrainLayer || asset is GameObject && PrefabUtility.IsPartOfPrefabAsset(asset))
                .Select(asset => new MapResourceRecord { id = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset)), asset = asset, label = asset.name, kind = asset is TerrainLayer ? MapResourceKind.Surface : MapResourceKind.Unclassified });
            MapResourceLibrary.Register(items);
            Refresh();
        }
    }
}

