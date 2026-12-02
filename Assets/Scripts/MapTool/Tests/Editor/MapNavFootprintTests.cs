using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    public sealed class MapNavFootprintTests
    {
        private static MapNavOccupant Only(MapNavigationGrid grid, string label)
        {
            var matches = Enumerable.Range(0, grid.Objects.PartCount).Where(i => grid.Objects.GetPart(i).label == label).ToArray();
            Assert.That(matches.Length, Is.EqualTo(1), label);
            return grid.Objects.GetPart(matches[0]);
        }

        /// <summary>Objects with an outline: the ones some profile is stopped by.</summary>
        private static int BlockingObjects(MapNavigationGrid grid) =>
            Enumerable.Range(0, grid.Objects.Count).Count(id => grid.Objects.Get(id).partCount > 0);

        [Test]
        public void RotatedSlabIsFittedWithARotatedBoxNotItsBoundingBox()
        {
            MapTestMaps.WithFlatMap("NavFp", f =>
            {
                // A 4 x 1 x 0.5 m slab turned 30 degrees inside an unrotated root, standing on the ground.
                var slab = f.EmptyPrefab("Test Slab Rock", go =>
                {
                    var child = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    child.transform.SetParent(go.transform);
                    child.transform.localPosition = new Vector3(0, 0.5f, 0);
                    child.transform.localRotation = Quaternion.Euler(0, 30, 0);
                    child.transform.localScale = new Vector3(4, 1, 0.5f);
                });
                f.Spawn(slab, f.At(60, 60));
                var grid = MapNavigationAuthoring.Bake(f.Map);

                var occupant = Only(grid, "Test Slab Rock");
                Assert.That(occupant.kind, Is.EqualTo(MapNavKind.Rock));
                Assert.That(occupant.shape, Is.EqualTo(MapNavShape.Box));
                Assert.That(occupant.halfExtents.x * occupant.halfExtents.y * 4, Is.EqualTo(2).Within(0.05f), "4 x 0.5 m, not the 3.7 x 2.4 m bounding box");
                Assert.That(occupant.height, Is.EqualTo(1).Within(0.01f));
                var center = new Vector2(60, 60);
                var along = new Vector2(Mathf.Cos(30 * Mathf.Deg2Rad), -Mathf.Sin(30 * Mathf.Deg2Rad));
                var across = new Vector2(-along.y, along.x);
                Assert.That(occupant.Distance(center + along * 1.8f), Is.EqualTo(0).Within(0.01f));
                Assert.That(occupant.Distance(center + across * 1f), Is.EqualTo(0.75f).Within(0.02f), "the bounding box would have contained this point");
            });
        }

        [Test]
        public void ObjectsNoProfileIsStoppedByAreNotRecorded()
        {
            MapTestMaps.WithFlatMap("NavFp", f =>
            {
                // Unit cubes centred on the pivot: the top is 0.5 m above the pivot.
                var rock = f.Prefab("Test Sunk Rock");
                f.Spawn(rock, f.At(30.25f, 30.25f, -0.3f)); // sticks out 0.2 m: below every step
                f.Spawn(rock, f.At(40.25f, 30.25f, -0.2f)); // sticks out 0.3 m: the Vehicle (0.25) stops, the Character (0.35) steps over
                var branch = f.Prefab("Test Branch", edit: go => go.transform.localScale = new Vector3(1.5f, 0.2f, 0.3f));
                f.Spawn(branch, f.At(50.25f, 30.25f)); // 0.1 m above the ground
                var grid = MapNavigationAuthoring.Bake(f.Map, out var summary);

                Assert.That(BlockingObjects(grid), Is.EqualTo(1));
                Assert.That(grid.Objects.Count, Is.EqualTo(3), "objects no profile is stopped by are still listed, without an outline");
                Assert.That(summary.passableObjects, Is.EqualTo(2));
                var found = new List<int>();
                Assert.That(grid.GetPartsAt(f.At(30.25f, 30.25f), found), Is.EqualTo(0));
                Assert.That(grid.GetPartsAt(f.At(50.25f, 30.25f), found), Is.EqualTo(0));
                Assert.That(grid.IsWalkable(f.Vehicle, f.At(30.25f, 30.25f)), Is.True);

                Assert.That(grid.GetPartsAt(f.At(40.25f, 30.25f), found), Is.EqualTo(1));
                Assert.That(grid.Objects.GetPart(found[0]).height, Is.EqualTo(0.3f).Within(0.01f));
                Assert.That(grid.IsWalkable(f.Character, f.At(40.25f, 30.25f)), Is.True);
                Assert.That(grid.BlockAt(f.Vehicle, f.At(40.25f, 30.25f)), Is.EqualTo(NavigationBlock.Obstacle));
            });
        }

        [Test]
        public void FootprintComponentShapesWinAndPassablePrefabsAreLeftOut()
        {
            MapTestMaps.WithFlatMap("NavFp", f =>
            {
                // Two 1 m blocks with a 1 m gap between them, although the cube itself is solid.
                var pair = f.Prefab("Test Twin Boulder", edit: go =>
                {
                    var footprint = go.AddComponent<MapNavFootprint>();
                    footprint.shapes.Add(MapNavFootprintShape.Box(new Vector2(-1, 0), Vector2.one, 0, 1));
                    footprint.shapes.Add(MapNavFootprintShape.Box(new Vector2(1, 0), Vector2.one, 0, 1));
                });
                var passable = f.Prefab("Test Passable Rock", edit: go => go.AddComponent<MapNavFootprint>().mode = MapNavFootprintMode.Passable);
                f.Spawn(pair, f.At(60.25f, 60.25f));
                f.Spawn(passable, f.At(70.25f, 60.25f));
                var grid = MapNavigationAuthoring.Bake(f.Map, out var summary);

                Assert.That(summary.footprintPrefabs, Is.EqualTo(new[] { "Test Twin Boulder" }));
                Assert.That(grid.Objects.PartCount, Is.EqualTo(2), "one part per shape");
                Assert.That(BlockingObjects(grid), Is.EqualTo(1));
                Assert.That(grid.Objects.Count, Is.EqualTo(2), "the passable rock is listed without an outline");
                var near = new List<int>();
                Assert.That(grid.Objects.QueryRadius(f.At(60.25f, 60.25f), 3, near), Is.EqualTo(1), "parts of one object are listed once");
                Assert.That(grid.Objects.ObjectOfPart(1), Is.EqualTo(grid.Objects.ObjectOfPart(0)));

                Assert.That(grid.IsWalkable(f.Character, f.At(60.25f, 60.25f)), Is.True, "the gap between the shapes is open");
                Assert.That(grid.IsWalkable(f.Character, f.At(59.25f, 60.25f)), Is.False);
                Assert.That(grid.IsWalkable(f.Character, f.At(61.25f, 60.25f)), Is.False);
                Assert.That(grid.IsWalkable(f.Vehicle, f.At(70.25f, 60.25f)), Is.True);

                var copy = Object.Instantiate(pair);
                try
                {
                    Assert.That(MapNavFootprintAuthoring.Fit(copy.GetComponent<MapNavFootprint>()), Is.True);
                    var fitted = copy.GetComponent<MapNavFootprint>().shapes.Single();
                    Assert.That(MapNavFootprintFit.Area(fitted), Is.EqualTo(1).Within(0.02f), "the unit cube above 0.25 m");
                }
                finally
                {
                    Object.DestroyImmediate(copy);
                }
            });
        }

        [Test]
        public void PlacedPrefabsUseTheirFootprintInsteadOfThePlacementRectangle()
        {
            MapTestMaps.WithFlatMap("NavFp", f =>
            {
                var well = f.Prefab("Test Well", PrimitiveType.Cylinder, go =>
                    go.AddComponent<MapNavFootprint>().shapes.Add(MapNavFootprintShape.Circle(Vector2.zero, 0.5f, 1)));
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(well, f.Map.transform);
                instance.transform.position = f.At(30.25f, 30.25f);
                var entry = new MapPrefabEntry();
                entry.settings.footprintXZ = new Rect(-3, -3, 6, 6);
                instance.AddComponent<MapPrefabPlacement>().Initialize("well", null, entry);
                var grid = MapNavigationAuthoring.Bake(f.Map);

                var occupant = Only(grid, "Test Well");
                Assert.That(occupant.source, Is.EqualTo(MapNavSource.Placement));
                Assert.That(occupant.shape, Is.EqualTo(MapNavShape.Circle));
                Assert.That(grid.BlockAt(f.Character, f.At(30.25f, 30.25f)), Is.EqualTo(NavigationBlock.Prefab));
                Assert.That(grid.IsWalkable(f.Character, f.At(31.75f, 30.25f)), Is.True, "inside the 6 m rectangle but clear of the well");
            });
        }

        [Test]
        public void PrefabRootScaleCountsForEveryWayOfPlacingIt()
        {
            MapTestMaps.WithFlatMap("NavFp", f =>
            {
                // A unit cube whose prefab root is scaled 2: 2 m wide, its top 1 m above the pivot.
                var rock = f.Prefab("Test Scaled Rock", edit: go => go.transform.localScale = Vector3.one * 2);
                var spawned = f.Spawn(rock, f.At(30, 30));
                Assert.That(spawned.transform.lossyScale, Is.EqualTo(Vector3.one * 2));
                var grid = MapNavigationAuthoring.Bake(f.Map);
                var asObject = Only(grid, "Test Scaled Rock");
                Assert.That(asObject.height, Is.EqualTo(1).Within(0.01f));
                Assert.That(asObject.halfExtents.x, Is.EqualTo(1).Within(0.01f));

                // Baked to a terrain tree it keeps instance scale 1 (Unity applies the root scale), and blocks the same.
                var root = f.Trees;
                root.includePrefabTrees = true;
                MapFoliageTerrainBake.Bake(root);
                Assert.That(f.Data.treeInstances.Single().widthScale, Is.EqualTo(1).Within(1e-4f));
                grid = MapNavigationAuthoring.Bake(f.Map);
                var asTree = Only(grid, "Test Scaled Rock");
                Assert.That(asTree.source, Is.EqualTo(MapNavSource.TerrainTree));
                Assert.That(asTree.height, Is.EqualTo(1).Within(0.01f));
                Assert.That(asTree.halfExtents.x, Is.EqualTo(1).Within(0.01f));
            });
        }

        [Test]
        public void ClearanceMarginWarnsBelowTheSafeValue()
        {
            MapTestMaps.WithFlatMap("NavFp", f =>
            {
                MapNavigationAuthoring.Bake(f.Map, out var summary);
                Assert.That(summary.warnings, Is.Empty);
                var character = f.Character.Clone();
                character.clearanceMargin = 0;
                Assert.That(MapNavigationAuthoring.ClearanceWarnings(new[] { character }, 0.5f), Has.Count.EqualTo(1));
                Assert.That(f.Character.SafeClearanceMargin(0.5f), Is.EqualTo(0.0905f).Within(0.001f));
            });
        }

        [Test]
        public void TerrainTreeHeightScaleSetsTheHeight()
        {
            MapTestMaps.WithFlatMap("NavFp", f =>
            {
                f.SetTerrainTrees(f.Prefab("Test Block Rock"), f.Tree(20.25f, 20.25f, 1, 0.4f), f.Tree(30.25f, 20.25f, 1, 2));
                var grid = MapNavigationAuthoring.Bake(f.Map);

                Assert.That(BlockingObjects(grid), Is.EqualTo(1), "the flattened block (0.2 m) is stepped over: listed without an outline");
                Assert.That(grid.Objects.Count, Is.EqualTo(2));
                Assert.That(Only(grid, "Test Block Rock").height, Is.EqualTo(1).Within(0.01f));
            });
        }

        [Test]
        public void GridKnowsWhenAProfileNeedsObjectsItLeftOut()
        {
            MapTestMaps.WithFlatMap("NavFp", f =>
            {
                var grid = MapNavigationAuthoring.Bake(f.Map);
                Assert.That(grid.Represents(f.Character), Is.True);
                Assert.That(grid.Represents(f.Vehicle), Is.True);

                var crawler = f.Vehicle.Clone();
                crawler.maxStep = 0.1f;
                Assert.That(grid.Represents(crawler), Is.False, "objects between 0.1 and 0.25 m were not recorded");
                var picky = f.Character.Clone();
                picky.blockedBy = MapNavKind.Tree;
                Assert.That(grid.Represents(picky), Is.True);
            });
        }
    }
}
