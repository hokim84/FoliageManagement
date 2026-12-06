using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>The world and its managers on open ground, each test in a temporary empty scene.</summary>
    public sealed class GameWorldTests
    {
        private static void WithWorld(Action<GameWorld> test)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            GameWorld world = null;
            try
            {
                world = GameWorld.Create();
                test(world);
            }
            finally
            {
                world?.Shutdown();
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static ProjectileDefinition FastRound(float damage = 1)
        {
            var round = ProjectileDefinition.CreateDefault();
            round.Speed = 600;
            round.Damage = damage;
            return round;
        }

        [Test]
        public void ManagersAreCreatedInTickOrderAndFoundByType()
        {
            WithWorld(world =>
            {
                Assert.That(world.Managers.Select(m => m.GetType()), Is.EqualTo(new[]
                {
                    typeof(CharacterManager), typeof(ProjectileManager), typeof(MonsterManager),
                    typeof(TurretManager), typeof(ItemManager), typeof(EffectManager), typeof(CoverManager), typeof(SpawnManager),
                    typeof(GraphicsOptionsManager), typeof(FarmManager),
                }));
                Assert.That(world.Get<MonsterManager>(), Is.SameAs(world.Monsters));
                Assert.That(world.Get<SpawnManager>(), Is.SameAs(world.Spawns));
                Assert.That(world.Get<ItemManager>(), Is.SameAs(world.Items));
                Assert.That(world.Get<FarmManager>(), Is.SameAs(world.Farm));
                foreach (var manager in world.Managers)
                    Assert.That(manager.World, Is.SameAs(world));
                world.Tick(0.25f);
                world.Tick(0.5f);
                Assert.That(world.Now, Is.EqualTo(0.75f).Within(1e-5f));
                Assert.That(world.Ground.HasGround, Is.False, "no map in the scene: flat ground");
            });
        }

        [Test]
        public void ShutdownRemovesWhatTheManagersMade()
        {
            WithWorld(world =>
            {
                TestMonsters.Spawn(world, 3);
                world.Items.Drop(Vector3.up, 0, 4);
                var round = FastRound();
                world.Projectiles.Fire(TestBullets.Of(round), Vector3.up, Vector3.forward, null, FoliageShock.Default);
                world.Tick(0.02f);
                Assert.That(world.transform.childCount, Is.GreaterThanOrEqualTo(3), "monsters, items and projectiles roots");
                var monster = world.Monsters.All[0];

                world.Shutdown();
                Assert.That(world.IsShutDown, Is.True);
                Assert.That(world.transform.childCount, Is.Zero);
                Assert.That(monster == null, Is.True, "the monster went with its root");
                Assert.That(world.Monsters.All, Is.Empty);
                world.Tick(1);
                Assert.That(world.Now, Is.EqualTo(0.02f).Within(1e-5f), "a shut-down world does not tick");
                Assert.That(new Gun(null, null).TryFire(world, Vector3.zero, Vector3.forward), Is.False);
                Object.DestroyImmediate(round);
            });
        }

        // A holder whose team is that of the entity on its transform.
        private sealed class Holder : IGunHolder
        {
            public Transform transform { get; set; }
        }

        [Test]
        public void ARoundNeverHurtsItsOwnTeamAndFliesOnThroughIt()
        {
            WithWorld(world =>
            {
                // A monster-team shooter fires down +Z through a monster at 10 m at a wall at 20 m.
                var shooter = new Holder { transform = new GameObject("Shooter").AddComponent<Monster>().transform };
                Assert.That(GameEntity.TeamOf(shooter.transform), Is.EqualTo(Team.Monster));
                TestMonsters.Spawn(world, 1, health: 5);
                var friend = world.Monsters.All[0];
                friend.transform.position = new Vector3(0, 0, 10);
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.position = new Vector3(0, 0.5f, 20);
                Physics.SyncTransforms();
                var round = FastRound(damage: 2);
                world.Projectiles.Fire(TestBullets.Of(round), new Vector3(0, 0.5f, 0), Vector3.forward, shooter, default);
                world.Tick(0.02f);
                Assert.That(world.Projectiles.BulletsInFlight, Is.EqualTo(1), "it flew on past the friend");
                world.Tick(0.02f);
                Assert.That(world.Projectiles.BulletsInFlight, Is.Zero, "and stopped at the wall");
                Assert.That(friend.Health, Is.EqualTo(5), "same team: untouched");
                Assert.That(world.Projectiles.Hits, Is.Zero);

                // A turret is on the player's team: its rounds hurt monsters.
                var turret = Turret.Create(new Vector3(0, 0, -5), 0);
                world.Projectiles.Fire(TestBullets.Of(round), new Vector3(0, 0.5f, -3), Vector3.forward, turret, default);
                for (int i = 0; i < 5 && world.Projectiles.BulletsInFlight > 0; i++)
                    world.Tick(0.02f);
                Assert.That(friend.Health, Is.EqualTo(3));
                Assert.That(world.Projectiles.Hits, Is.EqualTo(1));
                Object.DestroyImmediate(round);
            });
        }

        [Test]
        public void KillsImpactsAndShotsSendGrassWaves()
        {
            WithWorld(world =>
            {
                var gem = ItemTests.Kind("Gem", 5, 1);
                ItemTests.KillOne(world, ItemTests.Monster(Vector2Int.zero, gem));
                Assert.That(world.Effects.GrassShocks, Is.EqualTo(1), "the kill's wave");

                // A round lands while the kill's wave still moves: it sends its own wave alongside.
                world.Tick(0.5f);
                Assert.That(world.Effects.ImpactWave(new Vector3(3, 0, 0), 0.45f), Is.True);
                Assert.That(world.Effects.GrassShocks, Is.EqualTo(2));

                // A shot sends its gun's grass wave; a gun without one sends nothing.
                var round = TestBullets.Of(FastRound());
                world.Projectiles.Fire(round, Vector3.up, Vector3.forward, null, default, new PWTA.MapTool.GrassShockSettings(0.7f, 12, 0.8f, 3, 0.25f));
                Assert.That(world.Effects.GrassShocks, Is.EqualTo(3));
                world.Projectiles.Fire(round, Vector3.up, Vector3.forward, null, default);
                Assert.That(world.Effects.GrassShocks, Is.EqualTo(3));
                Assert.That(world.Effects.GrassShock(Vector3.zero, world.EffectSettings.GrassShock.WithStrength(0)), Is.False);

                // Every gun's default holds its grass wave longer than the time between its shots, so sustained fire keeps the grass down.
                var gun = ScriptableObject.CreateInstance<GunDefinition>();
                Assert.That(gun.FireGrassShock.Strength, Is.GreaterThan(0));
                Assert.That(gun.FireGrassShock.Hold, Is.GreaterThan(60 / gun.RoundsPerMinute));
                Object.DestroyImmediate(gun);
                Object.DestroyImmediate(round.gameObject);
            });
        }

        [Test]
        public void AKillDropsFromThatMonstersKind()
        {
            WithWorld(world =>
            {
                var gem = ItemTests.Kind("Gem", 5, 1);
                var looter = ItemTests.Monster(new Vector2Int(2, 2), gem);
                var empty = ItemTests.Monster(Vector2Int.zero, gem);
                Monster killed = null;
                world.Monsters.Killed += (monster, by) => killed = monster;

                ItemTests.KillOne(world, looter);
                Assert.That(killed.Definition, Is.SameAs(looter));
                Assert.That(world.Items.ItemsOnGround, Is.EqualTo(2));
                Assert.That(world.Effects.DebrisCount, Is.EqualTo(10), "and it burst into debris");

                ItemTests.KillOne(world, empty);
                Assert.That(world.Items.ItemsOnGround, Is.EqualTo(2), "this kind drops nothing");

                // Collected: they were gems.
                var player = new GameObject("Player").transform;
                world.Characters.AddCollector(player, Vector3.zero, 20);
                for (int i = 0; i < 150; i++)
                    world.Tick(0.02f);
                Assert.That(world.Items.Collected[gem], Is.EqualTo(2));
                Object.DestroyImmediate(gem);
                Object.DestroyImmediate(looter);
                Object.DestroyImmediate(empty);
            });
        }

        [Test]
        public void EachCollectorPullsInWhatItsMagnetReaches()
        {
            WithWorld(world =>
            {
                var west = new GameObject("West").transform;
                west.position = new Vector3(-30, 0, 0);
                var east = new GameObject("East").transform;
                east.position = new Vector3(30, 0, 0);
                var a = world.Characters.AddCollector(west, Vector3.up * 0.9f, 8);
                var b = world.Characters.AddCollector(east, Vector3.up * 0.9f, 8);
                world.Items.Drop(new Vector3(-30, 0.6f, 0), 0, 3);
                world.Items.Drop(new Vector3(30, 0.6f, 0), 0, 5);
                for (int i = 0; i < 150; i++)
                    world.Tick(0.02f);
                Assert.That(a.PickedUp, Is.EqualTo(3));
                Assert.That(b.PickedUp, Is.EqualTo(5));
                Assert.That(world.Items.PickedUp, Is.EqualTo(8));

                // A removed collector pulls nothing more.
                world.Characters.RemoveCollector(b);
                world.Items.Drop(new Vector3(30, 0.6f, 0), 0, 2);
                for (int i = 0; i < 100; i++)
                    world.Tick(0.02f);
                Assert.That(b.PickedUp, Is.EqualTo(5));
                Assert.That(world.Items.ItemsOnGround, Is.EqualTo(2));
            });
        }

        [Test]
        public void TurretsAreCreditedWithTheirKills()
        {
            WithWorld(world =>
            {
                var turret = Turret.Create(Vector3.zero, 0);
                world.Turrets.Add(turret);
                Assert.That(turret.World, Is.SameAs(world));
                Assert.That(turret.Team, Is.EqualTo(Team.Player));
                TestMonsters.Spawn(world, 1, health: 1);
                world.Monsters.All[0].transform.position = new Vector3(0, 0, 15);
                for (int i = 0; i < 200 && turret.Kills == 0; i++)
                    world.Tick(0.05f);
                Assert.That(turret.Kills, Is.EqualTo(1));
                world.Turrets.Remove(turret);
                Assert.That(turret.World, Is.Null);
            });
        }
    }
}
