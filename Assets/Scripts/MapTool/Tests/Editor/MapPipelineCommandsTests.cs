using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using static PWTA.MapTool.MapTestMaps;

namespace PWTA.MapTool
{
    public sealed class MapPipelineCommandsTests
    {
        [Test]
        public void CreatesAndValidatesMiningVillageUsingMapCommands()
        {
            WithCommandMap("McpVillage", name =>
            {
                string path = $"{MapWorkspace.MapsFolder}/{name}/{name}.unity";
                MapPipelineCommands.Create(name, 257, 397);
                string[] placements = BuildMiningVillage();
                Assert.That(placements, Is.Unique);
                MapPipelineCommands.SetAtmosphere("overcast", 0.018f);
                string mapId = MapWorkspace.ActiveMap.MapId;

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
                    Assert.That(navigation.TryFindPath(null, new Vector3(64, 0, 3.2f), placement.EntrancePosition, route), Is.True);
                    Assert.That(route.TrueForAll(point => foliage.exclusionZonesXZ[0].Contains(new Vector2(point.x, point.z))), Is.True);
                }
                Assert.That(foliage.Baked[0].instances.Exists(instance =>
                    foliage.exclusionZonesXZ[0].Contains(new Vector2(instance.position.x, instance.position.z))), Is.False);
                Assert.That(Read<int>(MapPipelineCommands.Capture("navigation", 256), "width"), Is.EqualTo(256));

                Undo.IncrementCurrentGroup();
                int maskGroup = Undo.GetCurrentGroup();
                MapPipelineCommands.AddNavigationMask(63, 2, 2, 3);
                MapPipelineCommands.BakeNavigation();
                var blocked = MapPipelineCommands.FindRoute(64, 3.2f, 64, 50);
                Assert.That(Read<string>(blocked, "reason"), Is.EqualTo("StartBlocked"));
                Assert.That(Read<string>(blocked, "startMask"), Is.EqualTo("Manual"));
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
            });
        }

        private static void AssertConnections()
        {
            var result = MapPipelineCommands.CheckConnections();
            Assert.That(Read<int>(result, "total"), Is.EqualTo(4));
            Assert.That(Read<int>(result, "reachable"), Is.EqualTo(4));
        }
    }
}
