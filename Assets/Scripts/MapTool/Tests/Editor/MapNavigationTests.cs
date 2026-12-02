using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace PWTA.MapTool
{
    public sealed class MapNavigationTests
    {
        [Test]
        public void BakesTerrainAndMasksAndRestoresReroutedPathOnReopen()
        {
            MapTestMaps.WithFlatMap("NavigationTest", f =>
            {
                var map = f.Map;
                f.Data.SetHoles(14, 25, new bool[,] { { false } });
                f.Data.SetHeights(9, 29, new float[,] { { 0.4f, 0.4f }, { 0.4f, 0.4f } });

                var obstacle = new GameObject("Rotated obstacle");
                obstacle.transform.SetParent(map.transform);
                obstacle.transform.SetPositionAndRotation(new Vector3(20.25f, 0, 10.25f), Quaternion.Euler(0, 90, 0));
                var entry = new MapPrefabEntry();
                entry.settings.footprintXZ = new Rect(-2, -0.4f, 4, 0.8f);
                obstacle.AddComponent<MapPrefabPlacement>().Initialize("test", null, entry);
                MapNavigationAuthoring.AddManualBlock(map, new Rect(30, 11, 2, 2));

                var grid = MapNavigationAuthoring.Bake(map);
                var view = grid.GetView(null);
                var start = new Vector3(16.25f, 0, 10.25f);
                var end = new Vector3(24.25f, 0, 10.25f);
                var path = new List<Vector3>();
                Assert.That(grid.BlockAt(null, new Vector3(20.25f, 0, 11.75f)), Is.EqualTo(NavigationBlock.Prefab));
                Assert.That(grid.BlockAt(null, new Vector3(21.75f, 0, 10.25f)), Is.EqualTo(NavigationBlock.None));
                Assert.That(grid.BlockAt(null, new Vector3(14.25f, 0, 25.25f)), Is.EqualTo(NavigationBlock.Hole));
                Assert.That(grid.BlockAt(null, new Vector3(25.25f, 0, 14.25f)), Is.EqualTo(NavigationBlock.None));
                Assert.That(grid.BlockAt(null, new Vector3(30.25f, 0, 11.25f)), Is.EqualTo(NavigationBlock.Manual));
                Assert.That(view.Reason(0, 0), Is.EqualTo(NavigationBlock.Boundary));
                // The raised 2 x 2 patch is a step too high to climb.
                Assert.That(view.CanStep(18, 56, 1), Is.False);
                Assert.That(view.Reason(18, 56), Is.EqualTo(NavigationBlock.None));
                Assert.That(view.Reason(18, 57), Is.EqualTo(NavigationBlock.None));
                Assert.That(view.StepLimited(18, 56), Is.True);
                Assert.That(grid.TryFindPath(null, start, end, path), Is.True);
                // Diagonal steps can keep the cell count, so measure the detour in meters (straight line: 8 m).
                float detour = 0;
                for (int i = 1; i < path.Count; i++)
                    detour += Vector3.Distance(new Vector3(path[i - 1].x, 0, path[i - 1].z), new Vector3(path[i].x, 0, path[i].z));
                Assert.That(detour, Is.GreaterThan(8.01f));
                Assert.That(path.TrueForAll(point => grid.BlockAt(null, point) == NavigationBlock.None), Is.True);
                Assert.That(grid.TryFindPath(null, start, obstacle.transform.position, path), Is.False);
                Assert.That(path, Is.Empty);

                obstacle.transform.position = new Vector3(20.25f, 0, 40.25f);
                grid = MapNavigationAuthoring.Bake(map);
                Assert.That(grid.BlockAt(null, new Vector3(20.25f, 0, 10.25f)), Is.EqualTo(NavigationBlock.None));
                Assert.That(grid.BlockAt(null, obstacle.transform.position), Is.EqualTo(NavigationBlock.Prefab));
                Assert.That(grid.TryFindPath(null, start, end, path), Is.True);
                Assert.That(path.Count, Is.EqualTo(17));
                for (int i = 1; i < path.Count; i++)
                    Assert.That(Vector2.Distance(new Vector2(path[i - 1].x, path[i - 1].z),
                        new Vector2(path[i].x, path[i].z)), Is.EqualTo(0.5f));

                f.Reopen(grid);
                var navigation = f.Navigation;
                Assert.That(navigation.manualBlocksXZ.Count, Is.EqualTo(1));
                Assert.That(navigation.TryFindPath(null, start, end, path), Is.True);
                Assert.That(path.Count, Is.EqualTo(17));
            });
        }
    }
}
