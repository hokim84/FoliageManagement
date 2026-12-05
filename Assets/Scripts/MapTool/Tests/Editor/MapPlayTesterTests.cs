using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using PWTA.Game;

namespace PWTA.MapTool
{
    public sealed class MapPlayTesterTests
    {
        private static int WorldsIn(MapTerrainRoot map)
        {
            int count = 0;
            foreach (var root in map.gameObject.scene.GetRootGameObjects())
                count += root.GetComponentsInChildren<GameWorld>(true).Length;
            return count;
        }

        [Test]
        public void GridMovesStayOffBlockedCellsAndSmoothedRoutesRemainTraversable()
        {
            MapTestMaps.WithFlatMap("PlayTesterTest", f =>
            {
                var map = f.Map;
                // A wall from z 5 to 35 with open ground around both ends.
                MapNavigationAuthoring.AddManualBlock(map, new Rect(20, 5, 2, 30));
                var grid = MapNavigationAuthoring.Bake(map);
                var west = new Vector3(10, 0, 20.1f);
                var east = new Vector3(30, 0, 20.1f);

                Assert.That(grid.CanTraverse(null, west, east), Is.False, "a straight move must not cross the wall");
                Assert.That(grid.CanTraverse(null, west, new Vector3(10, 0, 30)), Is.True);
                Assert.That(grid.CanTraverse(null, new Vector3(21, 0, 20), west), Is.False, "a move cannot start inside a blocked cell");

                var path = new List<Vector3>();
                Assert.That(grid.TryFindPath(null, west, east, path), Is.True);
                int cells = path.Count;
                Vector3 end = path[path.Count - 1];
                grid.Smooth(null, west, path);
                Assert.That(path.Count, Is.LessThan(cells / 4), "smoothing should collapse the staircase");
                Assert.That(path[path.Count - 1], Is.EqualTo(end));
                Vector3 previous = west;
                foreach (Vector3 point in path)
                {
                    Assert.That(grid.CanTraverse(null, previous, point), Is.True, $"segment {previous} → {point}");
                    previous = point;
                }

                Assert.That(grid.TryFindOpenCell(null, new Vector3(21, 0, 20), 4, out Vector3 open), Is.True);
                Assert.That(grid.IsWalkable(null, open), Is.True);
                // The wall is widened by the radius plus clearance margin, so the nearest open cell sits just past it.
                Assert.That(Mathf.Abs(open.x - 21), Is.LessThanOrEqualTo(2.5f));
                float towardWall = open.x < 21 ? grid.CellSize : -grid.CellSize;
                Assert.That(grid.IsWalkable(null, open + new Vector3(towardWall, 0, 0)), Is.False, "it is the first open cell beside the wall");

                var probe = new Vector3(40.3f, 0, 40.7f);
                float terrainHeight = map.Terrain.SampleHeight(probe) + map.Terrain.GetPosition().y;
                Assert.That(grid.SampleHeight(probe), Is.EqualTo(terrainHeight).Within(0.05f));
            });
        }

        [Test]
        public void AddPlayTesterPlacesAPlayerSpawnPointAtTheEntranceAndMovesItInPlace()
        {
            MapTestMaps.WithFlatMap("PlayTesterTest", f =>
            {
                var map = f.Map;
                // A player placed in the scene (older maps) would keep the point from bringing one: it goes.
                var placed = new GameObject("Placed Player").AddComponent<Player>();
                placed.transform.SetParent(map.transform, false);

                MapPipelineCommands.SetRouteLandmarks(40, 6, 40, 60);
                MapPipelineCommands.AddPlayTester();
                var point = map.GetComponentInChildren<PlayerSpawnPoint>();
                Assert.That(point, Is.Not.Null);
                Assert.That(point.name, Is.EqualTo(MapPlayTestAuthoring.SpawnPointName));
                Assert.That(point.transform.position.x, Is.EqualTo(40).Within(1e-4f));
                Assert.That(point.transform.position.z, Is.EqualTo(6).Within(1e-4f));
                Assert.That(Mathf.DeltaAngle(point.transform.eulerAngles.y, 0), Is.EqualTo(0).Within(0.01f), "faces the plaza");
                Assert.That(point.Prefab, Is.Not.Null, "brings the project's player prefab");
                Assert.That(point.Prefab, Is.SameAs(UnityEditor.AssetDatabase.LoadAssetAtPath<Player>(MapPlayTestAuthoring.PlayerPrefabPath)));
                Assert.That(placed == null, Is.True, "the placed player was removed");
                Assert.That(map.GetComponentsInChildren<Player>(true), Is.Empty, "the player only comes in when Play starts");
                Assert.That(WorldsIn(map), Is.EqualTo(1), "the scene gets a Game World");

                MapPipelineCommands.AddPlayTester(50, 20);
                Assert.That(map.GetComponentsInChildren<PlayerSpawnPoint>().Length, Is.EqualTo(1));
                Assert.That(WorldsIn(map), Is.EqualTo(1), "still one world");
                Assert.That(point.transform.position.x, Is.EqualTo(50).Within(1e-4f));
                Assert.Throws<ArgumentException>(() => MapPipelineCommands.AddPlayTester(500, 20));
            });
        }
    }
}
