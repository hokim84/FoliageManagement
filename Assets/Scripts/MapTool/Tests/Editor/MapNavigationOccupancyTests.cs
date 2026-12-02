using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace PWTA.MapTool
{
    public sealed class MapNavigationOccupancyTests
    {
        [Test]
        public void TreesWithCollidersBlockEachProfileByItsOwnRadius()
        {
            MapTestMaps.WithFlatMap("NavOcc", f =>
            {
                // A cylinder primitive has a vertical capsule collider of radius 0.5.
                var pine = f.Prefab("Test Pine", PrimitiveType.Cylinder);
                f.SetTerrainTrees(pine, f.Tree(40.25f, 40.25f));
                var treeObject = f.Spawn(pine, f.At(80.25f, 80.25f));
                var grid = MapNavigationAuthoring.Bake(f.Map);
                var character = f.Character;
                var vehicle = f.Vehicle;

                var found = new List<int>();
                Assert.That(grid.GetPartsAt(f.At(40.25f, 40.25f), found), Is.EqualTo(1));
                var tree = grid.Objects.GetPart(found[0]);
                var root = f.Map.GetComponent<MapObjectRoot>();
                Assert.That(tree.kind, Is.EqualTo(MapNavKind.Tree));
                Assert.That(tree.source, Is.EqualTo(MapNavSource.TerrainTree));
                Assert.That(tree.shape, Is.EqualTo(MapNavShape.Circle));
                Assert.That(tree.Radius, Is.EqualTo(0.5f).Within(0.01f));
                Assert.That(root.Resolve(grid.Objects.ObjectOfPart(found[0]), out int treeIndex), Is.SameAs(f.Map.Terrain));
                Assert.That(treeIndex, Is.EqualTo(0));

                // Closed within radius + clearance margin of the trunk's outline: Character 0.3 + 0.1 m, Vehicle 1.6 + 0.1 m.
                Assert.That(grid.BlockAt(character, f.At(40.25f, 40.25f)), Is.EqualTo(NavigationBlock.Obstacle));
                Assert.That(grid.IsWalkable(character, f.At(41.25f, 40.25f)), Is.True);
                Assert.That(grid.BlockAt(vehicle, f.At(42.25f, 40.25f)), Is.EqualTo(NavigationBlock.Obstacle));
                Assert.That(grid.IsWalkable(vehicle, f.At(43.75f, 40.25f)), Is.True);

                // The tree object is an occupant too, and resolves to its GameObject.
                Assert.That(grid.GetPartsAt(f.At(80.25f, 80.25f), found), Is.EqualTo(1));
                Assert.That(grid.Objects.GetPart(found[0]).source, Is.EqualTo(MapNavSource.TreeObject));
                Assert.That(root.Resolve(grid.Objects.ObjectOfPart(found[0]), out _), Is.SameAs(treeObject.gameObject));
                Assert.That(grid.IsWalkable(null, f.At(80.25f, 80.25f)), Is.False);

                // Routes for both profiles keep their radius away from the trunks.
                var path = new List<Vector3>();
                foreach (var profile in new[] { character, vehicle })
                {
                    Assert.That(grid.TryFindPath(profile, f.At(30.25f, 40.25f), f.At(50.25f, 40.25f), path), Is.True, profile.name);
                    foreach (var point in path)
                        Assert.That(tree.Distance(new Vector2(point.x, point.z)), Is.GreaterThan(profile.radius), profile.name);
                }
            });
        }

        [Test]
        public void PlantsWithoutCollidersOnlyAddGroundCover()
        {
            MapTestMaps.WithFlatMap("NavOcc", f =>
            {
                f.AddGrassPatch(50.25f, 50.25f);
                var grid = MapNavigationAuthoring.Bake(f.Map);

                Assert.That(grid.Objects.PartCount, Is.EqualTo(0));
                Assert.That(grid.Objects.Count, Is.EqualTo(0), "ground cover is density, not objects");
                Assert.That(grid.CoverAt(f.At(50.25f, 50.25f)), Is.EqualTo(6 / 0.25f).Within(0.01f));
                Assert.That(grid.CoverAt(f.At(52.25f, 50.25f)), Is.EqualTo(0));
                Assert.That(grid.IsWalkable(f.Character, f.At(50.25f, 50.25f)), Is.True);
                Assert.That(grid.IsWalkable(f.Vehicle, f.At(50.25f, 50.25f)), Is.True);
            });
        }

        [Test]
        public void WaterAreaSlowsCharactersAndStopsVehicles()
        {
            MapTestMaps.WithFlatMap("NavOcc", f =>
            {
                f.AddWaterStrip();
                var grid = MapNavigationAuthoring.Bake(f.Map);

                Assert.That(grid.SurfaceAt(f.At(64.25f, 64.25f)), Is.EqualTo(MapNavSurface.ShallowWater));
                Assert.That(grid.SurfaceAt(f.At(64.25f, 70.25f)), Is.EqualTo(MapNavSurface.Ground));
                Assert.That(grid.IsWalkable(f.Character, f.At(64.25f, 64.25f)), Is.True);
                Assert.That(grid.BlockAt(f.Vehicle, f.At(64.25f, 64.25f)), Is.EqualTo(NavigationBlock.Surface));

                var path = new List<Vector3>();
                Assert.That(grid.TryFindPath(f.Character, f.At(64.25f, 50.25f), f.At(64.25f, 80.25f), path), Is.True);
                Assert.That(grid.TryFindPath(f.Vehicle, f.At(64.25f, 50.25f), f.At(64.25f, 80.25f), path), Is.False);
            });
        }

        [Test]
        public void ExpensiveSurfacesAreAvoidedWhenADetourIsCheaper()
        {
            MapTestMaps.WithFlatMap("NavOcc", f =>
            {
                // A mud patch 20 m long and 6 m wide on the straight line between the two points.
                var mud = GameObject.CreatePrimitive(PrimitiveType.Plane);
                mud.transform.SetParent(f.Map.transform);
                mud.transform.position = f.At(60, 40);
                mud.transform.localScale = new Vector3(2, 1, 0.6f);
                mud.AddComponent<MapNavArea>().surface = MapNavSurface.Mud;
                var grid = MapNavigationAuthoring.Bake(f.Map);
                var straightThrough = f.Character.Clone();
                straightThrough.name = "Ignores mud";
                straightThrough.surfaceCosts[(int)MapNavSurface.Mud] = 1;

                var path = new List<Vector3>();
                Assert.That(grid.TryFindPath(f.Character, f.At(40.25f, 40.25f), f.At(80.25f, 40.25f), path), Is.True);
                Assert.That(path.Count(point => grid.SurfaceAt(point) == MapNavSurface.Mud), Is.EqualTo(0), "the route goes around the mud");
                Assert.That(grid.TryFindPath(straightThrough, f.At(40.25f, 40.25f), f.At(80.25f, 40.25f), path), Is.True);
                Assert.That(path.Count(point => grid.SurfaceAt(point) == MapNavSurface.Mud), Is.GreaterThan(30), "without the cost it goes straight");
            });
        }

        [Test]
        public void QueriesFindOccupantsByKindNearestFirst()
        {
            MapTestMaps.WithFlatMap("NavOcc", f =>
            {
                var rock = f.Prefab("Test Rock");
                var tallRock = f.Prefab("Test Tall Rock", edit: go => go.transform.localScale = new Vector3(1, 2, 1));
                f.Spawn(rock, f.At(30.25f, 30.25f));
                f.Spawn(tallRock, f.At(37.25f, 30.25f));
                var grid = MapNavigationAuthoring.Bake(f.Map);

                var objects = grid.Objects;
                Assert.That(objects.TryFindNearest(f.At(33, 30.25f), MapNavKind.Rock, 10, out int nearestRock), Is.True);
                Assert.That(objects.Get(nearestRock).label, Is.EqualTo("Test Rock"));
                Assert.That(objects.TryFindNearest(f.At(33, 30.25f), MapNavKind.Tree, 10, out _), Is.False);
                var near = new List<int>();
                objects.QueryRadius(f.At(35.5f, 30.25f), 5, near);
                Assert.That(near.Select(i => objects.Get(i).label), Is.EqualTo(new[] { "Test Tall Rock", "Test Rock" }), "nearest first");
                Assert.That(grid.IsWalkable(f.Character, f.At(30.25f, 30.25f)), Is.False);
            });
        }

        [Test]
        public void ProfilesAreOnlyChangedWhereTheyAreConfigured()
        {
            MapTestMaps.WithFlatMap("NavOcc", f =>
            {
                // A baked map keeps the profiles as edited; the bake does not reset the first profile.
                f.Character.radius = 0.45f;
                MapNavigationAuthoring.Bake(f.Map);
                Assert.That(f.Character.radius, Is.EqualTo(0.45f));

                // map_configure_navigation only changes the arguments it is given.
                float cell = f.Navigation.cellSize;
                var result = MapPipelineCommands.ConfigureNavigation(profile: "Vehicle", blockedBy: "tree,building");
                Assert.That(f.Vehicle.blockedBy, Is.EqualTo(MapNavKind.Tree | MapNavKind.Building));
                Assert.That(f.Vehicle.radius, Is.EqualTo(1.6f));
                Assert.That(f.Vehicle.maxStep, Is.EqualTo(0.25f));
                Assert.That(f.Navigation.cellSize, Is.EqualTo(cell));
                Assert.That(f.Character.radius, Is.EqualTo(0.45f));
                Assert.That(MapTestMaps.Read<bool>(result, "needsNavigationBake"), Is.False, "fewer blocking kinds need no rebake");

                result = MapPipelineCommands.ConfigureNavigation(profile: "Vehicle", step: 0.1f);
                Assert.That(MapTestMaps.Read<bool>(result, "needsNavigationBake"), Is.True, "a lower step needs objects the bake left out");
                Assert.Throws<System.ArgumentException>(() => f.Navigation.GetProfile("Boat"));
            });
        }
    }
}
