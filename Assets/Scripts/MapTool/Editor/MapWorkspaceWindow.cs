using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace PWTA.MapTool
{
    public sealed class MapWorkspaceWindow : EditorWindow
    {
        private const string LayoutPath = "Assets/Scripts/MapTool/Editor/MapWorkspaceWindow.uxml";
        private MapTerrainRoot activeMap;
        private MapPrefabWorkspacePanel prefabs;
        private MapFoliageWorkspacePanel foliage;
        private MapNavigationWorkspacePanel navigation;

        [MenuItem("Playwith/TA/Map Tool/Map Workspace")]
        public static void Open()
        {
            var window = GetWindow<MapWorkspaceWindow>("Map Workspace");
            window.minSize = new Vector2(365, 280);
        }

        private void OnEnable()
        {
            EditorSceneManager.activeSceneChangedInEditMode += ActiveSceneChanged;
            EditorApplication.playModeStateChanged += PlayModeChanged;
            Undo.undoRedoPerformed += Refresh;
        }

        private void OnDisable()
        {
            EditorSceneManager.activeSceneChangedInEditMode -= ActiveSceneChanged;
            EditorApplication.playModeStateChanged -= PlayModeChanged;
            Undo.undoRedoPerformed -= Refresh;
            prefabs?.Dispose();
            prefabs = null;
            foliage?.Dispose();
            foliage = null;
            navigation?.Dispose();
            navigation = null;
        }

        public void CreateGUI()
        {
            prefabs?.Dispose();
            foliage?.Dispose();
            navigation?.Dispose();
            rootVisualElement.Clear();
            var layout = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(LayoutPath);
            if (layout == null)
            {
                rootVisualElement.Add(new HelpBox("Map Workspace layout could not be loaded.", HelpBoxMessageType.Error));
                return;
            }
            layout.CloneTree(rootVisualElement);
            var resolution = Field<DropdownField>("resolution");
            resolution.choices = new List<string> { "129", "257", "513", "1025" };
            resolution.index = 1;
            Field<Button>("createMap").clicked += () => Run(CreateMap);
            Field<Button>("saveMap").clicked += () => Run(() =>
            {
                MapWorkspace.Save(activeMap);
                ShowMessage("Map scene and terrain saved.");
            });
            Field<Button>("selectTerrain").clicked += () => Run(() =>
            {
                Selection.activeGameObject = activeMap.Terrain.gameObject;
                EditorGUIUtility.PingObject(activeMap.Terrain);
                ShowMessage("Use the Terrain Inspector to sculpt, smooth, flatten or paint.");
            });
            Field<Button>("generate").clicked += () => Run(() =>
            {
                MapWorkspace.GenerateHeights(activeMap, ReadRecipe());
                ShowMessage("Heights generated. Save the map to keep the changes.");
            });
            Field<Button>("importRaw").clicked += () => Run(ImportRaw);
            Field<Toggle>("useFlatRegion").RegisterValueChangedCallback(change => SetVisible("flatRegion", change.newValue));
            var atmosphere = Field<DropdownField>("atmospherePreset");
            atmosphere.choices = new List<string>(MapAtmosphere.PresetNames);
            atmosphere.index = 0;
            void DescribeAtmosphere() => Field<Label>("atmosphereDescription").text =
                MapAtmosphere.PresetDescription(atmosphere.value);
            atmosphere.RegisterValueChangedCallback(_ => DescribeAtmosphere());
            DescribeAtmosphere();
            var groundPreset = Field<DropdownField>("groundPreset");
            groundPreset.choices = new List<string>(MapGroundSettings.PresetNames);
            groundPreset.value = MapGround.DefaultPreset;
            var groundAntiTiling = Field<Slider>("groundAntiTiling");
            var groundMacro = Field<Slider>("groundMacro");
            void DescribeGround()
            {
                Field<Label>("groundDescription").text = MapGroundSettings.Describe(groundPreset.value);
                var preset = MapGroundSettings.Preset(groundPreset.value);
                groundAntiTiling.SetValueWithoutNotify(preset.antiTiling);
                groundMacro.SetValueWithoutNotify(preset.macroVariation);
            }
            groundPreset.RegisterValueChangedCallback(_ => DescribeGround());
            DescribeGround();
            Field<Button>("applyGround").clicked += () => Run(() =>
            {
                var settings = MapGroundSettings.Preset(groundPreset.value);
                settings.antiTiling = groundAntiTiling.value;
                settings.macroVariation = groundMacro.value;
                MapGround.Apply(activeMap, settings);
                ShowMessage($"Applied the '{groundPreset.value}' ground. Save the map to keep it.");
            });
            var roadProfile = Field<DropdownField>("roadProfile");
            roadProfile.choices = new List<string>(MapRoadAuthoring.ProfileNames);
            roadProfile.value = "crowned";
            Field<Button>("addRoad").clicked += () => Run(() =>
            {
                var view = SceneView.lastActiveSceneView ?? throw new InvalidOperationException("Open a Scene view first.");
                var terrainOrigin = activeMap.Terrain.GetPosition();
                var terrainSize = activeMap.Terrain.terrainData.size;
                Vector3 forward = view.rotation * Vector3.forward;
                var direction = new Vector2(forward.x, forward.z);
                direction = direction.sqrMagnitude > 1e-4f ? direction.normalized : Vector2.up;
                var center = new Vector2(view.pivot.x, view.pivot.z);
                Vector2 Clamp(Vector2 p) => new Vector2(Mathf.Clamp(p.x, terrainOrigin.x + 1, terrainOrigin.x + terrainSize.x - 1),
                    Mathf.Clamp(p.y, terrainOrigin.z + 1, terrainOrigin.z + terrainSize.z - 1));
                var points = new[] { Clamp(center - direction * 15), Clamp(center), Clamp(center + direction * 15) };
                var surfaces = MapWorkspace.GetData(activeMap).terrainLayers;
                int surfaceIndex = Field<DropdownField>("roadSurface").index;
                var road = MapRoadAuthoring.Create(activeMap, "", points, false, MapRoadAuthoring.ParseProfile(roadProfile.value),
                    Field<FloatField>("roadWidth").value, 0.06f, 1.2f, surfaceIndex >= 0 && surfaceIndex < surfaces.Length ? surfaces[surfaceIndex] : null);
                Selection.activeGameObject = road.gameObject;
                ShowMessage("Road added. Use the Spline tool to shape it, bake navigation, then save the map.");
            });
            Field<Button>("rebuildRoads").clicked += () => Run(() =>
                ShowMessage($"Rebuilt {MapRoadAuthoring.RebuildAll(activeMap)} roads."));
            Field<Button>("naturalizeSurfaces").clicked += () => Run(() =>
            {
                MapPipelineCommands.NaturalizeSurfaces();
                ShowMessage("Layer borders warped and softened. Rebake foliage if its regions follow surfaces, then save the map.");
            });
            Field<Button>("applyAtmosphere").clicked += () => Run(() =>
            {
                MapAtmosphere.Apply(activeMap, atmosphere.value);
                ShowMessage($"Applied the '{atmosphere.value}' atmosphere. Save the map to keep it.");
            });
            prefabs = new MapPrefabWorkspacePanel(Field<Foldout>("prefabTools"), Run, ShowMessage);
            foliage = new MapFoliageWorkspacePanel(Field<Foldout>("foliageTools"), Run, ShowMessage);
            navigation = new MapNavigationWorkspacePanel(Field<Foldout>("navigationTools"), Run, ShowMessage);
            SetVisible("status", false);
            Refresh();
        }

        private void CreateMap()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            TerrainHeightRecipe recipe = TerrainHeightRecipe.Default;
            recipe.seed = Field<IntegerField>("newSeed").value;
            string path = MapWorkspace.Create(Field<TextField>("mapName").value,
                int.Parse(Field<DropdownField>("resolution").value), recipe);
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            Refresh();
            ShowMessage("Map created and saved.");
        }

        private void ImportRaw()
        {
            string path = EditorUtility.OpenFilePanel("Import RAW16 heightmap", "", "raw");
            if (string.IsNullOrEmpty(path))
                return;
            MapWorkspace.ImportRaw(activeMap, path, Field<Toggle>("bigEndian").value, Field<Toggle>("flipZ").value,
                Field<FloatField>("rawMinimum").value, Field<FloatField>("rawMaximum").value);
            ShowMessage($"Imported {Path.GetFileName(path)}. Save the map to keep the changes.");
        }

        private TerrainHeightRecipe ReadRecipe() => new TerrainHeightRecipe
        {
            seed = Field<IntegerField>("seed").value,
            baseHeight = Field<FloatField>("baseHeight").value,
            amplitude = Field<FloatField>("amplitude").value,
            frequency = Field<FloatField>("frequency").value,
            useFlatRegion = Field<Toggle>("useFlatRegion").value,
            flatRegion = new TerrainHeightRegion
            {
                normalizedBounds = Field<RectField>("bounds").value,
                heightMeters = Field<FloatField>("flatHeight").value,
                falloff = Field<FloatField>("falloff").value
            }
        };

        private void ActiveSceneChanged(Scene previous, Scene next) => Refresh();

        private void PlayModeChanged(PlayModeStateChange change) => Refresh();

        private void Refresh()
        {
            if (Field<Label>("mapPath") == null)
                return;
            bool editMode = !EditorApplication.isPlayingOrWillChangePlaymode;
            Field<VisualElement>("creation").SetEnabled(editMode);
            activeMap = editMode ? MapWorkspace.ActiveMap : null;
            prefabs?.Bind(activeMap);
            foliage?.Bind(activeMap);
            navigation?.Bind(activeMap);
            bool ready = activeMap != null && activeMap.Terrain != null && activeMap.Terrain.terrainData != null;
            SetVisible("editing", ready);
            if (!ready)
            {
                Field<Label>("mapPath").text = editMode ? "Open a scene created by Map Workspace." : "Stop Play mode to edit a map.";
                return;
            }

            int resolution = activeMap.Terrain.terrainData.heightmapResolution;
            Field<Label>("mapPath").text = $"{activeMap.gameObject.scene.path}\n{resolution} × {resolution} height samples";
            var recipe = activeMap.Recipe;
            Field<IntegerField>("seed").SetValueWithoutNotify(recipe.seed);
            Field<FloatField>("baseHeight").SetValueWithoutNotify(recipe.baseHeight);
            Field<FloatField>("amplitude").SetValueWithoutNotify(recipe.amplitude);
            Field<FloatField>("frequency").SetValueWithoutNotify(recipe.frequency);
            Field<Toggle>("useFlatRegion").SetValueWithoutNotify(recipe.useFlatRegion);
            Field<RectField>("bounds").SetValueWithoutNotify(recipe.flatRegion.normalizedBounds);
            Field<FloatField>("flatHeight").SetValueWithoutNotify(recipe.flatRegion.heightMeters);
            Field<FloatField>("falloff").SetValueWithoutNotify(recipe.flatRegion.falloff);
            SetVisible("flatRegion", recipe.useFlatRegion);
            var roadSurface = Field<DropdownField>("roadSurface");
            var layers = activeMap.Terrain.terrainData.terrainLayers;
            roadSurface.choices = new List<string>(Array.ConvertAll(layers, layer => layer != null ? layer.name : "(missing)"));
            if (roadSurface.index < 0 || roadSurface.index >= layers.Length)
            {
                TerrainLayer preferred = layers.Length > 0 ? MapRoadAuthoring.DefaultSurface(activeMap.Terrain.terrainData) : null;
                roadSurface.SetValueWithoutNotify(preferred != null ? preferred.name : null);
            }
        }

        private void Run(Action operation)
        {
            try
            {
                operation();
            }
            catch (Exception exception) when (exception is ArgumentException || exception is IOException ||
                exception is InvalidOperationException || exception is UnauthorizedAccessException)
            {
                ShowMessage(exception.Message, HelpBoxMessageType.Error);
            }
        }

        private void ShowMessage(string text, HelpBoxMessageType type = HelpBoxMessageType.Info)
        {
            var status = Field<HelpBox>("status");
            status.text = text;
            status.messageType = type;
            SetVisible("status", true);
        }

        private void SetVisible(string name, bool visible) =>
            Field<VisualElement>(name).EnableInClassList("is-hidden", !visible);

        private T Field<T>(string name) where T : VisualElement => rootVisualElement.Q<T>(name);

        public static void OpenGrassBuilder()
        {
            Open();
            var window = GetWindow<MapWorkspaceWindow>();
            var foldout = window.Field<Foldout>("foliageTools");
            if (foldout != null)
                foldout.value = true;
        }
    }
}
