using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>Camera shake from gunfire: the shake itself, who feels which shots, and the guns' values.</summary>
    public sealed class RecoilShakeTests
    {
        private sealed class Holder : IGunHolder
        {
            public Transform transform { get; set; }
        }

        // Records what it was told.
        private sealed class FakeCamera : ICameraShake
        {
            public readonly List<(float trauma, Vector3 kick)> Shakes = new List<(float, Vector3)>();
            public void Shake(float trauma, Vector3 kick) => Shakes.Add((trauma, kick));
        }

        [Test]
        public void AShakeJittersWithinItsLimitsAndWearsOff()
        {
            var tuning = new CameraShakeTuning(2, 1, 0.1f, 20, 2, 1.5f, 16);
            var shake = new CameraShake(tuning, seed: 5);
            shake.Tick(0.02f, Quaternion.identity);
            Assert.That(shake.Angles, Is.EqualTo(Vector3.zero), "no shots: still");
            Assert.That(shake.Offset, Is.EqualTo(Vector3.zero));

            shake.Add(0.5f, new Vector3(0, 0, -0.2f));
            shake.Add(0.8f, Vector3.zero);
            Assert.That(shake.Trauma, Is.EqualTo(1), "capped at full");
            float most = 0;
            for (int i = 0; i < 10; i++)
            {
                shake.Tick(0.01f, Quaternion.identity);
                Assert.That(new Vector2(shake.Angles.x, shake.Angles.y).magnitude, Is.LessThanOrEqualTo(2 + 1e-4f), "turn within the most, diagonals too");
                Assert.That(Mathf.Abs(shake.Angles.z), Is.LessThanOrEqualTo(1 + 1e-4f));
                most = Mathf.Max(most, Mathf.Abs(shake.Angles.x) + Mathf.Abs(shake.Angles.y));
            }
            Assert.That(most, Is.GreaterThan(0.1f), "it moves");
            Assert.That(shake.Kick.z, Is.LessThan(0).And.GreaterThan(-0.2f), "knocked back, springing back");

            for (int i = 0; i < 60; i++) shake.Tick(0.01f, Quaternion.identity);
            Assert.That(shake.Trauma, Is.Zero, "full shake wears off in half a second at 2/s");
            Assert.That(shake.Angles.magnitude, Is.Zero);
            Assert.That(shake.Offset.magnitude, Is.LessThan(1e-3f));
        }

        [Test]
        public void AFullShakeNeverTurnsTheViewMoreThanADegree()
        {
            var shake = new CameraShake(CameraShakeTuning.Default, seed: 9);
            float most = 0;
            for (int i = 0; i < 400; i++)
            {
                shake.Add(1, Vector3.zero);
                shake.Tick(0.005f, Quaternion.identity);
                Vector3 a = shake.Angles;
                most = Mathf.Max(most, new Vector2(a.x, a.y).magnitude, Mathf.Abs(a.z));
            }
            Assert.That(most, Is.LessThanOrEqualTo(1 + 1e-4f));
            Assert.That(most, Is.GreaterThan(0.5f), "but it does use it");
        }

        [Test]
        public void ALightShakeShowsMuchLessThanAHeavyOne()
        {
            var tuning = CameraShakeTuning.Default;
            var light = new CameraShake(tuning);
            var heavy = new CameraShake(tuning);
            light.Add(0.2f, Vector3.zero);
            heavy.Add(0.8f, Vector3.zero);
            Assert.That(heavy.Amount / light.Amount, Is.EqualTo(8).Within(1e-3f), "trauma ^ 1.5: four times the trauma, eight times the shake");
        }

        [Test]
        public void ShotsShakeTheCameraByDistanceAndKnockItBackAgainstTheShot()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            GameWorld world = null;
            var heavy = GunDefinition.CreateDefault();
            var silent = GunDefinition.CreateDefault();
            try
            {
                var player = new GameObject("Player").transform;
                var holder = new Holder { transform = new GameObject("Shooter").transform };
                world = GameWorld.Create();
                world.Characters.Anchor = player;
                heavy.RecoilShake = new RecoilShakeSettings(0.4f, 10, 0.1f);
                silent.RecoilShake = heavy.RecoilShake.WithTrauma(0);
                var camera = new FakeCamera();
                var listener = new RecoilShakeListener(world.Projectiles, player, camera);

                // At the gun (the shooter itself): in full, knocked back against the shot.
                world.Projectiles.Fire(new Gun(heavy, holder), new Vector3(0, 0, 0), Vector3.forward);
                Assert.That(camera.Shakes[0].trauma, Is.EqualTo(0.4f).Within(1e-4f));
                Assert.That(camera.Shakes[0].kick, Is.EqualTo(new Vector3(0, 0, -0.1f)));

                // Half the range away: a quarter.
                world.Projectiles.Fire(new Gun(heavy, holder), new Vector3(5, 0, 0), Vector3.forward);
                Assert.That(camera.Shakes[1].trauma, Is.EqualTo(0.1f).Within(1e-4f));

                // Out of range, or a gun with no shake: nothing.
                world.Projectiles.Fire(new Gun(heavy, holder), new Vector3(12, 0, 0), Vector3.forward);
                world.Projectiles.Fire(new Gun(silent, holder), Vector3.zero, Vector3.forward);
                Assert.That(camera.Shakes, Has.Count.EqualTo(2));

                listener.Dispose();
                world.Projectiles.Fire(new Gun(heavy, holder), Vector3.zero, Vector3.forward);
                Assert.That(camera.Shakes, Has.Count.EqualTo(2), "no longer listening");
            }
            finally
            {
                world?.Shutdown();
                Object.DestroyImmediate(heavy);
                Object.DestroyImmediate(silent);
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void TheGameCameraShowsTheShakeAndSettlesBack()
        {
            var player = new GameObject("Player").transform;
            var view = new GameObject("Camera", typeof(Camera)).AddComponent<GameCamera>();
            try
            {
                view.Attach(player, 0);
                for (int i = 0; i < 30; i++) view.Step(new CameraControls(), 1 / 30f);
                Vector3 rest = view.transform.position;
                Quaternion still = view.transform.rotation;

                view.Shake(1, new Vector3(0, 0, -0.1f));
                view.Step(new CameraControls(), 1 / 60f);
                Assert.That(Vector3.Distance(view.transform.position, rest), Is.GreaterThan(0.01f));
                Assert.That(Quaternion.Angle(view.transform.rotation, still), Is.GreaterThan(0.01f));

                for (int i = 0; i < 90; i++) view.Step(new CameraControls(), 1 / 60f);
                Assert.That(view.ShakeTrauma, Is.Zero);
                Assert.That(Vector3.Distance(view.transform.position, rest), Is.LessThan(1e-3f), "back where it was");
                Assert.That(Quaternion.Angle(view.transform.rotation, still), Is.LessThan(0.01f));
            }
            finally
            {
                Object.DestroyImmediate(view.gameObject);
                Object.DestroyImmediate(player.gameObject);
            }
        }

        [Test]
        public void TheTurretShakesHardestAndFarthest()
        {
            RecoilShakeSettings Of(string gun) =>
                AssetDatabase.LoadAssetAtPath<GunDefinition>($"Assets/Map Resources/Guns/{gun}.asset").RecoilShake;
            RecoilShakeSettings turret = Of("Turret MG"), rifle = Of("Rifle"), blaster = Of("Robot Blaster");
            Assert.That(rifle.Trauma, Is.GreaterThan(0));
            Assert.That(blaster.Trauma, Is.GreaterThan(0));
            Assert.That(turret.Trauma, Is.GreaterThan(rifle.Trauma).And.GreaterThan(blaster.Trauma));
            Assert.That(turret.Range, Is.GreaterThan(rifle.Range).And.GreaterThan(blaster.Range));
            Assert.That(turret.Kick, Is.GreaterThan(rifle.Kick).And.GreaterThan(blaster.Kick));
        }
    }
}
