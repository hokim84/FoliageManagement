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
        private static BulletModel FastRound()
        {
            var round = ProjectileDefinition.CreateDefault();
            round.Speed = 600;
            round.MaxRicochets = 0;
            return TestBullets.Of(round);
        }

        private static void Fire(GameWorld world, BulletModel round, Vector3 origin, Vector3 direction) =>
            world.Projectiles.Fire(round, origin, direction, null, FoliageShock.Default);

        private static float FlatDistance(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        [Test]
        public void NavigationMarksFollowLivingMonstersWithoutBlockingRoutes()
        {
            MapTestMaps.WithFlatMap("CombatTest", f => WithCombat(f, (grid, player, world) =>
            {
                var view = grid.GetView(f.Character);
                int routeVersion = grid.ObjectsVersion;
                var enemy = world.Monsters.SpawnAt(null, f.At(48, 40));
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
                world.Tick(5);
                Assert.That(grid.Objects.ActorCount, Is.Zero, "nothing brings it back by itself");
                world.Monsters.Respawn(enemy, f.At(36, 44)); // as its spawn point would
                world.Tick(0);
                Assert.That(grid.Objects.TryGetActorOccupant(enemy, out marker), Is.True);
                Assert.That(marker.center, Is.EqualTo(new Vector2(enemy.transform.position.x, enemy.transform.position.z)));
                Assert.That(grid.ObjectsVersion, Is.EqualTo(routeVersion));
            }));
        }

        [Test]
        public void EnemiesWanderOnOpenGroundWithoutEnteringBlockedCells()
        {
            MapTestMaps.WithFlatMap("CombatTest", f => WithCombat(f, (grid, player, world) =>
            {
                // Six round the shooter, 10 m out (the wall is 15 m east).
                for (int i = 0; i < 6; i++)
                {
                    float angle = i * 60 * Mathf.Deg2Rad;
                    world.Monsters.SpawnAt(null, f.At(40 + 10 * Mathf.Cos(angle), 40 + 10 * Mathf.Sin(angle)));
                }
                Assert.That(world.Monsters.All.Count, Is.EqualTo(6));
                var start = new Vector3[6];
                for (int i = 0; i < 6; i++)
                {
                    var enemy = world.Monsters.All[i];
                    start[i] = enemy.transform.position;
                    Assert.That(grid.IsWalkable(f.Character, start[i]), Is.True, enemy.name);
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
        public void ShotsHitKnockBackAndScareEnemiesWhichStayDownAfterDying()
        {
            MapTestMaps.WithFlatMap("CombatTest", f => WithCombat(f, (grid, player, world) =>
            {
                var round = FastRound();
                var enemy = world.Monsters.SpawnAt(null, f.At(46, 40), health: 2);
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
                Assert.That(enemy.gameObject.activeSelf, Is.True, "it lies where it fell as a wreck");
                Assert.That(enemy.Wreck.Available, Is.True);
                Assert.That(world.Monsters.AliveCount, Is.Zero);
                world.Loot.Clear(enemy.Wreck);
                Assert.That(enemy.gameObject.activeSelf, Is.False, "its wreck went, and so did it");
                Assert.That(enemy.AwaitingRespawn, Is.True);

                for (int i = 0; i < 40; i++) world.Tick(0.1f);
                Assert.That(enemy.Alive, Is.False, "without a spawn point nothing brings it back");
                Assert.That(world.Projectiles.Shots, Is.EqualTo(3));
                Assert.That(world.Projectiles.FadingTrails, Is.Zero, "trails are gone after trailTime");
                Assert.That(world.Projectiles.BulletCopies, Is.EqualTo(2), "two bullets were in the air at once; the kill shot reused one");
            }));
        }

        [Test]
        public void AMissThatLandsCloseScaresTheEnemyAway()
        {
            MapTestMaps.WithFlatMap("CombatTest", f => WithCombat(f, (grid, player, world) =>
            {
                var round = FastRound();
                var enemy = world.Monsters.SpawnAt(null, f.At(40, 50));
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

        [Test]
        public void KnockbackPushesMonsterBackWithLiftAndStunWithoutEnteringWalls()
        {
            MapTestMaps.WithFlatMap("CombatTest", f => WithCombat(f, (grid, player, world) =>
            {
                var enemy = world.Monsters.SpawnAt(null, f.At(46, 40), health: 10);
                world.Tick(0.01f);
                float startX = enemy.transform.position.x;
                float baseShapeY = enemy.Shape.localPosition.y;

                enemy.Knockback(Vector3.right, 12f, stunSeconds: 0.4f, lift: 0.45f);
                Assert.That(enemy.IsKnockedBack, Is.True);

                world.Tick(0.05f);
                Assert.That(enemy.transform.position.x, Is.GreaterThan(startX + 0.3f), "pushed along knockback direction");
                Assert.That(enemy.Shape.localPosition.y, Is.GreaterThan(baseShapeY + 0.05f), "visual arc lift rises on knockback");

                for (int i = 0; i < 7; i++)
                {
                    world.Tick(0.05f);
                    Assert.That(grid.IsWalkable(f.Character, enemy.transform.position), Is.True, "never enters blocked wall");
                }
                Assert.That(enemy.transform.position.x, Is.GreaterThan(startX + 1.5f), "slides back appreciably during knockback");
            }));
        }

        [Test]
        public void PlayerAutoKicksCloseEnemyLockingBothUntilAnimationCompletes()
        {
            MapTestMaps.WithFlatMap("CombatTest", f => WithCombat(f, (grid, anchor, world) =>
            {
                var playerGo = new GameObject("KickPlayer");
                playerGo.transform.position = f.At(40, 40);
                var player = playerGo.AddComponent<Player>();
                world.Characters.Add(player);
                try
                {
                    var enemy = world.Monsters.SpawnAt(null, f.At(41.2f, 40), health: 10);
                    world.Tick(0.01f);
                    float startDist = FlatDistance(player.transform.position, enemy.transform.position);

                    Assert.That(player.TryAutoKick(), Is.True, "close enemy auto-triggers a synchronized kick");
                    Assert.That(player.Kicks, Is.EqualTo(1));
                    Assert.That(player.Kicking, Is.True, "player is locked during kick animation");
                    Assert.That(player.Shoot(), Is.False, "player cannot shoot while kicking");
                    Assert.That(world.Projectiles.Shots, Is.Zero);
                    Assert.That(enemy.IsActionLocked, Is.True, "kick target is locked during wind-up");

                    // During the 0.5s animation delay, the target stays locked and undamaged.
                    Vector3 lockedPos = enemy.transform.position;
                    for (int i = 0; i < 8; i++)
                    {
                        player.TickKick(0.05f);
                        world.Tick(0.05f);
                    }
                    Assert.That(enemy.Health, Is.EqualTo(10f), "damage waits for the 0.5s impact delay");
                    Assert.That(FlatDistance(enemy.transform.position, lockedPos), Is.LessThan(0.01f), "locked target does not move during wind-up");
                    Assert.That(player.Kicking, Is.True, "player remains locked through wind-up");

                    // After 0.5s total (~0.9s elapsed), impact resolves but player stays locked until full kick animation ends (~1.3s).
                    for (int i = 0; i < 10; i++)
                    {
                        player.TickKick(0.05f);
                        world.Tick(0.05f);
                    }
                    Assert.That(enemy.Health, Is.LessThan(10f), "kick deals damage after 0.5s delay");
                    Assert.That(FlatDistance(player.transform.position, enemy.transform.position), Is.GreaterThan(startDist + 1.0f),
                        "kick knocks the enemy back");
                    Assert.That(player.Kicking, Is.True, "player stays locked until the kick animation finishes");
                    Assert.That(player.Shoot(), Is.False, "shooting stays blocked until kick animation finishes");

                    // Finish remaining kick animation duration (~0.5s more) and verify player actions unlock.
                    for (int i = 0; i < 10; i++)
                    {
                        player.TickKick(0.05f);
                        world.Tick(0.05f);
                    }
                    Assert.That(player.Kicking, Is.False, "player unlocks once kick animation finishes");
                    Assert.That(player.Shoot(), Is.True, "player can shoot again after kick ends");
                }
                finally
                {
                    Object.DestroyImmediate(playerGo);
                }
            }));
        }
    }
}
