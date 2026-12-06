using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>Bullet prefabs (<see cref="BulletModel"/>): copies in flight, pools per prefab, and who chooses which.</summary>
    public sealed class BulletTests
    {
        private sealed class Holder : IGunHolder
        {
            public Transform transform { get; set; }
        }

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

        // A bullet "prefab" in the test scene with a body and a trail, firing a round at speed m/s.
        private static BulletModel Prefab(string name, float speed = 600)
        {
            var round = ProjectileDefinition.CreateDefault();
            round.Speed = speed;
            BulletModel model = BulletModel.Create(name, round, null, null, Color.red);
            model.gameObject.SetActive(false);
            return model;
        }

        private static BulletModel[] CopiesOf(GameWorld world, BulletModel prefab) =>
            world.Projectiles.Root.GetComponentsInChildren<BulletModel>(true).Where(copy => copy.name == prefab.name).ToArray();

        [Test]
        public void EachRoundFliesACopyOfItsPrefabAndCopiesArePooledPerPrefab()
        {
            WithWorld(world =>
            {
                BulletModel a = Prefab("A"), b = Prefab("B");
                world.Projectiles.Fire(a, new Vector3(0, 0.5f, 0), Vector3.right, null, default);
                BulletModel copy = CopiesOf(world, a).Single();
                Assert.That(copy, Is.Not.SameAs(a), "a copy flies, not the prefab");
                Assert.That(copy.gameObject.activeSelf, Is.True);
                Assert.That(Vector3.Angle(copy.transform.forward, Vector3.right), Is.LessThan(0.01f), "+Z along the flight");
                Assert.That(copy.Body.enabled && copy.Trail.emitting, Is.True);

                for (int i = 0; i < 5 && world.Projectiles.BulletsInFlight > 0; i++)
                    world.Tick(0.05f); // 70 m at 600 m/s: spent on open ground
                Assert.That(world.Projectiles.FadingTrails, Is.EqualTo(1));
                Assert.That(copy.Body.enabled, Is.False, "the body hides when the round lands");
                Assert.That(copy.Trail.emitting, Is.False);
                world.Tick(copy.TrailTime + 0.01f);
                Assert.That(copy.gameObject.activeSelf, Is.False, "parked once the trail faded");

                world.Projectiles.Fire(a, Vector3.up, Vector3.forward, null, default);
                Assert.That(world.Projectiles.BulletCopies, Is.EqualTo(1), "the parked copy flies again");
                world.Projectiles.Fire(b, Vector3.up, Vector3.forward, null, default);
                Assert.That(CopiesOf(world, b).Length, Is.EqualTo(1), "another prefab: its own copy");
                world.Projectiles.Fire(null, Vector3.up, Vector3.forward, null, default);
                Assert.That(world.Projectiles.BulletCopies, Is.EqualTo(3), "no prefab: a copy of the default bullet");
                Assert.That(world.Projectiles.DefaultBullet.Definition.Damage, Is.EqualTo(1));
            });
        }

        [Test]
        public void CarriersFireTheBulletPrefabTheyChoose()
        {
            WithWorld(world =>
            {
                BulletModel bullet = Prefab("Slow", speed: 300);
                var holder = new Holder { transform = new GameObject("Shooter").transform };
                var gun = new Gun(null, holder, bullet);
                Assert.That(gun.Bullet, Is.SameAs(bullet));
                Assert.That(gun.Projectile.Speed, Is.EqualTo(300), "range and speed come from the bullet");
                Assert.That(new Gun(null, holder).Projectile.Speed, Is.EqualTo(45), "no bullet: a default round");

                Assert.That(Turret.Create(new Vector3(0, 0, -5), 0, bullet: bullet).Gun.Bullet, Is.SameAs(bullet));

                var held = new GameObject("Weapon").AddComponent<HeldGun>();
                var fields = new SerializedObject(held);
                fields.FindProperty("bullet").objectReferenceValue = bullet;
                fields.ApplyModifiedPropertiesWithoutUndo();
                var weapon = new PlayerWeapon(holder);
                weapon.Equip(held);
                Assert.That(weapon.Gun.Bullet, Is.SameAs(bullet), "the weapon prefab's bullet");

                var bare = new GameObject("Bare").AddComponent<BulletModel>();
                Assert.That(bare.Definition, Is.Not.Null, "a bullet without specs fires a default round");
            });
        }

        [Test]
        public void TheWeaponsChooseTheirBulletPrefabs()
        {
            var rifleBullet = AssetDatabase.LoadAssetAtPath<BulletModel>("Assets/Weapons/Bullets/Rifle Bullet.prefab");
            var heavyBullet = AssetDatabase.LoadAssetAtPath<BulletModel>("Assets/Weapons/Bullets/Heavy Bullet.prefab");
            foreach (var bullet in new[] { rifleBullet, heavyBullet })
            {
                Assert.That(bullet, Is.Not.Null);
                Assert.That(bullet.Definition.name, Is.EqualTo(bullet.name), "each prefab fires its own specs");
                Assert.That(bullet.Body, Is.Not.Null);
                Assert.That(bullet.Trail, Is.Not.Null);
                Assert.That(bullet.GetComponentsInChildren<Collider>(true), Is.Empty);
            }
            foreach (string weapon in new[] { "Assets/Weapons/Prefabs/K17.prefab", "Assets/Weapons/Prefabs/Rifle.prefab" })
                Assert.That(AssetDatabase.LoadAssetAtPath<HeldGun>(weapon).Bullet, Is.SameAs(rifleBullet), weapon);
            var robot = AssetDatabase.LoadAssetAtPath<RobotSphereEnemy>("Assets/Map Resources/Monsters/Robot Sphere Enemy.prefab");
            Assert.That(new SerializedObject(robot).FindProperty("bullet").objectReferenceValue, Is.SameAs(rifleBullet));
        }

        [Test]
        public void RicochetProbabilityIncreasesAtMoreAcuteGrazingAngles()
        {
            Vector3 normal = Vector3.up;
            Vector3 acute5 = new Vector3(Mathf.Cos(5f * Mathf.Deg2Rad), -Mathf.Sin(5f * Mathf.Deg2Rad), 0f);
            Vector3 mid25 = new Vector3(Mathf.Cos(25f * Mathf.Deg2Rad), -Mathf.Sin(25f * Mathf.Deg2Rad), 0f);
            Vector3 steep60 = new Vector3(Mathf.Cos(60f * Mathf.Deg2Rad), -Mathf.Sin(60f * Mathf.Deg2Rad), 0f);

            float p5 = Bullet.RicochetProbability(acute5, normal, 50f, 0.85f);
            float p25 = Bullet.RicochetProbability(mid25, normal, 50f, 0.85f);
            float p60 = Bullet.RicochetProbability(steep60, normal, 50f, 0.85f);
            float p90 = Bullet.RicochetProbability(Vector3.down, normal, 50f, 0.85f);

            Assert.That(p5, Is.GreaterThan(p25), "more acute angle has higher ricochet chance");
            Assert.That(p25, Is.GreaterThan(0.1f));
            Assert.That(p60, Is.Zero, "angles beyond maxAngle do not ricochet");
            Assert.That(p90, Is.Zero, "perpendicular hit never ricochets");
        }

        [Test]
        public void GrazingRoundRicochetsOffGroundAndKeepsFlying()
        {
            WithWorld(world =>
            {
                var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.transform.position = new Vector3(5f, 499.5f, 0f);
                floor.transform.localScale = new Vector3(20f, 1f, 10f);
                try
                {
                    BulletModel model = Prefab("RicochetFloor", speed: 40f);
                    model.Definition.MaxRicochets = 1;
                    model.Definition.RicochetMaxAngle = 89f;
                    model.Definition.RicochetMaxChance = 1f;
                    model.Definition.RicochetSpread = 0f;

                    // Shallow 5-degree downward shot hits the floor around x=2.3 and bounces upward
                    UnityEngine.Random.InitState(42);
                    Vector3 dir = new Vector3(Mathf.Cos(5f * Mathf.Deg2Rad), -Mathf.Sin(5f * Mathf.Deg2Rad), 0f);
                    world.Projectiles.Fire(model, new Vector3(0f, 500.2f, 0f), dir, null, default);

                    world.Tick(0.15f);
                    Assert.That(world.Projectiles.Ricochets, Is.EqualTo(1), "bullet ricocheted off the floor");
                    Assert.That(world.Projectiles.BulletsInFlight, Is.EqualTo(1), "ricocheted bullet stays in flight");
                }
                finally
                {
                    Object.DestroyImmediate(floor);
                }
            });
        }
    }
}
