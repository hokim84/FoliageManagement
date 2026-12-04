using NUnit.Framework;
using UnityEngine;
using PWTA.MapTool;

namespace PWTA.Game
{
    public sealed class MonsterTests
    {
        private static void WithCombat(TestMap f, System.Action<MapNavigationGrid, Transform, GameWorld> test)
        {
            // A wall east of the shooter, so wandering has something to stay off.
            MapNavigationAuthoring.AddManualBlock(f.Map, new Rect(55, 20, 2, 40));
            var grid = MapNavigationAuthoring.Bake(f.Map);
            var player = new GameObject("Shooter").transform;
            var world = GameWorld.Create(new WorldGround(grid, f.Character, f.Map.Terrain));
            try
            {
                player.position = f.At(40, 40);
                world.Characters.Anchor = player;
                world.MonsterSettings.SpawnDistance = new Vector2(8, 12);
                test(grid, player, world);
            }
            finally
            {
                world.Shutdown();
                Object.DestroyImmediate(world.gameObject);
                Object.DestroyImmediate(player.gameObject);
            }
        }

        // A round fast enough that one tick reaches the target, so wandering cannot dodge it.
        private static ProjectileDefinition FastRound()
        {
            var round = ProjectileDefinition.CreateDefault();
            round.Speed = 600;
            return round;
        }

        private static void Fire(GameWorld world, ProjectileDefinition round, Vector3 origin, Vector3 direction) =>
            world.Projectiles.Fire(round, origin, direction, null, FoliageShock.Default);

