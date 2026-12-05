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
    /// Guns and rounds on open ground without a map (no grid, no terrain), each test in a temporary empty scene, like
    /// <see cref="TurretTests"/>.
    /// </summary>
    public sealed class GunTests
    {
        // A carrier with nothing but a transform.
        private sealed class Holder : IGunHolder
        {
            public Transform transform { get; set; }
        }

        private static void WithCombat(Action<GameWorld, Holder> test)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            GameWorld world = null;
            try
            {
                var holder = new Holder { transform = new GameObject("Shooter").transform };
                world = GameWorld.Create();
                world.Characters.Anchor = holder.transform;
                test(world, holder);
            }
            finally
            {
                world?.Shutdown();
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static GunDefinition NewGun(float rpm = 600)
        {
            var gun = GunDefinition.CreateDefault();
            gun.RoundsPerMinute = rpm;
            return gun;
        }

        // A bullet prefab firing a round fast enough that one tick covers the whole line of targets.
        private static BulletModel NewRound(float damage = 1, int penetration = 0, float keep = 0.6f) =>
            TestBullets.Of(Round(damage, penetration, keep));

        private static ProjectileDefinition Round(float damage, int penetration, float keep)
        {
            var round = ProjectileDefinition.CreateDefault();
            round.Speed = 600;
            round.Damage = damage;
            round.Penetration = penetration;
            round.PenetrationDamageKeep = keep;
            return round;
        }

        // Enemies standing still on the +Z axis at the given distances, ten hit points each.
        private static Monster[] LineUp(GameWorld world, params float[] distances)
        {
            TestMonsters.Spawn(world, distances.Length, health: 10);
            var line = new Monster[distances.Length];
            for (int i = 0; i < distances.Length; i++)
            {
                line[i] = world.Monsters.All[i];
                line[i].transform.position = new Vector3(0, 0, distances[i]);
            }
            Physics.SyncTransforms();
            return line;
        }

        private static readonly Vector3 Muzzle = new Vector3(0, 0.5f, 0);

        private static void Fly(GameWorld world)
        {
            for (int i = 0; i < 5 && world.Projectiles.BulletsInFlight > 0; i++)
                world.Tick(0.02f);
        }

        [Test]
        public void KeepsItsRateOfFire()
        {
            WithCombat((world, holder) =>
            {
                var gun = new Gun(NewGun(rpm: 600), holder);
                Assert.That(gun.Definition.Interval, Is.EqualTo(0.1f).Within(1e-5f));
                Assert.That(gun.TryFire(world, Muzzle, Vector3.forward), Is.True);
                Assert.That(gun.TryFire(world, Muzzle, Vector3.forward), Is.False, "still cooling down");
                gun.Tick(0.06f);
                Assert.That(gun.TryFire(world, Muzzle, Vector3.forward), Is.False);
                gun.Tick(0.05f);
                Assert.That(gun.TryFire(world, Muzzle, Vector3.forward), Is.True);
                Assert.That(gun.Shots, Is.EqualTo(2));
                Assert.That(world.Projectiles.Shots, Is.EqualTo(2));
                Assert.That(world.Effects.FoliageWaves, Is.EqualTo(2), "a foliage wave on every shot");

                // A long pause does not bank shots.
                gun.Tick(5);
                Assert.That(gun.TryFire(world, Muzzle, Vector3.forward), Is.True);
                Assert.That(gun.TryFire(world, Muzzle, Vector3.forward), Is.False);
            });
        }

        [Test]
        public void APiercingRoundPassesThroughEnemiesLosingDamage()
        {
            WithCombat((world, holder) =>
            {
                var bullet = NewRound(damage: 2, penetration: 1, keep: 0.5f);
                var line = LineUp(world, 10, 13, 16);
                Assert.That(new Gun(NewGun(), holder, bullet).TryFire(world, Muzzle, Vector3.forward), Is.True);
                Fly(world);
                Assert.That(line[0].Health, Is.EqualTo(8).Within(1e-4f), "full damage");
                Assert.That(line[1].Health, Is.EqualTo(9).Within(1e-4f), "half damage after passing through one");
                Assert.That(line[2].Health, Is.EqualTo(10), "penetration used up: it stopped in the second");
                Assert.That(world.Projectiles.Hits, Is.EqualTo(2));
                Assert.That(world.Projectiles.BulletsInFlight, Is.Zero);
            });
        }

        [Test]
        public void WallsStopRoundsWhateverTheirPenetration()
        {
            WithCombat((world, holder) =>
            {
                var bullet = NewRound(penetration: 5);
                var line = LineUp(world, 10, 16);
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.position = new Vector3(0, 1, 13);
                wall.transform.localScale = new Vector3(4, 2, 0.5f);
                Physics.SyncTransforms();
                new Gun(NewGun(), holder, bullet).TryFire(world, Muzzle, Vector3.forward);
                Fly(world);
                Assert.That(line[0].Health, Is.EqualTo(9));
                Assert.That(line[1].Health, Is.EqualTo(10), "the wall stopped it");
                Assert.That(world.Projectiles.BulletsInFlight, Is.Zero);
            });
        }

        [Test]
        public void RoundsScatterWithinTheGunsSpreadEvenlyRoundTheAim()
        {
            Vector3 aim = new Vector3(1, 0.2f, 0.5f).normalized;
            Assert.That(Gun.Scatter(aim, 0, 0.7f, 0.3f), Is.EqualTo(aim), "no spread: straight");
            var random = new System.Random(11);
            float widest = 0;
            int left = 0, right = 0, up = 0, down = 0;
            Vector3 side = Vector3.Cross(aim, Vector3.up).normalized, lift = Vector3.Cross(side, aim);
            for (int i = 0; i < 500; i++)
            {
                Vector3 shot = Gun.Scatter(aim, 4, (float)random.NextDouble(), (float)random.NextDouble());
                float off = Vector3.Angle(aim, shot);
                Assert.That(off, Is.LessThanOrEqualTo(4.001f));
                widest = Mathf.Max(widest, off);
                if (Vector3.Dot(shot, side) > 0) right++; else left++;
                if (Vector3.Dot(shot, lift) > 0) up++; else down++;
            }
            Assert.That(widest, Is.GreaterThan(3.8f), "reaches the cone's edge");
            Assert.That(Mathf.Min(left, right, up, down), Is.GreaterThan(180), "every way round");
            Assert.That(Vector3.Angle(Vector3.up, Gun.Scatter(Vector3.up, 4, 1, 0.5f)), Is.EqualTo(4).Within(0.01f), "straight up too");
        }

        [Test]
        public void TheTurretGunScattersAndTheRifleDoesNot()
        {
            var turret = UnityEditor.AssetDatabase.LoadAssetAtPath<GunDefinition>("Assets/Map Resources/Guns/Turret MG.asset");
            var rifle = UnityEditor.AssetDatabase.LoadAssetAtPath<GunDefinition>("Assets/Map Resources/Guns/Rifle.asset");
            Assert.That(turret.Spread, Is.GreaterThan(0));
            Assert.That(rifle.Spread, Is.Zero, "the player's aim sway is the rifle's scatter");
            Assert.That(turret.FireShock.Hold, Is.GreaterThan(turret.Interval), "the grass stays down between the turret's shots");
            Assert.That(rifle.FireShock.Hold, Is.Zero);
            var fresh = GunDefinition.CreateDefault();
            Assert.That(fresh.Spread, Is.Zero);
            Object.DestroyImmediate(fresh);
        }

        [Test]
        public void TheFireWaveStartsAtTheMuzzlePlusItsOffset()
        {
            WithCombat((world, holder) =>
            {
                var definition = NewGun();
                var gun = new Gun(definition, holder);
                gun.TryFire(world, Muzzle, Vector3.forward);
                Assert.That(Vector3.Distance(world.Projectiles.LastFireWaveOrigin, Muzzle), Is.LessThan(1e-4f), "no offset: the muzzle tip");

                // Aiming along +X: forward is +X, right is -Z, up stays up.
                definition.FireShock = definition.FireShock.WithOffset(new Vector3(0.2f, 0.1f, 0.5f));
                gun.Tick(1);
                gun.TryFire(world, Muzzle, Vector3.right);
                Vector3 expected = Muzzle + new Vector3(0.5f, 0.1f, -0.2f);
                Assert.That(Vector3.Distance(world.Projectiles.LastFireWaveOrigin, expected), Is.LessThan(1e-4f));
            });
        }

        [Test]
        public void AnEmptyMagazineReloadsBeforeTheNextShot()
        {
            WithCombat((world, holder) =>
            {
                var definition = NewGun(rpm: 600);
                definition.MagazineSize = 3;
                definition.ReloadSeconds = 1;
                var gun = new Gun(definition, holder);
                float started = -1;
                int finished = 0;
                gun.ReloadStarted += seconds => started = seconds;
                gun.ReloadFinished += () => finished++;
                Assert.That(gun.Ammo, Is.EqualTo(3), "starts full");
                for (int i = 0; i < 3; i++)
                {
                    Assert.That(gun.TryFire(world, Muzzle, Vector3.forward), Is.True, $"round {i + 1}");
                    gun.Tick(0.1f);
                }
                Assert.That(gun.Ammo, Is.Zero);
                Assert.That(gun.Reloading, Is.True, "the last round starts the reload");
                Assert.That(started, Is.EqualTo(1));
                Assert.That(gun.TryFire(world, Muzzle, Vector3.forward), Is.False, "no shots while reloading");
                gun.Tick(0.5f);
                Assert.That(gun.ReloadProgress, Is.EqualTo(0.6f).Within(0.01f));
                Assert.That(gun.TryFire(world, Muzzle, Vector3.forward), Is.False);
                gun.Tick(0.45f);
                Assert.That(gun.Reloading, Is.False);
                Assert.That(finished, Is.EqualTo(1));
                Assert.That(gun.Ammo, Is.EqualTo(3));
                Assert.That(gun.TryFire(world, Muzzle, Vector3.forward), Is.True);
                Assert.That(world.Projectiles.Shots, Is.EqualTo(4));
            });
        }

        [Test]
        public void ReloadingByHandOnlyWhenTheMagazineIsNotFull()
        {
            WithCombat((world, holder) =>
            {
                var definition = NewGun();
                definition.MagazineSize = 5;
                definition.ReloadSeconds = 0.5f;
                var gun = new Gun(definition, holder);
                Assert.That(gun.StartReload(), Is.False, "full: nothing to do");
                gun.TryFire(world, Muzzle, Vector3.forward);
                Assert.That(gun.StartReload(), Is.True);
                Assert.That(gun.StartReload(), Is.False, "already reloading");
                gun.Tick(0.6f);
                Assert.That(gun.Ammo, Is.EqualTo(5));

                // A gun without a magazine never runs dry or reloads.
                var endless = new Gun(NewGun(rpm: 6000), holder);
                for (int i = 0; i < 50; i++)
                {
                    Assert.That(endless.TryFire(world, Muzzle, Vector3.forward), Is.True);
                    endless.Tick(0.02f);
                }
                Assert.That(endless.StartReload(), Is.False);
                Assert.That(endless.Reloading, Is.False);
            });
        }

        [Test]
        public void WeightSlowsWalkingAndTurning()
        {
            var gun = GunDefinition.CreateDefault();
            gun.Weight = 0;
            Assert.That(gun.MoveSpeedFactor, Is.EqualTo(1));
            Assert.That(gun.TurnSpeedFactor, Is.EqualTo(1));
            gun.Weight = 4;
            Assert.That(gun.MoveSpeedFactor, Is.EqualTo(0.84f).Within(1e-4f));
            Assert.That(gun.TurnSpeedFactor, Is.EqualTo(1 / 1.2f).Within(1e-4f));
            gun.Weight = 15;
            Assert.That(gun.TurnSpeedFactor, Is.LessThan(0.6f));
            gun.Weight = 100;
            Assert.That(gun.MoveSpeedFactor, Is.EqualTo(GunDefinition.MinMoveFactor), "never slower than the floor");
            Object.DestroyImmediate(gun);
        }

        [Test]
        public void RoundsPassTheShootersOwnCollidersAndCreditItTheKill()
        {
            WithCombat((world, holder) =>
            {
                // A shield on the shooter, right in front of the muzzle.
                var shield = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shield.transform.SetParent(holder.transform, false);
                shield.transform.localPosition = new Vector3(0, 0.5f, 1);
                var bullet = NewRound(damage: 10);
                var line = LineUp(world, 10);
                Transform killer = null;
                world.Monsters.Killed += (enemy, by) => killer = by;
                new Gun(NewGun(), holder, bullet).TryFire(world, Muzzle, Vector3.forward);
                Fly(world);
                Assert.That(world.Monsters.Kills, Is.EqualTo(1));
                Assert.That(line[0].Alive, Is.False);
                Assert.That(killer, Is.SameAs(holder.transform));
            });
        }

        [Test]
        public void AHostileRoundPassesThroughOrdinaryTriggersAndHitsThePlayer()
        {
            WithCombat((world, holder) =>
            {
                holder.transform.gameObject.AddComponent<Monster>();
                var volume = new GameObject("Unrelated trigger");
                volume.transform.position = Muzzle + Vector3.forward * 2;
                volume.AddComponent<BoxCollider>().isTrigger = true;
                var player = new GameObject("Player").AddComponent<Player>();
                player.transform.position = Vector3.forward * 7;
                PlayerProjectileTarget.AddTo(player);

                IDamageable hit = null;
                world.Projectiles.Hit += (target, damage) => hit = target;
                var gun = new Gun(NewGun(), holder, NewRound());
                Assert.That(gun.TryFire(world, Muzzle, Vector3.forward), Is.True);
                Fly(world);
                Assert.That(hit, Is.SameAs(player.GetComponentInChildren<PlayerProjectileTarget>()));
                Assert.That(world.Projectiles.Hits, Is.EqualTo(1));
                Assert.That(world.Projectiles.BulletsInFlight, Is.Zero);
            });
        }
    }
}
