using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace PWTA.MapTool
{
    public sealed class MapNavActorTests
    {
        private sealed class TestActor : INaviActor
        {
            public MapNavKind NavKind { get; set; } = MapNavKind.Prop;
            public MapNavShape NavShape { get; set; } = MapNavShape.Box;
            public Vector2 NavHalfExtents { get; set; } = new Vector2(0.5f, 0.5f);
            public float NavHeight { get; set; } = 1.5f;
            public Vector3 NavPosition { get; set; }
            public float NavYaw { get; set; }
        }

        /// <summary>The views built so far (updated in place) must match views built from scratch with the same actors.</summary>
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

        [Test]
        public void MovingActorClosesCellsPerProfileAndUpdatesOnlyItsArea()
        {
            MapTestMaps.WithFlatMap("NavActor", f =>
            {
                var grid = MapNavigationAuthoring.Bake(f.Map);
                var character = f.Character;
                var vehicle = f.Vehicle;
                // Build the views first, so the actor is stamped into existing views rather than at build time.
                grid.GetView(character);
                grid.GetView(vehicle);
                int version = grid.Objects.Version;

                var crate = new TestActor { NavPosition = f.At(40.25f, 40.25f) };
                grid.Objects.UpdatePosition(crate);
                Assert.That(grid.Objects.Version, Is.GreaterThan(version));
                Assert.That(grid.Objects.ActorCount, Is.EqualTo(1));
                // Box edge at x 40.75: Character closes within 0.3 + 0.1 m of it, Vehicle within 1.6 + 0.1 m.
                Assert.That(grid.BlockAt(character, f.At(40.25f, 40.25f)), Is.EqualTo(NavigationBlock.Actor));
                Assert.That(grid.IsWalkable(character, f.At(41.25f, 40.25f)), Is.True);
                Assert.That(grid.BlockAt(vehicle, f.At(42.25f, 40.25f)), Is.EqualTo(NavigationBlock.Actor));
                Assert.That(grid.IsWalkable(vehicle, f.At(43.25f, 40.25f)), Is.True);
                AssertMatchesFreshViews(grid, character, vehicle);

                // Moving it reopens the old cells and closes the new ones.
                crate.NavPosition = f.At(60.25f, 50.25f);
                crate.NavYaw = 30;
                grid.Objects.UpdatePosition(crate);
                Assert.That(grid.IsWalkable(character, f.At(40.25f, 40.25f)), Is.True);
                Assert.That(grid.IsWalkable(vehicle, f.At(40.25f, 40.25f)), Is.True);
                Assert.That(grid.BlockAt(character, f.At(60.25f, 50.25f)), Is.EqualTo(NavigationBlock.Actor));

                // A second, overlapping actor; moving one must not reopen the other's cells.
                var cart = new TestActor { NavShape = MapNavShape.Circle, NavHalfExtents = new Vector2(1.2f, 0), NavPosition = f.At(61.25f, 50.25f) };
                grid.Objects.UpdatePosition(cart);
                crate.NavPosition = f.At(70.25f, 70.25f);
                grid.Objects.UpdatePosition(crate);
                Assert.That(grid.BlockAt(character, f.At(61.25f, 50.25f)), Is.EqualTo(NavigationBlock.Actor));
                AssertMatchesFreshViews(grid, character, vehicle);

                // An unchanged outline is not an update.
                version = grid.Objects.Version;
                grid.Objects.UpdatePosition(crate);
                Assert.That(grid.Objects.Version, Is.EqualTo(version));
            });
        }

        [Test]
        public void ActorsFollowEachProfilesKindsAndStepHeight()
        {
            MapTestMaps.WithFlatMap("NavActor", f =>
            {
                var grid = MapNavigationAuthoring.Bake(f.Map);
                // 0.2 m is below both profiles' Max Step (0.35 / 0.25 m): stepped over.
                var plank = new TestActor { NavHeight = 0.2f, NavPosition = f.At(40.25f, 40.25f) };
                grid.Objects.UpdatePosition(plank);
                Assert.That(grid.IsWalkable(f.Character, plank.NavPosition), Is.True);
                Assert.That(grid.IsWalkable(f.Vehicle, plank.NavPosition), Is.True);

                // A bush blocks only the vehicle by default.
                var bush = new TestActor { NavKind = MapNavKind.Bush, NavPosition = f.At(60.25f, 40.25f) };
                grid.Objects.UpdatePosition(bush);
                Assert.That(grid.IsWalkable(f.Character, bush.NavPosition), Is.True);
                Assert.That(grid.BlockAt(f.Vehicle, bush.NavPosition), Is.EqualTo(NavigationBlock.Actor));
            });
        }

        [Test]
        public void IgnoreActorLetsItsOwnQueriesThrough()
        {
            MapTestMaps.WithFlatMap("NavActor", f =>
            {
                var grid = MapNavigationAuthoring.Bake(f.Map);
                var character = f.Character;
                var npc = new TestActor { NavShape = MapNavShape.Circle, NavHalfExtents = new Vector2(0.3f, 0), NavPosition = f.At(40.25f, 40.25f) };
                grid.Objects.UpdatePosition(npc);
                var path = new List<Vector3>();
                Assert.That(grid.TryFindPath(character, npc.NavPosition, f.At(50.25f, 40.25f), path), Is.False, "its own outline closes its start");
                using (grid.Objects.IgnoreActor(npc))
                {
                    Assert.That(grid.TryFindPath(character, npc.NavPosition, f.At(50.25f, 40.25f), path), Is.True);
                    using (grid.Objects.IgnoreActor(npc))
                        Assert.That(grid.IsWalkable(character, npc.NavPosition), Is.True);
                    Assert.That(grid.IsWalkable(character, npc.NavPosition), Is.True, "nested scope keeps it lifted");
                }
                Assert.That(grid.BlockAt(character, npc.NavPosition), Is.EqualTo(NavigationBlock.Actor));
                AssertMatchesFreshViews(grid, character, f.Vehicle);
            });
        }

        [Test]
        public void RemovedOrDestroyedActorsFreeTheirCells()
        {
            MapTestMaps.WithFlatMap("NavActor", f =>
            {
                var grid = MapNavigationAuthoring.Bake(f.Map);
                var character = f.Character;
                var baked = (byte[])grid.GetView(character).reasons.Clone();

                var crate = new TestActor { NavPosition = f.At(40.25f, 40.25f) };
                grid.Objects.UpdatePosition(crate);
                Assert.That(grid.Objects.RemoveActor(crate), Is.True);
                Assert.That(grid.Objects.RemoveActor(crate), Is.False);
                Assert.That(grid.GetView(character).reasons, Is.EqualTo(baked));

                // A component destroyed without RemoveActor is dropped at the next query.
                var go = new GameObject("Nav Actor Test");
                var actor = go.AddComponent<MapNavActor>();
                actor.transform.position = f.At(60.25f, 40.25f);
                grid.Objects.UpdatePosition(actor);
                Assert.That(grid.BlockAt(character, f.At(60.25f, 40.25f)), Is.EqualTo(NavigationBlock.Actor));
                int version = grid.Objects.Version;
                Object.DestroyImmediate(go);
                Assert.That(grid.IsWalkable(character, f.At(60.25f, 40.25f)), Is.True);
                Assert.That(grid.Objects.ActorCount, Is.EqualTo(0));
                Assert.That(grid.Objects.Version, Is.GreaterThan(version));
                Assert.That(grid.GetView(character).reasons, Is.EqualTo(baked));
            });
        }

        [Test]
        public void RoutesGoAroundAnActorInTheWay()
        {
            MapTestMaps.WithFlatMap("NavActor", f =>
            {
                var grid = MapNavigationAuthoring.Bake(f.Map);
                var character = f.Character;
                var wall = new TestActor { NavHalfExtents = new Vector2(0.5f, 4f), NavHeight = 2, NavPosition = f.At(40.25f, 40.25f) };
                grid.Objects.UpdatePosition(wall);
                Assert.That(grid.Objects.TryGetActorOccupant(wall, out var outline), Is.True);
                Assert.That(grid.CanTraverse(character, f.At(30.25f, 40.25f), f.At(50.25f, 40.25f)), Is.False);
                var path = new List<Vector3>();
                Assert.That(grid.TryFindPath(character, f.At(30.25f, 40.25f), f.At(50.25f, 40.25f), path), Is.True);
                foreach (var point in path)
                    Assert.That(outline.Distance(new Vector2(point.x, point.z)), Is.GreaterThan(character.radius));

                var found = new List<INaviActor>();
                Assert.That(grid.Objects.GetActorsInRadius(f.At(42.25f, 40.25f), 2, found), Is.EqualTo(1));
                Assert.That(found[0], Is.SameAs(wall));
            });
        }
    }
}
