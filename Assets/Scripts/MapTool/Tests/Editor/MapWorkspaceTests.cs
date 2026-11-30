using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    public sealed class MapWorkspaceTests
    {
        [Test]
        public void MapsKeepIndependentTerrainAndRoundTripEdits()
        {
            string suffix = Guid.NewGuid().ToString("N")[..10];
            string firstName = $"MapTest-{suffix}-A";
            string secondName = $"MapTest-{suffix}-B";
            Scene previous = SceneManager.GetActiveScene();
            Scene first = default;
            Scene second = default;
            string raw = Path.GetTempFileName();
            try
            {
                var recipe = TerrainHeightRecipe.Default;
                string firstPath = MapWorkspace.Create(firstName, 129, recipe);
                string secondPath = MapWorkspace.Create(secondName, 129, recipe);
                Assert.Throws<IOException>(() => MapWorkspace.Create(firstName, 129, recipe));

                first = EditorSceneManager.OpenScene(firstPath, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(first);
                var firstMap = MapWorkspace.ActiveMap;
                TerrainData firstData = firstMap.Terrain.terrainData;
                string firstId = firstMap.MapId;

                second = EditorSceneManager.OpenScene(secondPath, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(second);
                var secondMap = MapWorkspace.ActiveMap;
                TerrainData secondData = secondMap.Terrain.terrainData;
                Assert.That(firstData, Is.Not.SameAs(secondData));
                Assert.That(firstMap.MapId, Is.Not.EqualTo(secondMap.MapId));
                float originalHeight = secondData.GetHeight(64, 64);
                Assert.That(firstData.GetHeight(64, 64), Is.EqualTo(originalHeight));

                SceneManager.SetActiveScene(first);
                recipe.seed = 41;
                recipe.useFlatRegion = true;
                recipe.flatRegion.heightMeters = 12;
                MapWorkspace.GenerateHeights(firstMap, recipe);
                Assert.That(firstData.GetHeight(64, 64), Is.EqualTo(12).Within(0.002f));
                Undo.PerformUndo();
                Assert.That(firstData.GetHeight(64, 64), Is.EqualTo(originalHeight));
                Assert.That(firstMap.Recipe.seed, Is.EqualTo(TerrainHeightRecipe.Default.seed));
                Undo.PerformRedo();
                Assert.That(firstData.GetHeight(64, 64), Is.EqualTo(12).Within(0.002f));
                Assert.That(firstMap.Recipe.seed, Is.EqualTo(41));

                File.WriteAllBytes(raw, new byte[129 * 129 * 2]);
                MapWorkspace.ImportRaw(firstMap, raw, false, false, 16, 32);
                Assert.That(firstData.GetHeight(64, 64), Is.EqualTo(16).Within(0.002f));
                float[,,] paint = { { { 0, 0, 1, 0 } } };
                firstData.SetAlphamaps(64, 64, paint);
                Assert.That(secondData.GetAlphamaps(64, 64, 1, 1)[0, 0, 0], Is.EqualTo(1));
                MapWorkspace.Save(firstMap);

                EditorSceneManager.CloseScene(first, true);
                AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(firstData),
                    ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                first = EditorSceneManager.OpenScene(firstPath, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(first);
                var reopened = MapWorkspace.ActiveMap;
                Assert.That(reopened.MapId, Is.EqualTo(firstId));
                Assert.That(reopened.Recipe.seed, Is.EqualTo(41));
                Assert.That(reopened.Terrain.terrainData.GetHeight(64, 64), Is.EqualTo(16).Within(0.002f));
                Assert.That(reopened.Terrain.terrainData.GetAlphamaps(64, 64, 1, 1)[0, 0, 2], Is.EqualTo(1));
                Assert.That(secondData.GetHeight(64, 64), Is.EqualTo(originalHeight));
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded)
                    SceneManager.SetActiveScene(previous);
                if (first.IsValid() && first.isLoaded)
                    EditorSceneManager.CloseScene(first, true);
                if (second.IsValid() && second.isLoaded)
                    EditorSceneManager.CloseScene(second, true);
                AssetDatabase.DeleteAsset($"{MapWorkspace.MapsFolder}/{firstName}");
                AssetDatabase.DeleteAsset($"{MapWorkspace.MapsFolder}/{secondName}");
                File.Delete(raw);
            }
        }
    }
}
