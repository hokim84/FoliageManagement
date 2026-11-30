using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    public sealed class MapPlayTesterTests
    {
        [Test]
        public void GridMovesStayOffBlockedCellsAndSmoothedRoutesRemainTraversable()
        {
            WithFlatMap(map =>
            {
                // A wall from z 5 to 35 with open ground around both ends.
                MapNavigationAuthoring.AddManualBlock(map, new Rect(20, 5, 2, 30));
                var grid = MapNavigationAuthoring.Bake(map);
                var west = new Vector3(10, 0, 20.1f);
                var east = new Vector3(30, 0, 20.1f);

                Assert.That(grid.CanTraverse(west, east), Is.False, "a straight move must not cross the wall");
                Assert.That(grid.CanTraverse(west, new Vector3(10, 0, 30)), Is.True);
                Assert.That(grid.CanTraverse(new Vector3(21, 0, 20), west), Is.False, "a move cannot start inside a blocked cell");

                var path = new List<Vector3>();
                Assert.That(grid.TryFindPath(west, east, path), Is.True);
                int cells = path.Count;
                Vector3 end = path[path.Count - 1];
                grid.Smooth(west, path);
                Assert.That(path.Count, Is.LessThan(cells / 4), "smoothing should collapse the staircase");
                Assert.That(path[path.Count - 1], Is.EqualTo(end));
                Vector3 previous = west;
                foreach (Vector3 point in path)
                {
                    Assert.That(grid.CanTraverse(previous, point), Is.True, $"segment {previous} → {point}");
                    previous = point;
                }

                Assert.That(grid.TryFindOpenCell(new Vector3(21, 0, 20), 4, out Vector3 open), Is.True);
                Assert.That(grid.IsWalkable(open), Is.True);
                // The wall is widened by the agent radius, so the nearest open cell sits just past that margin.
                Assert.That(Mathf.Abs(open.x - 21), Is.LessThanOrEqualTo(2.5f));
                float towardWall = open.x < 21 ? grid.CellSize : -grid.CellSize;
                Assert.That(grid.IsWalkable(open + new Vector3(towardWall, 0, 0)), Is.False, "it is the first open cell beside the wall");

                var probe = new Vector3(40.3f, 0, 40.7f);
                float terrainHeight = map.Terrain.SampleHeight(probe) + map.Terrain.GetPosition().y;
                Assert.That(grid.SampleHeight(probe), Is.EqualTo(terrainHeight).Within(0.05f));
            });
        }

        [Test]
        public void AddPlayTesterStartsAtTheEntranceAndUpdatesInPlace()
        {
            WithFlatMap(map =>
            {
                MapPipelineCommands.SetRouteLandmarks(40, 6, 40, 60);
                MapPipelineCommands.AddPlayTester();
                var tester = map.GetComponentInChildren<MapPlayTester>();
                Assert.That(tester, Is.Not.Null);
                Assert.That(tester.transform.position.x, Is.EqualTo(40).Within(1e-4f));
                Assert.That(tester.transform.position.z, Is.EqualTo(6).Within(1e-4f));
                Assert.That(tester.Body, Is.EqualTo(MapPlayTester.BodyKind.Character));
                Assert.That(Mathf.DeltaAngle(tester.transform.eulerAngles.y, 0), Is.EqualTo(0).Within(0.01f), "faces the plaza");

                MapPipelineCommands.AddPlayTester("vehicle", 50, 20);
                Assert.That(map.GetComponentsInChildren<MapPlayTester>().Length, Is.EqualTo(1));
                Assert.That(tester.Body, Is.EqualTo(MapPlayTester.BodyKind.Vehicle));
                Assert.That(tester.transform.position.x, Is.EqualTo(50).Within(1e-4f));
                Assert.Throws<ArgumentException>(() => MapPipelineCommands.AddPlayTester("boat"));
                Assert.Throws<ArgumentException>(() => MapPipelineCommands.AddPlayTester("character", 500, 20));
            });
        }

        private static void WithFlatMap(Action<MapTerrainRoot> test)
        {
            string name = $"PlayTesterTest-{Guid.NewGuid():N}";
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = default;
            try
            {
                var recipe = TerrainHeightRecipe.Default;
                recipe.amplitude = 0;
                string scenePath = MapWorkspace.Create(name, 129, recipe);
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
                SceneManager.SetActiveScene(scene);
                test(MapWorkspace.ActiveMap);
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