        private static float FlatDistance(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        [Test]
        public void NavigationMarksFollowLivingMonstersWithoutBlockingRoutes()
        {
            MapTestMaps.WithFlatMap("CombatTest", f => WithCombat(f, (grid, player, world) =>
            {
                var view = grid.GetView(f.Character);
                int routeVersion = grid.ObjectsVersion;
                world.Monsters.Spawn(1);
                var enemy = world.Monsters.All[0];
                Assert.That(grid.Objects.TryGetActorOccupant(enemy, out var marker), Is.True);
                Assert.That(marker.label, Is.EqualTo(enemy.name));
                Assert.That(marker.Radius, Is.GreaterThan(0));
                Assert.That(marker.blocks, Is.False);

                grid.TryGetCell(enemy.transform.position, out int oldX, out int oldZ);
                Assert.That(MapNavDebug.CellColor(grid, view, oldX, oldZ, MapNavDebugMode.Blocking, null), Is.EqualTo(MapNavDebug.Actor));
                int actorVersion = grid.Objects.ActorVersion;
                Vector3 destination = f.At(25.25f, 25.25f);
                enemy.transform.position = destination;
                world.Tick(0);

                grid.TryGetCell(destination, out int x, out int z);
                Assert.That(grid.Objects.ActorVersion, Is.GreaterThan(actorVersion));
                Assert.That(MapNavDebug.CellColor(grid, view, oldX, oldZ, MapNavDebugMode.Blocking, null), Is.Not.EqualTo(MapNavDebug.Actor));
                Assert.That(MapNavDebug.CellColor(grid, view, x, z, MapNavDebugMode.Blocking, null), Is.EqualTo(MapNavDebug.Actor));
                Assert.That(grid.CanTraverse(f.Character, destination, destination + Vector3.right * 2), Is.True);

                enemy.TakeDamage(new DamageInfo(100, Team.Player));
                Assert.That(grid.Objects.ActorCount, Is.Zero);
                Assert.That(MapNavDebug.CellColor(grid, view, x, z, MapNavDebugMode.Blocking, null), Is.Not.EqualTo(MapNavDebug.Actor));
                world.Tick(world.MonsterSettings.RespawnDelay + 0.1f);
                Assert.That(grid.Objects.TryGetActorOccupant(enemy, out marker), Is.True);
                Assert.That(marker.center, Is.EqualTo(new Vector2(enemy.transform.position.x, enemy.transform.position.z)));
                Assert.That(grid.ObjectsVersion, Is.EqualTo(routeVersion));
            }));
        }

        [Test]
        public void EnemiesSpawnOnOpenGroundAndWanderWithoutEnteringBlockedCells()
        {
            MapTestMaps.WithFlatMap("CombatTest", f => WithCombat(f, (grid, player, world) =>
            {
                world.Monsters.Spawn(6);
                Assert.That(world.Monsters.All.Count, Is.EqualTo(6));
                var start = new Vector3[6];
                for (int i = 0; i < 6; i++)
                {
                    var enemy = world.Monsters.All[i];
                    start[i] = enemy.transform.position;
                    Assert.That(grid.IsWalkable(f.Character, start[i]), Is.True, enemy.name);
                    Assert.That(FlatDistance(start[i], player.position), Is.InRange(7.9f, 12.1f), enemy.name);
                    Assert.That(enemy.Health, Is.EqualTo(enemy.MaxHealth));
                }
                for (int step = 0; step < 300; step++)
                {
                    world.Tick(0.05f);
                    foreach (var enemy in world.Monsters.All)
                    {
                        Vector3 p = enemy.transform.position;
                        Assert.That(grid.IsWalkable(f.Character, p), Is.True, $"{enemy.name} at {p} after {step} ticks");
                        Assert.That(p.y, Is.EqualTo(grid.SampleHeight(p)).Within(0.01f), "it stands on the ground");
                    }
                }
                int moved = 0;
                for (int i = 0; i < 6; i++)
                    if (FlatDistance(start[i], world.Monsters.All[i].transform.position) > 1) moved++;
                Assert.That(moved, Is.GreaterThanOrEqualTo(4), "15 s of wandering moves most of them");
            }));
        }

        [Test]
        public void ShotsHitKnockBackAndScareEnemiesWhichRespawnAfterDying()
        {
            MapTestMaps.WithFlatMap("CombatTest", f => WithCombat(f, (grid, player, world) =>
            {
                var round = FastRound();
                world.Monsters.Spawn(1, health: 2);
                var enemy = world.Monsters.All[0];
                enemy.transform.position = f.At(46, 40);
                world.Tick(0.001f);
                Vector3 muzzle = player.position + Vector3.up;

                Fire(world, round, muzzle, enemy.Center - muzzle);
                Assert.That(world.Projectiles.BulletsInFlight, Is.EqualTo(1));
                Assert.That(world.Effects.FoliageWaves, Is.EqualTo(1), "a foliage wave around the shooter");
                Fire(world, round, muzzle, enemy.Center - muzzle + Vector3.up * 5);
                Assert.That(world.Effects.FoliageWaves, Is.EqualTo(2), "every shot starts its own wave");
                for (int i = 0; i < 5; i++) world.Tick(0.05f); // the high shot flies off
                Assert.That(world.Projectiles.Hits, Is.EqualTo(1));
                Assert.That(world.Projectiles.BulletsInFlight, Is.Zero, "the bullet stops at the hit");
                Assert.That(enemy.Health, Is.EqualTo(1));
                Assert.That(enemy.Fleeing, Is.True);
                float before = FlatDistance(enemy.transform.position, player.position);
                for (int i = 0; i < 20; i++) world.Tick(0.05f);
                Assert.That(FlatDistance(enemy.transform.position, player.position), Is.GreaterThan(before + 2), "knocked back and running away");

                muzzle = player.position + Vector3.up;
                Fire(world, round, muzzle, enemy.Center - muzzle);
                Assert.That(world.Effects.FoliageWaves, Is.EqualTo(3));
                // The fleeing enemy may be 15 m off by now: give the bullet a few ticks to get there.
                for (int i = 0; i < 5 && world.Monsters.Kills == 0; i++) world.Tick(0.02f);
                Assert.That(world.Monsters.Kills, Is.EqualTo(1));
                Assert.That(enemy.Alive, Is.False);
                Assert.That(enemy.gameObject.activeSelf, Is.False);
                Assert.That(world.Monsters.AliveCount, Is.Zero);

                for (int i = 0; i < 40; i++) world.Tick(0.1f);
                Assert.That(enemy.Alive, Is.True, "back after respawnDelay");
                Assert.That(enemy.Health, Is.EqualTo(enemy.MaxHealth));
                Assert.That(grid.IsWalkable(f.Character, enemy.transform.position), Is.True);
                Assert.That(world.Projectiles.Shots, Is.EqualTo(3));
                Assert.That(world.Projectiles.FadingTrails, Is.Zero, "trails are gone after trailTime");
                Assert.That(world.GetComponentsInChildren<TrailRenderer>(true).Length, Is.EqualTo(2), "two bullets were in the air at once; the kill shot reused one");
            }));
        }

        [Test]
        public void AMissThatLandsCloseScaresTheEnemyAway()
        {
            MapTestMaps.WithFlatMap("CombatTest", f => WithCombat(f, (grid, player, world) =>
            {
                var round = FastRound();
                world.Monsters.Spawn(1);
                var enemy = world.Monsters.All[0];
                enemy.transform.position = f.At(40, 50);
                world.Tick(0.001f);
                Assert.That(enemy.Fleeing, Is.False);

                Vector3 muzzle = player.position + Vector3.up;
                Vector3 ground = new Vector3(enemy.transform.position.x + 2, f.GroundY, enemy.transform.position.z);
                Fire(world, round, muzzle, ground - muzzle);
                world.Tick(0.05f);
                Assert.That(world.Projectiles.Hits, Is.Zero);
                Assert.That(world.Projectiles.BulletsInFlight, Is.Zero, "the bullet hit the ground");
                Assert.That(enemy.Fleeing, Is.True);
                Assert.That(enemy.Health, Is.EqualTo(enemy.MaxHealth));

                // A shot into the sky never reaches anything and expires at its range.
                Fire(world, round, muzzle, Vector3.up);
                for (int i = 0; i < 5; i++) world.Tick(0.05f);
                Assert.That(world.Projectiles.BulletsInFlight, Is.Zero);
            }));
        }
    }
}
