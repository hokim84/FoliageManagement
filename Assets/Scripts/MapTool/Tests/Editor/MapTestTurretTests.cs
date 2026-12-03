using System;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PWTA.MapTool
{
    /// <summary>
    /// Turret tests on open ground without a map (no grid, no terrain): building a test map has crashed the GPU in the
    /// editor, and the turret needs only colliders and the combat's enemies. Each test runs in a temporary empty scene.
    /// </summary>
    public sealed class MapTestTurretTests
    {
        private static void WithTurret(Action<MapTestTurret, MapPlayTesterCombat> test)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var player = new GameObject("Player").transform;
                player.position = new Vector3(0, 0, -20);
                var combat = new GameObject("Combat").AddComponent<MapPlayTesterCombat>();
                combat.Setup(player, null, null, null);
                var turret = MapTestTurret.Create(Vector3.zero, 0);
                turret.Bind(combat);
                test(turret, combat);
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void Step(MapTestTurret turret, MapPlayTesterCombat combat, float dt)
        {
            combat.Tick(dt);
            Physics.SyncTransforms();
            turret.Tick(dt);
        }

        [Test]
        public void TargetsTheNearestEnemyInRangeAndIgnoresFartherOnes()
        {
            WithTurret((turret, combat) =>
            {
                combat.SpawnEnemies(2, health: 50);
                MapTestEnemy near = combat.Enemies[0], far = combat.Enemies[1];
                near.transform.position = new Vector3(0, 0, 30);
                far.transform.position = new Vector3(60, 0, 0);
                Step(turret, combat, 0.01f);
                Assert.That(turret.Target, Is.SameAs(near));

                near.transform.position = new Vector3(0, 0, 80);
                Step(turret, combat, 0.01f);
                Assert.That(turret.Target, Is.Null, "the one at 60 m is out of the 50 m range");

                far.transform.position = new Vector3(40, 0, 0);
                Step(turret, combat, 0.01f);
                Assert.That(turret.Target, Is.SameAs(far));
            });
        }

        [Test]
        public void TurnsFiresAndKillsAnEnemyItCanSee()
        {
            WithTurret((turret, combat) =>
            {
                Transform killer = null;
                combat.EnemyKilled += (enemy, by) => killer = by;
                combat.SpawnEnemies(1, health: 2);
                var target = combat.Enemies[0];
                target.transform.position = new Vector3(12, 0, -15); // behind and to the side: the head has to turn
                for (int i = 0; i < 300 && turret.Kills == 0; i++)
                    Step(turret, combat, 0.05f);
                Assert.That(turret.Kills, Is.EqualTo(1));
                Assert.That(combat.Kills, Is.EqualTo(1));
                Assert.That(killer, Is.SameAs(turret.transform), "the kill is credited to the turret");
                Assert.That(turret.Shots, Is.GreaterThanOrEqualTo(2));
                Assert.That(combat.Hits, Is.GreaterThanOrEqualTo(2));
            });
        }

        [Test]
        public void ATallMountSeesOverACrestThatHidesALowOne()
        {
            WithTurret((low, combat) =>
            {
                var high = MapTestTurret.Create(new Vector3(3, 0, 0), 0, null, "Tower", mountHeight: 4.2f);
                high.Bind(combat);
                var crest = GameObject.CreatePrimitive(PrimitiveType.Cube); // a 2 m bank 10 m out, enemy beyond and below
                crest.transform.position = new Vector3(0, 1, 10);
                crest.transform.localScale = new Vector3(20, 2, 1);
                combat.SpawnEnemies(1, health: 50);
                var enemy = combat.Enemies[0];
                enemy.transform.position = new Vector3(1.5f, -1, 25);
                for (int i = 0; i < 3; i++)
                {
                    combat.Tick(0.01f);
                    Physics.SyncTransforms();
                    low.Tick(0.01f);
                    high.Tick(0.01f);
                }
                Assert.That(low.Target, Is.Null, "the bank hides the enemy from the low head");
                Assert.That(high.Target, Is.SameAs(enemy));
                Assert.That(high.Muzzle.position.y, Is.GreaterThan(4));
            });
        }

        [Test]
        public void DoesNotShootThroughWalls()
        {
            WithTurret((turret, combat) =>
            {
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.position = new Vector3(0, 2, 10);
                wall.transform.localScale = new Vector3(14, 4, 1);
                combat.SpawnEnemies(1, health: 50);
                var hidden = combat.Enemies[0];
                hidden.transform.position = new Vector3(0, 0, 20);
                for (int i = 0; i < 10; i++)
                    Step(turret, combat, 0.05f);
                Assert.That(turret.Target, Is.Null);
                Assert.That(turret.Shots, Is.Zero);

                Object.DestroyImmediate(wall);
                Step(turret, combat, 0.01f);
                Assert.That(turret.Target, Is.SameAs(hidden));
            });
        }
    }
}
