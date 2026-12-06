using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>The muzzle shock: a torn blast of bent air each shot pushes out (settings per gun, the effect's own timing).</summary>
    public sealed class MuzzleDistortionTests
    {
        private sealed class Holder : IGunHolder
        {
            public Transform transform { get; set; }
        }

        [Test]
        public void EveryShotOfAGunWithAShockSendsOneAndAGunWithoutSendsNone()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            GameWorld world = null;
            var loud = GunDefinition.CreateDefault();
            var quiet = GunDefinition.CreateDefault();
            try
            {
                var holder = new Holder { transform = new GameObject("Shooter").transform };
                world = GameWorld.Create();
                world.Characters.Anchor = holder.transform;
                quiet.FireDistortion = MuzzleDistortionSettings.Default.WithStrength(0);

                world.Projectiles.Fire(new Gun(loud, holder), Vector3.up, Vector3.forward);
                world.Projectiles.Fire(new Gun(loud, holder), Vector3.up, Vector3.forward);
                Assert.That(world.Effects.Distortions, Is.EqualTo(2));
                world.Projectiles.Fire(new Gun(quiet, holder), Vector3.up, Vector3.forward);
                Assert.That(world.Effects.Distortions, Is.EqualTo(2), "strength 0: none");
                Assert.That(world.Effects.DistortionCount, Is.Zero, "Edit Mode counts but draws nothing");
            }
            finally
            {
                world?.Shutdown();
                Object.DestroyImmediate(loud);
                Object.DestroyImmediate(quiet);
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void TheBlastPopsOutAtOnceAndDiesAwayFastOnTime()
        {
            var quad = new GameObject("Quad", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                MuzzleDistortion released = null;
                var blast = new MuzzleDistortion(quad.GetComponent<MeshRenderer>(), done => released = done);
                var shock = new MuzzleDistortionSettings(0.1f, 1, 0.1f, forward: 0.5f);
                blast.Start(shock.Origin(Vector3.zero, Vector3.right * 3), Vector3.right, shock, tear: 4.2f);
                Assert.That(quad.transform.position, Is.EqualTo(new Vector3(0.5f, 0, 0)), "ahead of the muzzle along the shot");
                Assert.That(quad.transform.localScale.x, Is.EqualTo(MuzzleDistortion.QuadMargin).Within(1e-5f));
                Assert.That(blast.Spread, Is.EqualTo(MuzzleDistortion.StartSpread), "already a third of its size on the shot");
                Assert.That(blast.Fade, Is.EqualTo(0.5f), "already half strength on the shot");

                Assert.That(blast.Tick(0.012f), Is.False);
                Assert.That(blast.Fade, Is.EqualTo(1).Within(1e-4f), "full strength within the first eighth");
                Assert.That(blast.Tick(0.038f), Is.False);
                Assert.That(blast.Spread, Is.GreaterThan(0.9f), "half its life: nearly full size");
                Assert.That(blast.Fade, Is.LessThan(0.35f), "half its life: mostly gone");
                Assert.That(blast.Tick(0.051f), Is.True, "over after its seconds");
                Assert.That(blast.Spread, Is.EqualTo(1).Within(1e-5f));
                Assert.That(blast.Fade, Is.Zero.Within(1e-5f));

                blast.Remove();
                Assert.That(released, Is.SameAs(blast), "back to its pool");
                Assert.That(quad.GetComponent<MeshRenderer>().enabled, Is.False);
            }
            finally
            {
                Object.DestroyImmediate(quad);
            }
        }

        [Test]
        public void TheRifleAndTurretShowABlastAndTheTurretsIsWidest()
        {
            MuzzleDistortionSettings Of(string gun) =>
                AssetDatabase.LoadAssetAtPath<GunDefinition>($"Assets/Map Resources/Guns/{gun}.asset").FireDistortion;
            MuzzleDistortionSettings turret = Of("Turret MG"), rifle = Of("Rifle"), blaster = Of("Robot Blaster");
            // Values are tuned in the editor (the blaster's is off); only what must hold is checked: the player's gun and the
            // turret show one, and the turret's is widest.
            Assert.That(turret.Strength, Is.GreaterThan(0));
            Assert.That(rifle.Strength, Is.GreaterThan(0));
            Assert.That(turret.Radius, Is.GreaterThan(rifle.Radius).And.GreaterThan(blaster.Radius), "the turret's blast is widest");
            Assert.That(turret.Seconds, Is.LessThan(60f / 1000 * 3), "a fast gun's rings do not pile up");
        }

        [Test]
        public void TheGameWorldPrefabHasTheDistortionMaterial()
        {
            var world = AssetDatabase.LoadAssetAtPath<GameWorld>("Assets/Map Resources/Game World.prefab");
            Material material = world.EffectSettings.MuzzleDistortion;
            Assert.That(material, Is.Not.Null);
            Assert.That(material.shader.name, Is.EqualTo("Planting Day/Muzzle Distortion"));
            Assert.That(material.shader.isSupported, Is.True);
        }
    }
}
