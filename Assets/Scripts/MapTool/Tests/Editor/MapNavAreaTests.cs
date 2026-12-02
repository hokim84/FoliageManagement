using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace PWTA.MapTool
{
    public sealed class MapNavAreaTests
    {
        private sealed class Crate : INaviActor
        {
            public MapNavKind NavKind => MapNavKind.Prop;
            public MapNavShape NavShape => MapNavShape.Box;
            public Vector2 NavHalfExtents { get; set; } = new Vector2(0.5f, 0.5f);
            public float NavHeight => 1.5f;
            public Vector3 NavPosition { get; set; }
            public float NavYaw => 0;
        }

        /// <summary>
        /// A walled 10 m pocket at x/z 35..45. Its east wall has a gap at z 39.2..40.8 that a terrain tree at (44.5, 40)
        /// plugs; with <paramref name="plugged"/> false the gap stays open.
        /// </summary>
        private static MapNavigationGrid BakePocket(TestMap f, bool plugged = true)
        {
            var map = f.Map;
            MapNavigationAuthoring.AddManualBlock(map, new Rect(35, 35, 10, 1));
            MapNavigationAuthoring.AddManualBlock(map, new Rect(35, 44, 10, 1));
            MapNavigationAuthoring.AddManualBlock(map, new Rect(35, 35, 1, 10));
            MapNavigationAuthoring.AddManualBlock(map, new Rect(44, 35, 1, 4.2f));
            MapNavigationAuthoring.AddManualBlock(map, new Rect(44, 40.8f, 1, 4.2f));
            if (plugged)
                f.SetTerrainTrees(f.Prefab("Test Pine", PrimitiveType.Cylinder), f.Tree(44.5f, 40));
            return MapNavigationAuthoring.Bake(map);
        }

        private static int[] Labels(MapNavigationGrid grid, MapNavProfile profile)
        {
            var view = grid.GetLabelledView(profile);
            var labels = new int[grid.Width * grid.Depth];
            for (int z = 0; z < grid.Depth; z++)
                for (int x = 0; x < grid.Width; x++)
                    labels[z * grid.Width + x] = view.Area(x, z);
            return labels;
        }

        [Test]
        public void BakedAreasSeparateTheWalledPocketAndRejectRoutesIntoIt()
        {
            MapTestMaps.WithFlatMap("NavArea", f =>
            {
                var grid = BakePocket(f);
                Vector3 outside = f.At(20.25f, 20.25f), inside = f.At(40.25f, 40.25f);
                foreach (var profile in new[] { f.Character, f.Vehicle })
                {
                    Assert.That(grid.AreasFromBake(profile), Is.True, profile.name);
                    Assert.That(grid.AreaAt(profile, outside), Is.Not.Zero, profile.name);
                    Assert.That(grid.AreConnected(profile, outside, f.At(100.25f, 100.25f)), Is.True, profile.name);
                    Assert.That(grid.AreConnected(profile, outside, inside), Is.False, profile.name);
                    Assert.That(grid.TryFindPath(profile, outside, inside, new List<Vector3>()), Is.False, profile.name);
                }
                Assert.That(grid.AreaAt(f.Character, inside), Is.Not.Zero, "the Character fits inside the pocket");
                Assert.That(grid.AreaAt(f.Character, f.At(44.5f, 40)), Is.Zero, "closed cells have no area");
                Assert.That(grid.AreaSize(f.Character, grid.AreaAt(f.Character, inside)), Is.InRange(150, 250), "about 14 x 14 cells clear of the walls");

                // A profile the bake does not know gets the same answer from a runtime flood fill.
                var character = f.Character.Clone();
                character.coverCost += 1;
                Assert.That(grid.AreasFromBake(character), Is.False);
                Assert.That(Labels(grid, character), Is.EqualTo(Labels(grid, f.Character)));
            });
        }

        [Test]
        public void FellingTheTreeThatSealsThePocketJoinsTheAreasUntilReset()
        {
            MapTestMaps.WithFlatMap("NavArea", f =>
            {
                var grid = BakePocket(f);
                var objects = grid.Objects;
                var character = f.Character;
                Vector3 outside = f.At(20.25f, 20.25f), inside = f.At(40.25f, 40.25f);
                grid.GetLabelledView(character);
                int tree = objects.FindBySourceKey("tree:0");

                objects.SetActive(tree, false);
                Assert.That(grid.AreConnected(character, outside, inside), Is.True);
                Assert.That(grid.AreasFromBake(character), Is.False, "state changed: labels come from a flood fill");
                Assert.That(grid.TryFindPath(character, outside, inside, new List<Vector3>()), Is.True);

                objects.SetActive(tree, true);
                Assert.That(grid.AreConnected(character, outside, inside), Is.False);

                objects.SetActive(tree, false);
                objects.ResetRuntimeState();
                Assert.That(grid.AreConnected(character, outside, inside), Is.False);
                Assert.That(grid.AreasFromBake(character), Is.True, "back to the baked state");
            });
        }

        [Test]
        public void MovingActorsBlockRoutesButDoNotSplitAreas()
        {
            MapTestMaps.WithFlatMap("NavArea", f =>
            {
                var grid = BakePocket(f, plugged: false);
                var character = f.Character;
                Vector3 outside = f.At(20.25f, 20.25f), inside = f.At(40.25f, 40.25f);
                var path = new List<Vector3>();
                Assert.That(grid.AreConnected(character, outside, inside), Is.True);
                Assert.That(grid.TryFindPath(character, outside, inside, path), Is.True);

                var crate = new Crate { NavPosition = f.At(44.5f, 40), NavHalfExtents = new Vector2(0.5f, 0.8f) };
                grid.Objects.UpdatePosition(crate);
                Assert.That(grid.TryFindPath(character, outside, inside, path), Is.False, "the crate fills the gap");
                Assert.That(grid.AreConnected(character, outside, inside), Is.True, "areas ignore moving actors");
                Assert.That(grid.AreasFromBake(character), Is.True, "actors never invalidate the baked labels");

                grid.Objects.RemoveActor(crate);
                Assert.That(grid.TryFindPath(character, outside, inside, path), Is.True);
            });
        }

        [Test]
        public void OpenCellSearchCanStayInTheReachableArea()
        {
            MapTestMaps.WithFlatMap("NavArea", f =>
            {
                var grid = BakePocket(f);
                var character = f.Character;
                Vector3 start = f.At(20.25f, 20.25f), clicked = f.At(43.4f, 40.1f);

                Assert.That(grid.TryFindOpenCell(character, clicked, 4, out Vector3 nearest), Is.True);
                Assert.That(grid.AreConnected(character, start, nearest), Is.False, "the nearest open cell is in the pocket");

                Assert.That(grid.TryFindOpenCell(character, clicked, 4, out Vector3 reachable, start), Is.True);
                Assert.That(grid.AreConnected(character, start, reachable), Is.True);
                Assert.That(reachable.x, Is.GreaterThan(45), "just outside the east wall");
                Assert.That(grid.TryFindOpenCell(character, f.At(40.25f, 40.25f), 2, out _, start), Is.False,
                    "nothing reachable within 2 m of the pocket centre");
            });
        }

        [Test]
        public void PrepareBuildsOnlyTheNamedViews()
        {
            MapTestMaps.WithFlatMap("NavArea", f =>
            {
                var grid = MapNavigationAuthoring.Bake(f.Map);
                grid.ClearViews();
                float spent = f.Navigation.Prepare(new[] { "vehicle", "No Such Profile" });
                Assert.That(spent, Is.GreaterThan(0));
                Assert.That(grid.HasView(f.Vehicle), Is.True);
                Assert.That(grid.HasView(f.Character), Is.False);

                try
                {
                    MapNavigation.PreloadProfiles("Character", "Vehicle", "Character", " ");
                    Assert.That(MapNavigation.RequestedProfiles, Is.EqualTo(new[] { "Character", "Vehicle" }));
                    MapNavigation.PreloadProfiles("Vehicle");
                    Assert.That(MapNavigation.RequestedProfiles, Is.EqualTo(new[] { "Vehicle" }), "a new request replaces the old one");
                }
                finally
                {
                    MapNavigation.ClearPreloadProfiles();
                }
                Assert.That(MapNavigation.RequestedProfiles, Is.Empty);
            });
        }
    }
}
