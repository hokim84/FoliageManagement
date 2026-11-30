using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    public static class MapWorkspace
    {
        public const string MapsFolder = "Assets/Maps";
        private const string EditHeights = "Generate map heights";

        public static MapTerrainRoot ActiveMap
        {
            get
            {
                Scene scene = SceneManager.GetActiveScene();
                if (!scene.IsValid() || !scene.isLoaded)
                    return null;

                foreach (GameObject root in scene.GetRootGameObjects())
                    if (root.TryGetComponent(out MapTerrainRoot map))
                        return map;
                return null;
            }
        }

        public static string Create(string mapName, int resolution, TerrainHeightRecipe recipe)
        {
            RequireEditMode();
            mapName = mapName?.Trim();
            ValidateName(mapName);
            if (resolution != 129 && resolution != 257 && resolution != 513 && resolution != 1025)
                throw new ArgumentException("Choose a heightmap resolution of 129, 257, 513 or 1025.");
            ValidateRecipe(recipe, 48);

            string folder = $"{MapsFolder}/{mapName}";
            if (Directory.Exists(folder) || File.Exists(folder) || AssetDatabase.IsValidFolder(folder))
                throw new IOException($"A map folder named '{mapName}' already exists.");

            Scene previous = SceneManager.GetActiveScene();
            bool reuseEmptyScene = SceneManager.sceneCount == 1 && previous.IsValid() && previous.isLoaded &&
                string.IsNullOrEmpty(previous.path) && !previous.isDirty && previous.rootCount == 0;
            for (int i = 0; i < SceneManager.sceneCount && !reuseEmptyScene; i++)
            {
                Scene loaded = SceneManager.GetSceneAt(i);
                if (loaded.isLoaded && string.IsNullOrEmpty(loaded.path))
                    throw new InvalidOperationException("Save the untitled scene before creating a map additively.");
            }

            TerrainLayer[] layers = TerrainSurfaceSample.GetSurfaceLayers();
            Material template = TerrainSurfaceSample.GetSurfaceMaterial();
            string folderGuid = AssetDatabase.CreateFolder(MapsFolder, mapName);
            if (string.IsNullOrEmpty(folderGuid) || AssetDatabase.GUIDToAssetPath(folderGuid) != folder)
                throw new IOException($"Unity could not create map folder '{folder}'.");

            Scene scene = default;
            bool saved = false;
            try
            {
                var data = new TerrainData
                {
                    heightmapResolution = resolution,
                    alphamapResolution = 256,
                    size = new Vector3(128, 48, 128)
                };
                AssetDatabase.CreateAsset(data, $"{folder}/Terrain.asset");
                data.terrainLayers = layers;
                data.SetHeights(0, 0, Generate(data, recipe));
                var material = new Material(template);
                AssetDatabase.CreateAsset(material, $"{folder}/Terrain.mat");

                scene = reuseEmptyScene ? previous : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                var map = new GameObject(mapName).AddComponent<MapTerrainRoot>();
                GameObject ground = Terrain.CreateTerrainGameObject(data);
                ground.name = "Terrain";
                ground.transform.SetParent(map.transform, false);
                var terrain = ground.GetComponent<Terrain>();
                terrain.drawInstanced = true;
                terrain.materialTemplate = material;
                // The ground shading (mud, puddles, parallax) only runs in the full-detail splat pass.
                terrain.basemapDistance = 1000;
                map.Initialize(Guid.NewGuid().ToString("N"), terrain, recipe);
                var surface = ground.AddComponent<MapGroundSurface>();
                surface.SetMudLayer(Array.Find(layers, layer => layer != null &&
                    layer.name.IndexOf("mud", StringComparison.OrdinalIgnoreCase) >= 0));
                surface.SetGround(MapGroundSettings.Preset(MapGround.DefaultPreset));
                MapGround.RefreshDirectionalLayers(surface, terrain.terrainData);

                MapAtmosphere.Apply(map, folder, MapAtmosphere.DefaultPreset);

                string scenePath = $"{folder}/{mapName}.unity";
                Save(map, scenePath);
                saved = true;
                return scenePath;
            }
            finally
            {
                if (!reuseEmptyScene)
                {
                    if (previous.IsValid() && previous.isLoaded)
                        SceneManager.SetActiveScene(previous);
                    if (scene.IsValid() && scene.isLoaded)
                        EditorSceneManager.CloseScene(scene, true);
                }
                else if (!saved && scene.IsValid())
                {
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                }
                if (!saved && AssetDatabase.GUIDToAssetPath(folderGuid) == folder)
                    AssetDatabase.DeleteAsset(folder);
            }
        }

        public static void GenerateHeights(MapTerrainRoot map, TerrainHeightRecipe recipe)
        {
            TerrainData data = GetData(map);
            ValidateRecipe(recipe, data.size.y);
            float[,] heights = Generate(data, recipe);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(EditHeights);
            Undo.RegisterCompleteObjectUndo(map, EditHeights);
            MapTerrainAuthoring.Apply(data, heights);
            map.SetRecipe(recipe);
            EditorUtility.SetDirty(map);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            Undo.CollapseUndoOperations(group);
            map.Terrain.Flush();
            MapRoadAuthoring.RebuildAll(map);
            SceneView.RepaintAll();
        }

        public static void ImportRaw(MapTerrainRoot map, string path, bool bigEndian, bool flipZ,
            float minimumHeight, float maximumHeight)
        {
            TerrainData data = GetData(map);
            float[,] heights = MapTerrainAuthoring.ReadRaw16(path, data.heightmapResolution, bigEndian,
                flipZ, minimumHeight, maximumHeight, data.size.y);
            Undo.IncrementCurrentGroup();
            MapTerrainAuthoring.Apply(data, heights);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            map.Terrain.Flush();
            MapRoadAuthoring.RebuildAll(map);
            SceneView.RepaintAll();
        }

        public static void Save(MapTerrainRoot map) => Save(map, map != null ? map.gameObject.scene.path : null);

        private static void Save(MapTerrainRoot map, string scenePath)
        {
            TerrainData data = GetData(map);
            string mapFolder = Path.GetDirectoryName(scenePath)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(mapFolder) || !mapFolder.StartsWith(MapsFolder + "/", StringComparison.Ordinal) ||
                AssetDatabase.GetAssetPath(data) != $"{mapFolder}/Terrain.asset")
                throw new InvalidOperationException("The scene and its own TerrainData must be saved in the same map folder.");

            foreach (Texture2D texture in data.alphamapTextures)
                AssetDatabase.SaveAssetIfDirty(texture);
            AssetDatabase.SaveAssetIfDirty(data);
            if (map.TryGetComponent<MapNavigation>(out var navigation) && navigation.Grid != null)
                AssetDatabase.SaveAssetIfDirty(navigation.Grid);
            if (map.Terrain.materialTemplate != null)
                AssetDatabase.SaveAssetIfDirty(map.Terrain.materialTemplate);
            if (!EditorSceneManager.SaveScene(map.gameObject.scene, scenePath))
                throw new IOException($"Could not save '{scenePath}'.");
        }

        private static float[,] Generate(TerrainData data, TerrainHeightRecipe recipe)
        {
            var regions = recipe.useFlatRegion ? new[] { recipe.flatRegion } : Array.Empty<TerrainHeightRegion>();
            return MapTerrainAuthoring.Generate(data, recipe.seed, recipe.baseHeight, recipe.amplitude,
                recipe.frequency, regions);
        }

        internal static TerrainData GetData(MapTerrainRoot map)
        {
            RequireEditMode();
            if (map == null || map.Terrain == null || map.Terrain.terrainData == null ||
                map.Terrain.gameObject.scene != map.gameObject.scene)
                throw new InvalidOperationException("Open a map created by Map Workspace.");
            TerrainData data = map.Terrain.terrainData;
            string scenePath = map.gameObject.scene.path;
            if (!string.IsNullOrEmpty(scenePath) && AssetDatabase.GetAssetPath(data) !=
                $"{Path.GetDirectoryName(scenePath)?.Replace('\\', '/')}/Terrain.asset")
                throw new InvalidOperationException("The map must use the TerrainData in its own folder.");
            return data;
        }

        private static void RequireEditMode()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Stop Play mode before editing a map.");
        }

        private static void ValidateName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 48)
                throw new ArgumentException("Enter a map name from 1 to 48 characters.");
            foreach (char character in name)
                if (!char.IsLetterOrDigit(character) && character != ' ' && character != '-' && character != '_')
                    throw new ArgumentException("Use letters, numbers, spaces, hyphens or underscores in the map name.");
            string upper = name.ToUpperInvariant();
            bool devicePort = upper.Length == 4 && (upper.StartsWith("COM", StringComparison.Ordinal) ||
                upper.StartsWith("LPT", StringComparison.Ordinal)) && char.IsDigit(upper[3]);
            if (upper == "CON" || upper == "PRN" || upper == "AUX" || upper == "NUL" || devicePort)
                throw new ArgumentException("Choose a name that is valid as a Windows folder.");
        }

        private static void ValidateRecipe(TerrainHeightRecipe recipe, float maximumHeight)
        {
            if (!InRange(recipe.baseHeight, 0, maximumHeight) ||
                !InRange(recipe.amplitude, 0, maximumHeight) || !InRange(recipe.frequency, 0.1f, 64))
                throw new ArgumentException("Set heights within the terrain's vertical range and frequency from 0.1 to 64.");
            if (!recipe.useFlatRegion)
                return;
            var flat = recipe.flatRegion;
            Rect bounds = flat.normalizedBounds;
            if (!InRange(flat.heightMeters, 0, maximumHeight) || !InRange(flat.falloff, 0, 1) ||
                !InRange(bounds.xMin, 0, 1) || !InRange(bounds.xMax, 0, 1) ||
                !InRange(bounds.yMin, 0, 1) || !InRange(bounds.yMax, 0, 1) ||
                bounds.width <= 0 || bounds.height <= 0)
                throw new ArgumentException("The flat region must fit inside normalized XZ bounds (0 to 1).");
        }

        private static bool InRange(float value, float minimum, float maximum) =>
            value >= minimum && value <= maximum;
    }
}
