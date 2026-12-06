using System;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>
    /// Monster spawn points: their schedule, their rectangle and weighted pick on their own, then a point in a flat world
    /// bringing monsters and bringing them back after they die.
    /// </summary>
    public sealed class SpawnPointTests
    {
        // ---------- Schedule ----------

        [Test]
        public void TheFirstActiveTickBringsTheInitialCountCappedByMaxAliveAndTheLimit()
        {
            Assert.That(new SpawnSchedule(3, 5, 4).Tick(0.1f, 0, true), Is.EqualTo(3));
            Assert.That(new SpawnSchedule(6, 5, 4).Tick(0.1f, 0, true), Is.EqualTo(4), "max alive");
            Assert.That(new SpawnSchedule(6, 5, 10, totalLimit: 2).Tick(0.1f, 0, true), Is.EqualTo(2), "total limit");
            Assert.That(new SpawnSchedule(3, 5, 4).Tick(0.1f, 0, false), Is.Zero, "not active");
        }

        [Test]
        public void AfterTheStartOneComesEveryIntervalWhileThereIsRoom()
        {
            var schedule = new SpawnSchedule(1, 2, 3);
            schedule.Record(schedule.Tick(0.1f, 0, true));
            Assert.That(schedule.Tick(1.5f, 1, true), Is.Zero);
            Assert.That(schedule.Tick(0.6f, 1, true), Is.EqualTo(1), "2 s in");
            schedule.Record(1);
            Assert.That(schedule.Tick(1.9f, 2, true), Is.Zero, "the clock restarted");
            Assert.That(schedule.Spawned, Is.EqualTo(2));
        }

        [Test]
        public void TheClockWaitsWhileFullOrInactiveAndRetriesWhenNoSpotWasFound()
        {
            var schedule = new SpawnSchedule(0, 2, 1);
            schedule.Tick(0, 0, true); // started, nothing at once
            Assert.That(schedule.Tick(5, 1, true), Is.Zero, "full");
            Assert.That(schedule.Tick(1.5f, 0, true), Is.Zero, "a whole interval after the place opened");
            Assert.That(schedule.Tick(5, 0, false), Is.Zero, "inactive: the clock waits");
            Assert.That(schedule.Tick(0.6f, 0, true), Is.EqualTo(1));
            schedule.Record(0); // nowhere open
            Assert.That(schedule.Tick(0.01f, 0, true), Is.EqualTo(1), "still due");
        }

        [Test]
        public void TheTotalLimitStopsThePoint()
        {
            var schedule = new SpawnSchedule(2, 1, 5, totalLimit: 3);
            schedule.Record(schedule.Tick(0, 0, true));
            schedule.Record(schedule.Tick(1, 2, true));
            Assert.That(schedule.Exhausted, Is.True);
            Assert.That(schedule.Tick(10, 0, true), Is.Zero);
        }

        // ---------- Area and kinds ----------

        [Test]
        public void PointsOfATurnedAreaLieInsideItAndItsCornersGoRound()
        {
            var area = new SpawnArea(new Vector3(10, 2, -5), new Vector2(4, 8), 30);
            var random = new System.Random(7);
            for (int i = 0; i < 200; i++)
            {
                Vector3 point = area.Point((float)random.NextDouble(), (float)random.NextDouble());
                Assert.That(area.Contains(point), Is.True);
                Assert.That(point.y, Is.EqualTo(2));
            }
            Assert.That(area.Contains(area.Center + area.Rotation * new Vector3(2.2f, 0, 0)), Is.False, "across is 4 m");
            Assert.That(area.Contains(area.Center + area.Rotation * new Vector3(0, 0, 3.9f)), Is.True, "along is 8 m");
            Assert.That(Vector3.Distance(area.Corner(0), area.Center + area.Rotation * new Vector3(-2, 0, -4)), Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(area.Corner(2), area.Center + area.Rotation * new Vector3(2, 0, 4)), Is.LessThan(1e-4f));
        }

        [Test]
        public void KindsArePickedByWeightSkippingEmptyEntries()
        {
            MonsterDefinition a = MonsterDefinition.CreateDefault(), b = MonsterDefinition.CreateDefault();
            try
            {
                var kinds = new[] { new SpawnKind(a, 1), new SpawnKind(null, 5), new SpawnKind(b, 3) };
                Assert.That(SpawnKind.Pick(kinds, 0), Is.SameAs(a));
                Assert.That(SpawnKind.Pick(kinds, 0.24f), Is.SameAs(a));
                Assert.That(SpawnKind.Pick(kinds, 0.26f), Is.SameAs(b));
                Assert.That(SpawnKind.Pick(kinds, 1), Is.SameAs(b));
                Assert.That(SpawnKind.Pick(new[] { new SpawnKind(a, 0), new SpawnKind(b, 2) }, 0.1f), Is.SameAs(b), "weight 0 never");
                Assert.That(SpawnKind.Pick(new[] { new SpawnKind(a, 0), new SpawnKind(b, 0) }, 0.6f), Is.SameAs(b), "all 0: even");
                Assert.That(SpawnKind.Pick(new SpawnKind[0], 0.5f), Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
            }
        }

        // ---------- In a world ----------

        // A temporary empty scene, so what the test makes goes with it.
        private static void InScene(Action test)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                test();
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void WithPoint(Action<GameWorld, MonsterSpawnPoint, MonsterDefinition> test) => InScene(() =>
        {
            GameWorld world = GameWorld.Create();
            var point = new GameObject("Spawn Point").AddComponent<MonsterSpawnPoint>();
            MonsterDefinition kind = MonsterDefinition.CreateDefault();
            try
            {
                world.Characters.Anchor = new GameObject("Player").transform;
                point.transform.SetPositionAndRotation(new Vector3(20, 0, 0), Quaternion.Euler(0, 45, 0));
                point.Configure(new[] { new SpawnKind(kind) }, new Vector2(4, 6), initial: 2, seconds: 3, most: 3);
                point.Join(world);
                test(world, point, kind);
            }
            finally
            {
                world.Shutdown();
                Object.DestroyImmediate(kind);
            }
        });

        private static void Kill(Monster monster) =>
            monster.TakeDamage(new DamageInfo(monster.MaxHealth + 1, Team.Player, Vector3.forward));

        [Test]
        public void APointBringsItsInitialMonstersIntoItsArea()
        {
            WithPoint((world, point, kind) =>
            {
                world.Tick(0.1f);
                Assert.That(point.Monsters.Count, Is.EqualTo(2));
                Assert.That(world.Monsters.All.Count, Is.EqualTo(2));
                foreach (var monster in point.Monsters)
                {
                    Assert.That(point.Area.Contains(monster.transform.position), Is.True);
                    Assert.That(monster.Spawner, Is.SameAs(point));
                    Assert.That(monster.Definition, Is.SameAs(kind));
                }
                Assert.That(world.Spawns.All, Has.Member(point));
            });
        }

        [Test]
        public void ADeadMonsterComesBackFromItsPointByTheIntervalNotFromTheWorld()
        {
            WithPoint((world, point, kind) =>
            {
                world.Tick(0.1f); // 2 at once
                world.Tick(3.1f); // a third on the interval
                Assert.That(point.AliveCount, Is.EqualTo(3));
                world.Tick(3.1f);
                Assert.That(point.Monsters.Count, Is.EqualTo(3), "max alive");

                Monster dead = point.Monsters[0];
                Kill(dead);
                world.Loot.Clear(dead.Wreck); // emptied: the wreck goes
                Assert.That(point.AliveCount, Is.EqualTo(2));
                world.Tick(1.5f); // half an interval
                Assert.That(dead.Alive, Is.False, "nothing brings it back before the point's interval");
                world.Tick(1.6f); // 3.1 s since the place opened
                Assert.That(dead.Alive, Is.True, "the point brought the same body back");
                Assert.That(dead.Wreck.Available, Is.False, "alive again, no longer a wreck");
                Assert.That(point.Area.Contains(dead.transform.position), Is.True);
                Assert.That(point.Monsters.Count, Is.EqualTo(3));
                Assert.That(point.TotalSpawned, Is.EqualTo(4));
            });
        }

        [Test]
        public void AWreckStillStandingIsNotBroughtBackButReplaced()
        {
            WithPoint((world, point, kind) =>
            {
                world.Tick(0.1f); // 2 at once
                world.Tick(3.1f); // a third
                world.Tick(3.1f);
                Monster dead = point.Monsters[0];
                Kill(dead);
                world.Tick(3.2f); // past the interval with the wreck still standing
                Assert.That(dead.Wreck.Available, Is.True);
                Assert.That(dead.Alive, Is.False, "its wreck stands: the body is not reused");
                Assert.That(point.AliveCount, Is.EqualTo(3), "a new body took its place");
                Assert.That(point.Monsters.Count, Is.EqualTo(4));
            });
        }

        [Test]
        public void APointBringsNothingWhileThePlayerIsOutsideItsRadius()
        {
            WithPoint((world, point, kind) =>
            {
                point.Configure(new[] { new SpawnKind(kind) }, new Vector2(4, 6), initial: 2, seconds: 3, most: 3, radius: 15);
                world.Characters.Anchor.position = new Vector3(-10, 0, 0); // 30 m away
                world.Tick(0.1f);
                world.Tick(5);
                Assert.That(point.Monsters.Count, Is.Zero);
                world.Characters.Anchor.position = new Vector3(10, 0, 0); // 10 m away
                world.Tick(0.1f);
                Assert.That(point.Monsters.Count, Is.EqualTo(2));
            });
        }

        [Test]
        public void ThePointLeavesTheWorldWhenItIsDestroyed() => InScene(() =>
        {
            GameWorld world = GameWorld.Create();
            try
            {
                var point = new GameObject("Spawn Point").AddComponent<MonsterSpawnPoint>();
                point.Join(world);
                Assert.That(world.Spawns.All, Has.Member(point));
                Object.DestroyImmediate(point.gameObject);
                world.Tick(1); // a destroyed point drops out on the next tick (in Edit Mode it gets no OnDestroy)
                Assert.That(world.Spawns.All, Is.Empty);
                Assert.That(world.Monsters.All, Is.Empty, "the world spawns no monsters itself");
            }
            finally
            {
                world.Shutdown();
            }
        });
    }
}
