using System;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using PWTA.MapTool;

namespace PWTA.Game
{
    /// <summary>
    /// Turret tests on open ground without a map (no grid, no terrain): building a test map has crashed the GPU in the
    /// editor, and the turret needs only colliders and the world's monsters. Each test runs in a temporary empty scene.
    /// </summary>
    public sealed class TurretTests
    {
        private static void WithTurret(Action<Turret, GameWorld> test)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            GameWorld world = null;
            try
            {
                var player = new GameObject("Player").transform;
                player.position = new Vector3(0, 0, -20);
                world = GameWorld.Create();
                world.Characters.Anchor = player;
                var turret = Turret.Create(Vector3.zero, 0);
                world.Turrets.Add(turret);
                test(turret, world);
            }
            finally
            {
                world?.Shutdown();
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        // Monsters move, then the world's turrets aim and fire.
        private static void Step(Turret turret, GameWorld world, float dt) => world.Tick(dt);

        [Test]
        public void TargetsTheNearestEnemyInRangeAndIgnoresFartherOnes()
        {
            WithTurret((turret, world) =>
            {
                TestMonsters.Spawn(world, 2, health: 50);
                Monster near = world.Monsters.All[0], far = world.Monsters.All[1];
                near.transform.position = new Vector3(0, 0, 30);
                far.transform.position = new Vector3(60, 0, 0);
                Step(turret, world, 0.01f);
                Assert.That(turret.Target, Is.SameAs(near));

                near.transform.position = new Vector3(0, 0, 80);
                Step(turret, world, 0.01f);
                Assert.That(turret.Target, Is.Null, "the one at 60 m is out of the 50 m range");

                far.transform.position = new Vector3(40, 0, 0);
                Step(turret, world, 0.01f);
                Assert.That(turret.Target, Is.SameAs(far));

                // Steeply below the mount, past the barrel's lowest tilt: not a target even though it is closest.
                near.transform.position = new Vector3(0, -30, 15);
                far.transform.position = new Vector3(0, 0, 80);
                Step(turret, world, 0.01f);
                Assert.That(turret.Target, Is.Null, "it cannot tilt that far down");
            });
        }

        [Test]
        public void TurnsFiresAndKillsAnEnemyItCanSee()
        {
            WithTurret((turret, world) =>
            {
                Transform killer = null;
                world.Monsters.Killed += (enemy, by) => killer = by;
                TestMonsters.Spawn(world, 1, health: 2);
                var target = world.Monsters.All[0];
                target.transform.position = new Vector3(12, 0, -15); // behind and to the side: the head has to turn
                for (int i = 0; i < 300 && turret.Kills == 0; i++)
                    Step(turret, world, 0.05f);
                Assert.That(turret.Kills, Is.EqualTo(1));
                Assert.That(world.Monsters.Kills, Is.EqualTo(1));
                Assert.That(killer, Is.SameAs(turret.transform), "the kill is credited to the turret");
                Assert.That(turret.Shots, Is.GreaterThanOrEqualTo(2));
                Assert.That(world.Projectiles.Hits, Is.GreaterThanOrEqualTo(2));
            });
        }

        [Test]
        public void ATallMountSeesOverACrestThatHidesALowOne()
        {
            WithTurret((low, world) =>
            {
                var high = Turret.Create(new Vector3(3, 0, 0), 0, null, "Tower", mountHeight: 4.2f);
                world.Turrets.Add(high);
                var crest = GameObject.CreatePrimitive(PrimitiveType.Cube); // a 2 m bank 10 m out, enemy beyond and below
                crest.transform.position = new Vector3(0, 1, 10);
                crest.transform.localScale = new Vector3(20, 2, 1);
                TestMonsters.Spawn(world, 1, health: 50);
                var enemy = world.Monsters.All[0];
                enemy.transform.position = new Vector3(1.5f, -1, 25);
                for (int i = 0; i < 3; i++)
                    world.Tick(0.01f);
                Assert.That(low.Target, Is.Null, "the bank hides the enemy from the low head");
                Assert.That(high.Target, Is.SameAs(enemy));
                Assert.That(high.Muzzle.position.y, Is.GreaterThan(4));
            });
        }

        [Test]
        public void DoesNotShootThroughWalls()
        {
            WithTurret((turret, world) =>
            {
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.position = new Vector3(0, 2, 10);
                wall.transform.localScale = new Vector3(14, 4, 1);
                TestMonsters.Spawn(world, 1, health: 50);
                var hidden = world.Monsters.All[0];
                hidden.transform.position = new Vector3(0, 0, 20);
                for (int i = 0; i < 10; i++)
                    Step(turret, world, 0.05f);
                Assert.That(turret.Target, Is.Null);
                Assert.That(turret.Shots, Is.Zero);

                Object.DestroyImmediate(wall);
                Step(turret, world, 0.01f);
                Assert.That(turret.Target, Is.SameAs(hidden));
            });
        }
    }
}
