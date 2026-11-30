using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    public sealed class MapFoliageTests
    {
        [Test]
        public void RegenerationKeepsManualEditsAndOtherRegionsAfterLayerReorder()
        {
            string name = $"FoliageTest-{Guid.NewGuid():N}";
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = default;
            try
            {
                var recipe = TerrainHeightRecipe.Default;
                recipe.amplitude = 0;
                string path = MapWorkspace.Create(name, 129, recipe);
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                var map = MapWorkspace.ActiveMap;
                var data = map.Terrain.terrainData;
                GameObject source = GameObject.CreatePrimitive(PrimitiveType.Cube);
                GameObject prefab;
                try
                {
                    prefab = PrefabUtility.SaveAsPrefabAsset(source, $"{MapWorkspace.MapsFolder}/{name}/Test.prefab");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(source);
                }
                var palette = ScriptableObject.CreateInstance<MapPrefabPalette>();
                var entry = new MapPrefabEntry { prefab = prefab };
                entry.settings.foliageExclusion = 2;
                palette.Add(entry);
                AssetDatabase.CreateAsset(palette, $"{MapWorkspace.MapsFolder}/{name}/Palette.asset");
                MapPrefabAuthoring.SetPalette(map, palette);
                MapPrefabAuthoring.Place(map, entry.Id, new Vector3(20, 0, 70), 45);

                var grass = data.terrainLayers[0];
                var north = new MapFoliageRegion { label = "North", normalizedBounds = new Rect(0, 0.5f, 1, 0.5f),
                    prefab = prefab, surface = grass, minimumSpacing = 3, density = 0.35f };
                var south = new MapFoliageRegion { label = "South", normalizedBounds = new Rect(0, 0, 1, 0.5f),
                    prefab = prefab, surface = grass, minimumSpacing = 3 };
                MapFoliageAuthoring.AddRegion(map, north);
                MapFoliageAuthoring.AddRegion(map, south);
                var layer = map.GetComponent<MapFoliageLayer>();
                var manual = new MapFoliageInstance { prefab = prefab, position = new Vector3(64, 8, 72), scale = 1 };
                MapFoliageAuthoring.AddManual(map, new[] { manual });
                var road = new Rect(61, 0, 6, 128);
                MapFoliageAuthoring.Exclude(map, road);
                MapFoliageAuthoring.Generate(map, layer, south);
                MapFoliageAuthoring.Generate(map, layer, north);
                var originalNorth = layer.Baked.Single(batch => batch.regionId == north.Id).instances.ToArray();
                var originalSouth = layer.Baked.Single(batch => batch.regionId == south.Id).instances.ToArray();
                Assert.That(originalNorth.Length, Is.GreaterThan(0));
                Assert.That(originalSouth.Length, Is.GreaterThan(0));
                Assert.That(MapFoliageAuthoring.Preview(map, layer, north), Is.EqualTo(originalNorth));

                TerrainLayer[] reordered = data.terrainLayers.Reverse().ToArray();
                data.terrainLayers = reordered;
                var weights = new float[data.alphamapHeight, data.alphamapWidth, reordered.Length];
                for (int z = 0; z < data.alphamapHeight; z++)
                    for (int x = 0; x < data.alphamapWidth; x++)
                        weights[z, x, 3] = 1;
                data.SetAlphamaps(0, 0, weights);
                Assert.That(MapFoliageAuthoring.Preview(map, layer, north), Is.EqualTo(originalNorth));

                north.density = 1;
                Assert.That(MapFoliageAuthoring.Generate(map, layer, north), Is.GreaterThan(originalNorth.Length));
                Assert.That(layer.Baked.Single(batch => batch.regionId == south.Id).instances, Is.EqualTo(originalSouth));
                Assert.That(layer.Manual, Is.EqualTo(new[] { manual }));
                foreach (var batch in layer.Baked)
                    foreach (var instance in batch.instances)
                    {
                        var point = new Vector2(instance.position.x, instance.position.z);
                        Assert.That(road.Contains(point), Is.False);
                        Assert.That(Vector2.Distance(point, new Vector2(20, 70)), Is.GreaterThanOrEqualTo(2.9f));
                    }
                MapWorkspace.Save(map);
                EditorSceneManager.CloseScene(scene, true);
                scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                var restored = MapWorkspace.ActiveMap.GetComponent<MapFoliageLayer>();
                Assert.That(restored.Manual, Is.EqualTo(new[] { manual }));
                Assert.That(restored.exclusionZonesXZ, Is.EqualTo(new[] { road }));
                Assert.That(restored.Baked.Single(batch => batch.regionId == south.Id).instances, Is.EqualTo(originalSouth));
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
    }
}
