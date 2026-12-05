using System.Linq;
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
        public void SustainedFireCarriesOneWaveThatHoldsUntilTheShotsStop()
        {
            float now = 0;
            var waves = new FoliageShockwaves(() => now);
            for (int shot = 0; shot < 6; shot++, now += 0.3f) // 200 rpm, the muzzle drifting as the gun turns
                waves.Trigger(new Vector3(shot * 0.2f, 0, 0), 5, 10, 45, 0.5f, hold: 0.45f);
            Assert.That(waves.Count, Is.EqualTo(1), "one wave carried on, not six");
            Assert.That(waves.Origin(0).x, Is.EqualTo(1f).Within(1e-5f), "it follows the newest shot");
            Assert.That(waves.Held(0), Is.EqualTo(1.5f + 0.45f).Within(1e-4f), "held from the first shot to the last plus the hold");

            waves.Trigger(Vector3.zero, 5, 10, 45, 0.5f); // no hold: a wave of another kind
            Assert.That(waves.Count, Is.EqualTo(2));
            now += 0.5f; // the hold ran out: the next burst starts its own wave
            waves.Trigger(Vector3.zero, 5, 10, 45, 0.5f, hold: 0.45f);
            Assert.That(waves.Count, Is.EqualTo(3));

            // The held wave lives its hold longer: 10/45 + 6/0.5 + 1.95 = 14.17 s from its start at 0; the unheld one
            // started at 1.8 ends at 14.02, the second burst (2.3 + 12.22 + 0.45) at 14.97.
            now = 14.1f;
            Assert.That(waves.Count, Is.EqualTo(2), "the held wave outlives an unheld one started after it");
            now = 14.5f;
            Assert.That(waves.Count, Is.EqualTo(1), "only the second burst is left");
        }

        [Test]
        public void AHeldPlantStaysAtItsFirstLeanThenSwingsOnFromThere()
        {
            const float peak = 0.2f, hold = 1f;
            Assert.That(FoliageShockwaves.PlantTime(0.1f, peak, hold), Is.EqualTo(0.1f), "leaning over as usual");
            Assert.That(FoliageShockwaves.PlantTime(0.5f, peak, hold), Is.EqualTo(peak), "held at the lean");
            Assert.That(FoliageShockwaves.PlantTime(peak + hold, peak, hold), Is.EqualTo(peak).Within(1e-6f), "no jump at release");
            Assert.That(FoliageShockwaves.PlantTime(peak + hold + 0.3f, peak, hold), Is.EqualTo(peak + 0.3f).Within(1e-6f));
            Assert.That(FoliageShockwaves.PlantTime(0.7f, peak, 0), Is.EqualTo(0.7f), "no hold: an ordinary sway");
        }

        [Test]
        public void AFullListDropsTheWaveThatWouldEndSoonestNotALongHold()
        {
            float now = 0;
            var waves = new FoliageShockwaves(() => now);
            waves.Trigger(new Vector3(7, 0, 0), 5, 10, 45, 0.5f, hold: 0.45f); // the oldest, but it lasts 12 s
            for (int i = 0; i < FoliageShockwaves.MaxWaves; i++)
            {
                now += 0.05f;
                waves.Trigger(new Vector3(i, 0, 0), 0.45f, 4, 18, 4); // impact waves, about 1.7 s each
            }
            Assert.That(waves.Count, Is.EqualTo(FoliageShockwaves.MaxWaves));
            bool heldKept = false;
            for (int i = 0; i < waves.Count; i++)
                heldKept |= waves.Held(i) > 0;
            Assert.That(heldKept, Is.True, "impacts replace each other, not the turret's held wave");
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
        public void WhenSlotsRunShortTheSegmentsNearestTheCameraAreDrawn()
        {
            float now = 0;
            var field = new FoliageInteraction(() => now);
            // The character by the camera, then a crowd far away that alone would fill every slot.
            field.AddTrailSegment(new Vector3(0, 0, 0), new Vector3(0.3f, 0, 0), 0.5f, 1, 1.5f, recovery: 5);
            for (int i = 0; i < FoliageInteraction.MaxSlots + 4; i++)
                field.AddTrailSegment(new Vector3(100 + i, 0, 0), new Vector3(100.3f + i, 0, 0), 0.7f, 1, 1.5f, recovery: 5);

            field.Collect();
            Assert.That(field.ActiveCount, Is.EqualTo(FoliageInteraction.MaxSlots));
            Assert.That(field.SegmentEnds.Any(e => e.x < 1), Is.False, "without a viewer: the newest win, the character is left out");

            field.Collect(viewer: new Vector3(0, 20, -10));
            Assert.That(field.ActiveCount, Is.EqualTo(FoliageInteraction.MaxSlots));
            Assert.That(field.SegmentEnds[0].x, Is.EqualTo(0.3f).Within(1e-5f), "nearest the camera first");
            Assert.That(field.SegmentEnds.Max(e => e.x), Is.LessThan(100.3f + FoliageInteraction.MaxSlots), "the farthest are the ones left out");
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
