using System;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    public sealed class MapPrefabPlacementTests
    {
        [Test]
        public void SearchCheckPlaceAndReopenLinkedPrefabs()
        {
            string name = $"PlacementTest-{Guid.NewGuid():N}";
            string folder = $"{MapWorkspace.MapsFolder}/{name}";
            Scene original = SceneManager.GetActiveScene();
            Scene scene = default;
            try
            {
                var recipe = TerrainHeightRecipe.Default;
                recipe.amplitude = 0;
                string scenePath = MapWorkspace.Create(name, 129, recipe);
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                MapTerrainRoot map = MapWorkspace.ActiveMap;

                string prefabPath = $"{folder}/House.prefab";
                var source = new GameObject("Wooden house");
                GameObject prefab;
                try
                {
                    prefab = PrefabUtility.SaveAsPrefabAsset(source, prefabPath);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(source);
                }
                var palette = ScriptableObject.CreateInstance<MapPrefabPalette>();
                var settings = MapPrefabSettings.Default;
                settings.footprintXZ = new Rect(-2, -1.5f, 4, 3);
                settings.maximumSlope = 12;
                settings.minimumSpacing = 1;
                settings.hasEntrance = true;
                settings.entranceLocalPosition = new Vector3(0, 0, 2);
                var entry = new MapPrefabEntry
                {
                    prefab = prefab,
                    tags = new[] { "낡은", "목조", "wooden", "mining" },
                    settings = settings
                };
                palette.Add(entry);
                palette.Add(new MapPrefabEntry { label = "Stone house", prefab = prefab, tags = new[] { "stone" } });
                AssetDatabase.CreateAsset(palette, $"{folder}/Palette.asset");
                MapPrefabAuthoring.SetPalette(map, palette);
                Assert.That(MapPrefabAuthoring.Search(palette, "낡은 목조"), Is.EqualTo(new[] { entry }));
                Assert.That(MapPrefabAuthoring.Search(palette, "WOODEN, mining"), Is.EqualTo(new[] { entry }));
                Assert.That(MapPrefabAuthoring.Search(palette, "wooden stone"), Is.Empty);
                Assert.That(palette.Entries[0].Id, Is.Not.EqualTo(palette.Entries[1].Id));

                Assert.That(MapPrefabAuthoring.Preview(map, entry.Id, Vector3.zero, 30).Failure,
                    Is.EqualTo(MapPlacementFailure.OutsideTerrain));
                TerrainData terrain = map.Terrain.terrainData;
                terrain.SetHoles(19, 19, new bool[,] { { false } });
                Assert.That(MapPrefabAuthoring.Preview(map, entry.Id, new Vector3(20, 0, 20), 0).Failure,
                    Is.EqualTo(MapPlacementFailure.TerrainHole));
                terrain.SetHoles(19, 19, new bool[,] { { true } });
                terrain.SetHeights(78, 79, new float[,] { { 0, 0, 1, 1 }, { 0, 0, 1, 1 }, { 0, 0, 1, 1 } });
                Assert.That(MapPrefabAuthoring.Preview(map, entry.Id, new Vector3(80, 0, 80), 0).Failure,
                    Is.EqualTo(MapPlacementFailure.TooSteep));

                var first = MapPrefabAuthoring.Place(map, entry.Id, new Vector3(20, 0, 20), 90);
                Assert.That(first.transform.position.y, Is.EqualTo(recipe.baseHeight).Within(0.002f));
                Assert.That(first.EntrancePosition.x, Is.EqualTo(22).Within(0.001f));
                Assert.That(first.EntranceForward.x, Is.EqualTo(1).Within(0.001f));
                Assert.That(MapPrefabAuthoring.Preview(map, entry.Id, new Vector3(23, 0, 20), 45).Failure,
                    Is.EqualTo(MapPlacementFailure.Overlap));
                var second = MapPrefabAuthoring.Place(map, entry.Id, new Vector3(26, 0, 20), 0);
                var third = MapPrefabAuthoring.Place(map, entry.Id, new Vector3(32, 0, 20), 0);
                Assert.That(second.Id, Is.Not.EqualTo(third.Id));
                MapPrefabAuthoring.Move(map, third, new Vector3(36, 0, 24), 45);
                Assert.That(third.transform.position.x, Is.EqualTo(36));
                MapPrefabAuthoring.SetLocked(map, first, true);
                Assert.That(MapPrefabAuthoring.PreviewMove(map, first, new Vector3(40, 0, 40), 0).Failure,
                    Is.EqualTo(MapPlacementFailure.Locked));
                Assert.Throws<InvalidOperationException>(() => MapPrefabAuthoring.Remove(map, first));

                string firstId = first.Id;
                string entryId = entry.Id;
                MapWorkspace.Save(map);
                EditorSceneManager.CloseScene(scene, true);
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                map = MapWorkspace.ActiveMap;
                var placements = map.GetComponentsInChildren<MapPrefabPlacement>();
                Assert.That(placements, Has.Length.EqualTo(3));
                var reopened = Array.Find(placements, placement => placement.Id == firstId);
                Assert.That(reopened, Is.Not.Null);
                Assert.That(reopened.EntryId, Is.EqualTo(entryId));
                Assert.That(reopened.Locked, Is.True);
                Assert.That(reopened.EntrancePosition.x, Is.EqualTo(22).Within(0.001f));
                Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(reopened.gameObject),
                    Is.EqualTo(prefabPath));
            }
            finally
            {
                if (original.IsValid() && original.isLoaded)
                    SceneManager.SetActiveScene(original);
                if (scene.IsValid() && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
                AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}
