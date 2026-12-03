using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PWTA.MapTool
{
    /// <summary>Shock waves, foliage pushes and the scene's foliage effects, on a hand-set clock with no rendering.</summary>
    public sealed class FoliageEffectsTests
    {
        [Test]
        public void WavesExpireAndTheOldestMakesRoom()
        {
            float now = 0;
            var waves = new FoliageShockwaves(() => now);
            for (int i = 0; i < FoliageShockwaves.MaxWaves; i++)
            {
                waves.Trigger(new Vector3(i, 0, 0));
                now += 0.1f;
            }
            Assert.That(waves.Count, Is.EqualTo(FoliageShockwaves.MaxWaves));

            waves.Trigger(new Vector3(9, 0, 0));
            Assert.That(waves.Count, Is.EqualTo(FoliageShockwaves.MaxWaves), "a new wave replaces the oldest");
            bool firstLeft = true, newestIn = false;
            for (int i = 0; i < waves.Count; i++)
            {
                firstLeft &= waves.Origin(i).x != 0;
                newestIn |= waves.Origin(i).x == 9;
            }
            Assert.That(firstLeft && newestIn, Is.True);

            // Radius 40 at 45 m/s plus six decay times at 1.4/s: about 5.2 s.
            now += 6;
            Assert.That(waves.Count, Is.Zero, "every wave has settled");
        }

        [Test]
        public void TwoFieldsDoNotShareState()
        {
            float now = 0;
            var a = new FoliageInteraction(() => now);
            var b = new FoliageInteraction(() => now);
            a.AddTrailSegment(Vector3.zero, Vector3.forward, 1, 1, 1, recovery: 2);
            Assert.That(a.TrailCount, Is.EqualTo(1));
            Assert.That(b.TrailCount, Is.Zero);

            a.Collect();
            Assert.That(a.ActiveCount, Is.EqualTo(1));
            Assert.That(a.SegmentEnds[0].w, Is.EqualTo(1).Within(1e-4f), "fresh trail at full strength");
            now = 1;
            a.Collect();
            Assert.That(a.SegmentEnds[0].w, Is.EqualTo(0.5f).Within(1e-4f), "half way through recovery: half strength");
            now = 2.5f;
            a.Collect();
            Assert.That(a.TrailCount, Is.Zero, "recovered trail is dropped");
            Assert.That(a.ActiveCount, Is.Zero);
        }

        [Test]
        public void AnInteractorJoinsItsScenesEffects()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                FoliageEffects effects = FoliageEffects.For(scene);
                Assert.That(effects, Is.Not.Null, "a scene without effects gets hidden ones");
                Assert.That(effects.gameObject.scene, Is.EqualTo(scene));
                Assert.That(effects.gameObject.hideFlags & HideFlags.DontSaveInEditor, Is.Not.Zero, "not saved with the scene");
                Assert.That(FoliageEffects.For(scene), Is.SameAs(effects), "found again, not made twice");

                var walker = new GameObject("Walker").AddComponent<FoliageInteractor>();
                Assert.That(effects.Interaction.InteractorCount, Is.EqualTo(1));
                Object.DestroyImmediate(walker.gameObject);
                Assert.That(effects.Interaction.TrailCount, Is.EqualTo(1), "leaving, it lets the plants under it straighten");
                Assert.That(effects.Interaction.InteractorCount, Is.Zero);
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
