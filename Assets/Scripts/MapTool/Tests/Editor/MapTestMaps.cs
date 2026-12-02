using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    /// <summary>A flat 128 m test map opened additively as the active scene; see <see cref="MapTestMaps.WithFlatMap"/>.</summary>
    internal sealed class TestMap
    {
        public string Name { get; }
        public string Folder => $"{MapWorkspace.MapsFolder}/{Name}";
        public string ScenePath { get; }
        public Scene Scene { get; private set; }
        public MapTerrainRoot Map { get; private set; }
        public TerrainData Data => Map.Terrain.terrainData;
        /// <summary>World height of the (flat) ground.</summary>
        public float GroundY { get; private set; }

        public TestMap(string name, string scenePath)
        {
            Name = name;
            ScenePath = scenePath;
            Open();
        }

        public MapNavigation Navigation => MapNavigationAuthoring.GetOrCreate(Map);
        public MapNavProfile Character => Navigation.GetProfile("Character");
        public MapNavProfile Vehicle => Navigation.GetProfile("Vehicle");
        public MapFoliageTreeRoot Trees => MapFoliageAuthoring.GetOrCreateTreeRoot(Map);

        /// <summary>A world point on the ground (plus <paramref name="above"/>).</summary>
        public Vector3 At(float x, float z, float above = 0) => new Vector3(x, GroundY + above, z);

        /// <summary>Saves a primitive (edited by <paramref name="edit"/>) as a prefab in the map folder.</summary>
        public GameObject Prefab(string name, PrimitiveType type = PrimitiveType.Cube, Action<GameObject> edit = null) =>
            SavePrefab(GameObject.CreatePrimitive(type), name, edit);

        /// <summary>Saves an empty GameObject (filled by <paramref name="edit"/>) as a prefab in the map folder.</summary>
        public GameObject EmptyPrefab(string name, Action<GameObject> edit = null) => SavePrefab(new GameObject(), name, edit);

        private GameObject SavePrefab(GameObject source, string name, Action<GameObject> edit)
        {
            source.name = name;
            try
            {
                edit?.Invoke(source);
                return PrefabUtility.SaveAsPrefabAsset(source, $"{Folder}/{name}.prefab");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(source);
            }
        }

        /// <summary>A prefab object under the map's Foliage Trees root.</summary>
        public MapFoliageTreeObject Spawn(GameObject prefab, Vector3 position, float yaw = 0, float scale = 1) =>
            MapFoliageAuthoring.SpawnObject(Trees, prefab, position, yaw, scale, "", 0);

        /// <summary>A terrain tree at world X/Z, for <see cref="SetTerrainTrees"/>.</summary>
        public TreeInstance Tree(float x, float z, float widthScale = 1, float heightScale = 1, int prototype = 0) => new TreeInstance
        {
            prototypeIndex = prototype, position = new Vector3(x / Data.size.x, 0, z / Data.size.z),
            widthScale = widthScale, heightScale = heightScale, color = Color.white, lightmapColor = Color.white
        };

        /// <summary>Replaces the terrain's tree prototypes with <paramref name="prefab"/> and its trees with <paramref name="trees"/>.</summary>
        public void SetTerrainTrees(GameObject prefab, params TreeInstance[] trees)
        {
            Data.treePrototypes = new[] { new TreePrototype { prefab = prefab } };
            Data.SetTreeInstances(trees, true);
        }

        /// <summary>A 4 m strip of shallow water across the whole map, centred on <paramref name="z"/>.</summary>
        public GameObject AddWaterStrip(float z = 64)
        {
            var water = GameObject.CreatePrimitive(PrimitiveType.Plane);
            water.name = "Water strip";
            water.transform.SetParent(Map.transform);
            water.transform.position = At(64, z);
            water.transform.localScale = new Vector3(14, 1, 0.4f);
            water.AddComponent<MapNavArea>().surface = MapNavSurface.ShallowWater;
            return water;
        }

        /// <summary>Six colliderless grass plants as manual layer instances in the cell at about (x, z).</summary>
        public GameObject AddGrassPatch(float x, float z, int count = 6)
        {
            var grass = Prefab("Test Grass", PrimitiveType.Quad, go => UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>()));
            var plants = new List<MapFoliageInstance>();
            for (int i = 0; i < count; i++)
                plants.Add(new MapFoliageInstance { prefab = grass, position = At(x - 0.15f + i * 0.05f, z - 0.15f), scale = 1 });
            MapFoliageAuthoring.AddManual(Map, plants);
            return grass;
        }

        /// <summary>Saves the map, closes its scene, reimports <paramref name="assets"/> and opens it again.</summary>
        public void Reopen(params UnityEngine.Object[] assets)
        {
            MapWorkspace.Save(Map);
            var paths = assets.Where(asset => asset != null).Select(AssetDatabase.GetAssetPath).ToArray();
            EditorSceneManager.CloseScene(Scene, true);
            foreach (var path in paths)
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            Open();
        }

        public void Close()
        {
            if (Scene.IsValid() && Scene.isLoaded)
                EditorSceneManager.CloseScene(Scene, true);
        }

        private void Open()
        {
            Scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            SceneManager.SetActiveScene(Scene);
            Map = MapWorkspace.ActiveMap;
            GroundY = Map.Terrain.SampleHeight(new Vector3(64, 0, 64)) + Map.Terrain.GetPosition().y;
        }
    }

    /// <summary>Map fixtures and helpers shared by the MapTool edit-mode tests.</summary>
    internal static class MapTestMaps
    {
        /// <summary>
        /// Creates a flat 129² map named <paramref name="prefix"/>-guid (test map names must stay within 48 characters),
        /// runs <paramref name="test"/> on it and removes it again.
        /// </summary>
        public static void WithFlatMap(string prefix, Action<TestMap> test)
        {
            string name = $"{prefix}-{Guid.NewGuid():N}";
            Scene previous = SceneManager.GetActiveScene();
            TestMap map = null;
            try
            {
                var recipe = TerrainHeightRecipe.Default;
                recipe.amplitude = 0;
                map = new TestMap(name, MapWorkspace.Create(name, 129, recipe));
                test(map);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded)
                    SceneManager.SetActiveScene(previous);
                map?.Close();
                AssetDatabase.DeleteAsset($"{MapWorkspace.MapsFolder}/{name}");
            }
        }

        /// <summary>Gives <paramref name="test"/> a fresh map name for map_create and removes that map afterwards.</summary>
        public static void WithCommandMap(string prefix, Action<string> test)
        {
            string name = $"{prefix}-{Guid.NewGuid():N}";
            Scene original = SceneManager.GetActiveScene();
            try
            {
                test(name);
            }
            finally
            {
                CloseCommandMap(original, name);
            }
        }

        /// <summary>Makes <paramref name="original"/> active again, closes the map created as <paramref name="name"/> and deletes it.</summary>
        public static void CloseCommandMap(Scene original, string name)
        {
            string path = $"{MapWorkspace.MapsFolder}/{name}/{name}.unity";
            if (original.IsValid() && original.isLoaded)
                SceneManager.SetActiveScene(original);
            var scene = SceneManager.GetSceneByPath(path);
            if (scene.isLoaded)
                EditorSceneManager.CloseScene(scene, true);
            AssetDatabase.DeleteAsset($"{MapWorkspace.MapsFolder}/{name}");
        }

        /// <summary>
        /// Through map_* commands on the active map: hills with a flat valley, a road strip, the mining village palette
        /// with its three houses side by side at z 62, and a foliage exclusion over the village. Returns the placement IDs.
        /// </summary>
        public static string[] BuildMiningVillage()
        {
            MapPipelineCommands.GenerateHeights(amplitude: 6, flatHeight: 10, z: 0, depth: 0.72f);
            MapPipelineCommands.PaintSurface(3, 0.35f, 0.33f, 0.30f, 0.15f);
            MapPipelineCommands.PaintSurface(3, 0.48f, 0, 0.04f, 0.38f);
            MapPipelineCommands.SetPalette("mining_village");
            var entries = (Array)MapPipelineCommands.SearchPrefabs("worn wooden mining");
            Assert.That(entries.Length, Is.EqualTo(3));
            float[] x = { 48, 64, 80 };
            var placements = new string[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                string entry = Read<string>(entries.GetValue(i), "id");
                var check = MapPipelineCommands.PreviewPlacement(entry, x[i], 62, 180);
                Assert.That(Read<bool>(check, "canPlace"), Is.True, Read<string>(check, "Message"));
                placements[i] = Read<string>(MapPipelineCommands.PlacePrefab(entry, x[i], 62, 180), "id");
            }
            MapPipelineCommands.ExcludeFoliage(39, 0, 50, 60);
            return placements;
        }

        /// <summary>A public property or field of a command result.</summary>
        public static T Read<T>(object result, string member)
        {
            var type = result.GetType();
            var property = type.GetProperty(member);
            if (property != null)
                return (T)property.GetValue(result);
            var field = type.GetField(member);
            if (field != null)
                return (T)field.GetValue(result);
            throw new ArgumentException($"{type.Name} has no member '{member}'.");
        }
    }
}
