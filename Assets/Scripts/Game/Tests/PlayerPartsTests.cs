using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PWTA.MapTool;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>
    /// The player's parts on their own, with no player, devices or Play mode: what the aim locks on, which targets the
    /// world hands out, and the route follower on a baked grid.
    /// </summary>
    public sealed class PlayerPartsTests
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
                world.Characters.Anchor = new GameObject("Anchor").transform;
                test(world);
            }
            finally
            {
                world?.Shutdown();
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static Monster SpawnAt(GameWorld world, Vector3 position)
        {
            TestMonsters.Spawn(world, 1, health: 10);
            Monster monster = world.Monsters.All[world.Monsters.All.Count - 1];
            monster.transform.position = position;
            Physics.SyncTransforms();
            return monster;
        }

        private static Ray Down(Vector3 at) => new Ray(at + Vector3.up * 20, Vector3.down);

        [Test]
        public void PlayerPrefabCarriesTheDefaultWeaponWithItsSpecsMuzzleAndLight()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Prefab/PlayerCharacter.prefab");
            var player = prefab.GetComponent<Player>();
            HeldGun weapon = player.Weapon;
            Assert.That(weapon, Is.Not.Null, "the player carries a weapon prefab");
            Assert.That(AssetDatabase.GetAssetPath(weapon), Is.EqualTo(MainCharacterSetup.WeaponPrefabPath));
            Assert.That(weapon.Definition, Is.Not.Null);
            Assert.That(weapon.Muzzle, Is.Not.Null);
            Assert.That(weapon.Muzzle.IsChildOf(weapon.transform), Is.True);
            Assert.That(weapon.HasLeftGrip, Is.True);
            var flash = weapon.Muzzle.GetComponent<Light>();
            Assert.That(flash, Is.Not.Null);
            Assert.That(flash.enabled, Is.False, "the muzzle light starts off");

            var character = AssetDatabase.LoadAssetAtPath<GameObject>(MainCharacterSetup.PrefabPath);
            Assert.That(character.GetComponentInChildren<HeldGun>(true), Is.Null, "the character model holds no gun of its own");
            Assert.That(player.Loadout.Gun.Definition, Is.SameAs(weapon.Definition), "the gun's specs come from the weapon prefab");
        }

        [Test]
        public void TheHeldGunPulsesItsMuzzleLight()
        {
            var rifle = Object.Instantiate(AssetDatabase.LoadAssetAtPath<HeldGun>(MainCharacterSetup.WeaponPrefabPath));
            try
            {
                var flash = rifle.Muzzle.GetComponent<Light>();
                rifle.StopFlash();
                rifle.Flash();
                Assert.That(flash.enabled, Is.True);
                rifle.TickFlash(rifle.FlashSeconds * 0.6f);
                Assert.That(flash.enabled, Is.True);
                rifle.TickFlash(rifle.FlashSeconds * 0.6f);
                Assert.That(flash.enabled, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(rifle.gameObject);
            }
        }

        [Test]
        public void AimLocksOnAnEnemyAndOtherwiseOnTheGroundOrAlongTheRay()
        {
            WithWorld(world =>
            {
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.transform.localScale = Vector3.one * 10; // 100 m
                Monster monster = SpawnAt(world, new Vector3(0, 0, 10));
                var aim = new PlayerAim(Team.Player);

                aim.Update(Down(monster.Center), Vector3.zero, 50);
                Assert.That(aim.Target, Is.SameAs(monster), "a hostile target under the ray");
                Assert.That(aim.Point, Is.EqualTo(monster.Center));
                Assert.That(aim.HasAim, Is.True);
                Assert.That(aim.Yaw, Is.EqualTo(0).Within(0.5f), "straight ahead (+Z)");

                aim.Update(Down(new Vector3(10, 0, 0)), Vector3.zero, 50);
                Assert.That(aim.Target, Is.Null);
                Assert.That(aim.Point.y, Is.EqualTo(PlayerAim.GroundAimHeight).Within(1e-3f), "ground point raised to a monster's middle");
                Assert.That(aim.Yaw, Is.EqualTo(90).Within(0.5f));

                // Monsters are not hostile to monsters: one on their team aims at the ground under it.
                var monsterTeam = new PlayerAim(Team.Monster);
                monsterTeam.Update(Down(monster.Center), Vector3.zero, 50);
                Assert.That(monsterTeam.Target, Is.Null);

                // Nothing under the ray: a point along it, the given reach past the shooter.
                aim.Update(new Ray(new Vector3(0, 5, 0), Vector3.up), Vector3.zero, 50);
                Assert.That(aim.Point, Is.EqualTo(new Vector3(0, 60, 0)));
                Assert.That(aim.HasAim, Is.False, "straight up gives no direction on the ground");

                aim.Update(null, Vector3.zero, 50);
                Assert.That(aim.HasAim, Is.False, "no cursor, no aim");
            });
        }

        [Test]
        public void TheWorldHandsOutOnlyLivingActiveHostileTargets()
        {
            WithWorld(world =>
            {
                Monster alive = SpawnAt(world, new Vector3(0, 0, 10));
                Monster dead = SpawnAt(world, new Vector3(5, 0, 10));
                Monster away = SpawnAt(world, new Vector3(-5, 0, 10));
                dead.TakeDamage(new DamageInfo(100, Team.Player));
                away.gameObject.SetActive(false);
                var found = new List<ITarget>();

                world.CollectTargets(Team.Player, found);
                Assert.That(found, Is.EquivalentTo(new ITarget[] { alive }));
                world.CollectTargets(Team.Monster, found);
                Assert.That(found, Is.Empty, "monsters are on their own side");
                world.CollectTargets(Team.Neutral, found);
                Assert.That(found, Is.EquivalentTo(new ITarget[] { alive }), "neutral fights everyone");
            });
        }

        [Test]
        public void TheShooterThatKilledIsCredited()
        {
            WithWorld(world =>
            {
                Monster monster = SpawnAt(world, new Vector3(0, 0, 10));
                var turret = Turret.Create(new Vector3(30, 0, 0), 0);
                ITarget reported = null;
                Transform by = null;
                world.Killed += (victim, killer) => { reported = victim; by = killer; };

                monster.TakeDamage(new DamageInfo(100, Team.Player, source: turret.transform));
                Assert.That(reported, Is.SameAs(monster));
                Assert.That(by, Is.SameAs(turret.transform));
                Assert.That(turret.Kills, Is.EqualTo(1), "told by the world, not by its manager (it was never added)");
            });
        }

        [Test]
        public void TheRouteGoesAroundAWallFallsBackFromABlockedCellAndRefusesTheUnreachable()
        {
            MapTestMaps.WithFlatMap("RouteTest", f =>
            {
                MapNavigationAuthoring.AddManualBlock(f.Map, new Rect(50, 20, 4, 60)); // a wall x 50..54, z 20..80
                MapNavigationAuthoring.AddManualBlock(f.Map, new Rect(80, 80, 30, 30)); // a block too big to fall back from
                var grid = MapNavigationAuthoring.Bake(f.Map);
                var status = new StatusLine();
                var motor = new GridMotor(f.Map, grid, f.Character);
                var route = new RouteFollower(motor, status);
                var body = new GameObject("Walker").transform;
                try
                {
                    body.position = f.At(40, 50);
                    Assert.That(route.PlanTo(body.position, f.At(64, 50)), Is.True);
                    Assert.That(route.Active, Is.True);
                    Assert.That(route.Points.Count, Is.GreaterThan(1), "it bends around the wall");
                    for (int i = 0; i < 2000 && route.Active; i++)
                    {
                        route.Advance(body, 4 * 0.05f);
                        motor.Stand(body, 0);
                        Assert.That(grid.IsWalkable(f.Character, body.position), Is.True, $"step {i} stays on open cells");
                    }
                    Assert.That(route.Active, Is.False);
                    Assert.That(Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(64, 50)), Is.LessThan(0.6f));
                    Assert.That(status.Text, Is.EqualTo("Arrived."));

                    // Into the wall: the nearest open cell within 4 m on the walker's side.
                    Assert.That(route.PlanTo(body.position, f.At(52, 50)), Is.True);
                    Assert.That(grid.IsWalkable(f.Character, route.Destination), Is.True);
                    StringAssert.Contains("using nearest reachable cell", status.Text);
                    route.Clear();

                    // The middle of the big block: nothing open within 4 m.
                    Assert.That(route.PlanTo(body.position, f.At(95, 95)), Is.False);
                    Assert.That(route.Active, Is.False);
                    Assert.That(route.TryGetRejectedPoint(out Vector3 rejected), Is.True);
                    Assert.That(rejected.x, Is.EqualTo(95).Within(1e-3f));
                    StringAssert.StartsWith("Destination blocked", status.Text);
                }
                finally
                {
                    Object.DestroyImmediate(body.gameObject);
                }
            });
        }
    }
}
