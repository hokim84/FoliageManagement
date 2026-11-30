using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    public sealed class MapPipelineCommandsTests
    {
        [Test]
        public void CreatesAndValidatesMiningVillageUsingMapCommands()
        {
            string name = $"McpVillage-{Guid.NewGuid():N}";
            string path = $"{MapWorkspace.MapsFolder}/{name}/{name}.unity";
            Scene original = SceneManager.GetActiveScene();
            try
            {
                MapPipelineCommands.Create(name, 257, 397);
                MapPipelineCommands.GenerateHeights(amplitude: 6, flatHeight: 10, z: 0, depth: 0.72f);
                MapPipelineCommands.PaintSurface(3, 0.35f, 0.33f, 0.30f, 0.15f);
                MapPipelineCommands.PaintSurface(3, 0.48f, 0, 0.04f, 0.38f);
                MapPipelineCommands.SetFog(0.018f);
                MapPipelineCommands.SetPalette("mining_village");
                var entries = (Array)MapPipelineCommands.SearchPrefabs("worn wooden mining");
                Assert.That(entries.Length, Is.EqualTo(3));
                float[] x = { 48, 64, 80 };
                string[] placements = new string[entries.Length];
                string mapId = MapWorkspace.ActiveMap.MapId;
                for (int i = 0; i < entries.Length; i++)
                {
                    string entry = Read<string>(entries.GetValue(i), "id");
                    var check = MapPipelineCommands.PreviewPlacement(entry, x[i], 62, 180);
                    Assert.That(Read<bool>(check, "canPlace"), Is.True, Read<string>(check, "Message"));
                    placements[i] = Read<string>(MapPipelineCommands.PlacePrefab(entry, x[i], 62, 180), "id");
                }
                Assert.That(placements, Is.Unique);

                MapPipelineCommands.ExcludeFoliage(39, 0, 50, 60);
                var rule = MapPipelineCommands.AddFoliageRegion("Meadow", "meadow_grass", 0, seed: 481);
                string regionId = Read<string>(rule, "id");
                int count = Read<int>(MapPipelineCommands.BakeFoliage(regionId, true), "count");
                Assert.That(count, Is.GreaterThan(0));
                Assert.That(Read<int>(MapPipelineCommands.BakeFoliage(regionId), "count"), Is.EqualTo(count));

                MapPipelineCommands.SetRouteLandmarks(64, 3.2f, 64, 50);
                MapPipelineCommands.BakeNavigation();
                AssertConnections();
                var map = MapWorkspace.ActiveMap;
                var navigation = map.GetComponent<MapNavigation>();
                var foliage = map.GetComponent<MapFoliageLayer>();
                var route = new List<Vector3>();
                foreach (var placement in map.GetComponentsInChildren<MapPrefabPlacement>())
                {
                    Assert.That(PrefabUtility.IsPartOfPrefabInstance(placement.gameObject), Is.True);
                    Assert.That(navigation.TryFindPath(new Vector3(64, 0, 3.2f), placement.EntrancePosition, route), Is.True);
                    Assert.That(route.TrueForAll(point => foliage.exclusionZonesXZ[0].Contains(new Vector2(point.x, point.z))), Is.True);
                }
                Assert.That(foliage.Baked[0].instances.Exists(instance =>
                    foliage.exclusionZonesXZ[0].Contains(new Vector2(instance.position.x, instance.position.z))), Is.False);
                Assert.That(Read<int>(MapPipelineCommands.NavigationImage(), "width"), Is.EqualTo(256));

                Undo.IncrementCurrentGroup();
                int maskGroup = Undo.GetCurrentGroup();
                MapPipelineCommands.AddNavigationMask(63, 2, 2, 3);
                MapPipelineCommands.BakeNavigation();
                var blocked = MapPipelineCommands.FindRoute(64, 3.2f, 64, 50);
                Assert.That(ReadMember<string>(blocked, "reason"), Is.EqualTo("StartBlocked"));
                Assert.That(ReadMember<string>(blocked, "startMask"), Is.EqualTo("Manual"));
                Undo.RevertAllDownToGroup(maskGroup);
                MapPipelineCommands.BakeNavigation();
                AssertConnections();

                MapPipelineCommands.Save();
                EditorSceneManager.CloseScene(SceneManager.GetSceneByPath(path), true);
                var reopened = MapPipelineCommands.Open(path);
                Assert.That(Read<string>(reopened, "mapId"), Is.EqualTo(mapId));
                Assert.That(Read<bool>(reopened, "dirty"), Is.False);
                Assert.That(RenderSettings.fog, Is.True);
                AssertConnections();
            }
            finally
            {
                if (original.IsValid() && original.isLoaded)
                    SceneManager.SetActiveScene(original);
                var scene = SceneManager.GetSceneByPath(path);
                if (scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
                AssetDatabase.DeleteAsset($"{MapWorkspace.MapsFolder}/{name}");
            }
        }

        private static void AssertConnections()
        {
            var result = MapPipelineCommands.CheckConnections();
            Assert.That(Read<int>(result, "total"), Is.EqualTo(4));
            Assert.That(Read<int>(result, "reachable"), Is.EqualTo(4));
        }

        private static T Read<T>(object result, string name) =>
            (T)result.GetType().GetProperty(name).GetValue(result);

        private static T ReadMember<T>(object result, string name) =>
            (T)result.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public).GetValue(result);
    }
}
