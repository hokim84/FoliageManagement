using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    public sealed class MapObjectIndexTests
    {
        /// <summary>Views patched in place must match views built from scratch with the same object state.</summary>
        private static void AssertMatchesFreshViews(MapNavigationGrid grid, params MapNavProfile[] profiles)
        {
            var reasons = new List<byte[]>();
            var edges = new List<byte[]>();
            foreach (var profile in profiles)
            {
                var view = grid.GetView(profile);
                reasons.Add((byte[])view.reasons.Clone());
                edges.Add((byte[])view.edges.Clone());
            }
            grid.ClearViews();
            for (int p = 0; p < profiles.Length; p++)
            {
                var fresh = grid.GetView(profiles[p]);
                Assert.That(reasons[p], Is.EqualTo(fresh.reasons), $"{profiles[p].name}: reasons");
                Assert.That(edges[p], Is.EqualTo(fresh.edges), $"{profiles[p].name}: steps");
            }
        }

        private static MapPrefabPlacement PlaceHouse(TestMap f, Vector3 position)
        {
            var house = f.Prefab("Test House");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(house, f.Map.transform);
            instance.transform.position = position;
            var entry = new MapPrefabEntry();
            entry.settings.footprintXZ = new Rect(-2, -2, 4, 4);
            entry.settings.hasEntrance = true;
            entry.settings.entranceLocalPosition = new Vector3(0, 0, 3);
            var placement = instance.AddComponent<MapPrefabPlacement>();
            placement.Initialize("house", null, entry);
            return placement;
        }

        [Test]
        public void BakeListsEveryObjectWithItsSourceEntranceAndSceneLink()
        {
            MapTestMaps.WithFlatMap("ObjIdx", f =>
            {
                var pine = f.Prefab("Test Pine", PrimitiveType.Cylinder);
                f.SetTerrainTrees(pine, f.Tree(40.25f, 40.25f));
                var treeObject = f.Spawn(pine, f.At(80.25f, 80.25f));
                var pebble = f.Spawn(f.Prefab("Test Pebble"), f.At(20.25f, 20.25f, -0.45f)); // 5 cm above the ground
                var house = PlaceHouse(f, f.At(60.25f, 30.25f));
                var grid = MapNavigationAuthoring.Bake(f.Map);
                var objects = grid.Objects;
                var root = f.Map.GetComponent<MapObjectRoot>();

                Assert.That(objects, Is.Not.Null);
                Assert.That(root.Index, Is.SameAs(objects));
                Assert.That(AssetDatabase.GetAssetPath(objects), Does.EndWith(" Objects.asset"));
                Assert.That(objects.Count, Is.EqualTo(4));

                int tree = objects.FindBySourceKey("tree:0");
                Assert.That(tree, Is.GreaterThanOrEqualTo(0));
                Assert.That(objects.Get(tree).source, Is.EqualTo(MapNavSource.TerrainTree));
                Assert.That(objects.Get(tree).kind, Is.EqualTo(MapNavKind.Tree));
                Assert.That(objects.Get(tree).partCount, Is.EqualTo(1));
                Assert.That(root.Resolve(tree, out int treeIndex), Is.SameAs(f.Map.Terrain));
                Assert.That(treeIndex, Is.EqualTo(0));

                Assert.That(objects.QueryPoint(f.At(80.25f, 80.25f), new List<int>()), Is.EqualTo(1));
                var found = new List<int>();
                objects.QueryPoint(f.At(80.25f, 80.25f), found);
                Assert.That(root.Resolve(found[0], out _), Is.SameAs(treeObject.gameObject));

                int placed = objects.FindBySourceKey(house.Id);
                var record = objects.Get(placed);
                Assert.That(record.source, Is.EqualTo(MapNavSource.Placement));
                Assert.That(record.hasEntrance, Is.True);
                Assert.That(Vector3.Distance(record.entrancePosition, house.EntrancePosition), Is.LessThan(0.01f));
                Assert.That(root.Resolve(placed, out _), Is.SameAs(house.gameObject));

                // The pebble blocks no profile: listed as data, without an outline, found by its pivot.
                Assert.That(objects.QueryRadius(f.At(20.25f, 20.25f), 0.5f, found), Is.EqualTo(1));
                Assert.That(objects.Get(found[0]).partCount, Is.EqualTo(0));
                Assert.That(root.Resolve(found[0], out _), Is.SameAs(pebble.gameObject));
                Assert.That(grid.IsWalkable(f.Character, f.At(20.25f, 20.25f)), Is.True);

                // Nearest first, filtered by kind.
                objects.QueryRadius(f.At(50.25f, 35.25f), 15, found);
                Assert.That(found, Is.EqualTo(new[] { placed, tree }));
                objects.QueryRadius(f.At(50.25f, 35.25f), 15, found, MapNavKind.Tree);
                Assert.That(found, Is.EqualTo(new[] { tree }));
            });
        }

        [Test]
        public void RemovingRestoringAndOpeningObjectsPatchesTheViews()
        {
            MapTestMaps.WithFlatMap("ObjIdx", f =>
            {
                f.SetTerrainTrees(f.Prefab("Test Pine", PrimitiveType.Cylinder), f.Tree(40.25f, 40.25f));
                var house = PlaceHouse(f, f.At(60.25f, 30.25f));
                var grid = MapNavigationAuthoring.Bake(f.Map);
                var objects = grid.Objects;
                var character = f.Character;
                var vehicle = f.Vehicle;
                grid.GetView(character);
                grid.GetView(vehicle);
                int tree = objects.FindBySourceKey("tree:0");
                int placed = objects.FindBySourceKey(house.Id);
                var found = new List<int>();

                // Felled: the trunk's cells reopen and queries skip it unless asked.
                int version = objects.Version;
                objects.SetActive(tree, false);
                Assert.That(objects.Version, Is.GreaterThan(version));
                Assert.That(grid.IsWalkable(character, f.At(40.25f, 40.25f)), Is.True);
                Assert.That(grid.IsWalkable(vehicle, f.At(41.25f, 40.25f)), Is.True);
                Assert.That(objects.QueryRadius(f.At(40.25f, 40.25f), 1, found), Is.EqualTo(0));
                Assert.That(objects.QueryRadius(f.At(40.25f, 40.25f), 1, found, includeInactive: true), Is.EqualTo(1));
                AssertMatchesFreshViews(grid, character, vehicle);

                objects.SetActive(tree, true);
                Assert.That(grid.BlockAt(character, f.At(40.25f, 40.25f)), Is.EqualTo(NavigationBlock.Obstacle));
                AssertMatchesFreshViews(grid, character, vehicle);

                // Opened: still there, but nobody is stopped by it.
                Assert.That(grid.BlockAt(character, f.At(60.25f, 30.25f)), Is.EqualTo(NavigationBlock.Prefab));
                objects.SetBlocks(placed, false);
                Assert.That(objects.GetBlocksOverride(placed), Is.False);
                Assert.That(grid.IsWalkable(character, f.At(60.25f, 30.25f)), Is.True);
                Assert.That(grid.IsWalkable(vehicle, f.At(60.25f, 30.25f)), Is.True);
                Assert.That(objects.QueryPoint(f.At(60.25f, 30.25f), found), Is.EqualTo(1));
                AssertMatchesFreshViews(grid, character, vehicle);

                // A moving actor next to the felled tree, then a reset drops every runtime change.
                objects.SetActive(tree, false);
                objects.UpdatePosition(new CrateActor { NavPosition = f.At(45.25f, 40.25f) });
                objects.ResetRuntimeState();
                Assert.That(objects.ActorCount, Is.EqualTo(0));
                Assert.That(objects.IsActive(tree), Is.True);
                Assert.That(objects.GetBlocksOverride(placed), Is.Null);
                Assert.That(grid.BlockAt(character, f.At(40.25f, 40.25f)), Is.EqualTo(NavigationBlock.Obstacle));
                Assert.That(grid.BlockAt(character, f.At(60.25f, 30.25f)), Is.EqualTo(NavigationBlock.Prefab));
                Assert.That(grid.IsWalkable(character, f.At(45.25f, 40.25f)), Is.True);
            });
        }

        [Test]
        public void MovingActorsAreObjectsWithIdsAboveTheBakedOnes()
        {
            MapTestMaps.WithFlatMap("ObjIdx", f =>
            {
                f.SetTerrainTrees(f.Prefab("Test Pine", PrimitiveType.Cylinder), f.Tree(40.25f, 40.25f));
                var grid = MapNavigationAuthoring.Bake(f.Map);
                var objects = grid.Objects;
                var root = f.Map.GetComponent<MapObjectRoot>();
                var go = new GameObject("Test Cart");
                try
                {
                    var cart = go.AddComponent<MapNavActor>();
                    cart.transform.position = f.At(42.25f, 40.25f);
                    objects.UpdatePosition(cart);
                    int id = objects.IdOf(cart);
                    Assert.That(id, Is.GreaterThanOrEqualTo(objects.Count));
                    Assert.That(objects.IsActor(id), Is.True);
                    Assert.That(objects.Get(id).source, Is.EqualTo(MapNavSource.Actor));
                    Assert.That(objects.Get(id).label, Is.EqualTo("Test Cart"));
                    Assert.That(root.Resolve(id, out _), Is.SameAs(cart));

                    var found = new List<int>();
                    objects.QueryRadius(f.At(43.25f, 40.25f), 3, found);
                    Assert.That(found, Is.EqualTo(new[] { id, objects.FindBySourceKey("tree:0") }), "actor nearest, then the tree");
                    Assert.That(grid.BlockAt(f.Character, f.At(42.25f, 40.25f)), Is.EqualTo(NavigationBlock.Actor));
                }
                finally
                {
                    Object.DestroyImmediate(go);
                }
                Assert.That(objects.ActorCount, Is.EqualTo(0));
                Assert.That(grid.IsWalkable(f.Character, f.At(42.25f, 40.25f)), Is.True);
            });
        }

        private sealed class CrateActor : INaviActor
        {
            public MapNavKind NavKind => MapNavKind.Prop;
            public MapNavShape NavShape => MapNavShape.Box;
            public Vector2 NavHalfExtents => new Vector2(0.5f, 0.5f);
            public float NavHeight => 1.5f;
            public Vector3 NavPosition { get; set; }
            public float NavYaw => 0;
        }
    }
}
