using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    public sealed class MapNavigationTests
    {
        [Test]
        public void BakesTerrainAndMasksAndRestoresReroutedPathOnReopen()
        {
            string name = $"NavigationTest-{Guid.NewGuid():N}";
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = default;
            try
            {
                var recipe = TerrainHeightRecipe.Default;
                recipe.amplitude = 0;
                string scenePath = MapWorkspace.Create(name, 129, recipe);
                scene = Open(scenePath);
                var map = MapWorkspace.ActiveMap;
                var data = map.Terrain.terrainData;
                data.SetHoles(14, 25, new bool[,] { { false } });
                data.SetHeights(9, 29, new float[,] { { 0.4f, 0.4f }, { 0.4f, 0.4f } });

                var obstacle = new GameObject("Rotated obstacle");
                obstacle.transform.SetParent(map.transform);
                obstacle.transform.SetPositionAndRotation(new Vector3(20.25f, 0, 10.25f), Quaternion.Euler(0, 90, 0));
                var entry = new MapPrefabEntry();
                entry.settings.footprintXZ = new Rect(-2, -0.4f, 4, 0.8f);
                obstacle.AddComponent<MapPrefabPlacement>().Initialize("test", null, entry);
                MapNavigationAuthoring.AddManualBlock(map, new Rect(30, 11, 2, 2));

                var grid = MapNavigationAuthoring.Bake(map);
                var start = new Vector3(16.25f, 0, 10.25f);
                var end = new Vector3(24.25f, 0, 10.25f);
                var path = new List<Vector3>();
                Assert.That(grid.BlockAt(new Vector3(20.25f, 0, 11.75f)), Is.EqualTo(NavigationBlock.Prefab));
                Assert.That(grid.BlockAt(new Vector3(21.75f, 0, 10.25f)), Is.EqualTo(NavigationBlock.None));
                Assert.That(grid.BlockAt(new Vector3(14.25f, 0, 25.25f)), Is.EqualTo(NavigationBlock.Hole));
                Assert.That(grid.BlockAt(new Vector3(25.25f, 0, 14.25f)), Is.EqualTo(NavigationBlock.None));
                Assert.That(grid.BlockAt(new Vector3(30.25f, 0, 11.25f)), Is.EqualTo(NavigationBlock.Manual));
                Assert.That(grid.BlockAt(0, 0), Is.EqualTo(NavigationBlock.Boundary));
                Assert.That(grid.CanStep(18, 56, 1), Is.False);
                Assert.That(grid.BlockAt(18, 56), Is.EqualTo(NavigationBlock.None));
                Assert.That(grid.BlockAt(18, 57), Is.EqualTo(NavigationBlock.None));
                Assert.That(grid.TryFindPath(start, end, path), Is.True);
                Assert.That(path.Count, Is.GreaterThan(17));
                Assert.That(path.TrueForAll(point => grid.BlockAt(point) == NavigationBlock.None), Is.True);
                Assert.That(grid.TryFindPath(start, obstacle.transform.position, path), Is.False);
                Assert.That(path, Is.Empty);

                obstacle.transform.position = new Vector3(20.25f, 0, 40.25f);
                grid = MapNavigationAuthoring.Bake(map);
                Assert.That(grid.BlockAt(new Vector3(20.25f, 0, 10.25f)), Is.EqualTo(NavigationBlock.None));
                Assert.That(grid.BlockAt(obstacle.transform.position), Is.EqualTo(NavigationBlock.Prefab));
                Assert.That(grid.TryFindPath(start, end, path), Is.True);
                Assert.That(path.Count, Is.EqualTo(17));
                for (int i = 1; i < path.Count; i++)
                    Assert.That(Vector2.Distance(new Vector2(path[i - 1].x, path[i - 1].z),
                        new Vector2(path[i].x, path[i].z)), Is.EqualTo(0.5f));

                MapWorkspace.Save(map);
                string assetPath = AssetDatabase.GetAssetPath(grid);
                EditorSceneManager.CloseScene(scene, true);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                scene = Open(scenePath);
                var navigation = MapWorkspace.ActiveMap.GetComponent<MapNavigation>();
                Assert.That(navigation.manualBlocksXZ.Count, Is.EqualTo(1));
                Assert.That(navigation.TryFindPath(start, end, path), Is.True);
                Assert.That(path.Count, Is.EqualTo(17));
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded)
                    SceneManager.SetActiveScene(previous);
                if (scene.IsValid() && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
                AssetDatabase.DeleteAsset($"{MapWorkspace.MapsFolder}/{name}");
            }
        }

        private static Scene Open(string path)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            return scene;
        }
    }
}
