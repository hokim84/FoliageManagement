using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>The aim guide and the reload ring, driven by hand-made states with no player.</summary>
    public sealed class GunSightsTests
    {
        private static GunSightState Aiming(bool reloading, float progress) => new GunSightState
        {
            HasAim = true,
            GuideOrigin = new Vector3(0, 0.9f, 0),
            AimPoint = new Vector3(0, 0, 10),
            Reloading = reloading,
            ReloadProgress = progress,
            Feet = Vector3.zero,
            RingStartYaw = 0,
        };

        [Test]
        public void ReloadingHidesTheGuideAndFillsTheRing()
        {
            var sights = new GameObject("Sights").AddComponent<GunSights>();
            try
            {
                var aim = Aiming(false, 1);
                sights.Refresh(aim);
                Assert.That(sights.GuideVisible, Is.True);
                Assert.That(sights.RingVisible, Is.False);
                var guide = sights.transform.Find("Aim Guide").GetComponent<LineRenderer>();
                Vector3 direction = (aim.AimPoint - aim.GuideOrigin).normalized;
                Assert.That(Vector3.Distance(guide.GetPosition(0), aim.GuideOrigin + direction), Is.LessThan(1e-5f));
                Assert.That(guide.GetPosition(1), Is.EqualTo(aim.AimPoint));

                sights.Refresh(Aiming(true, 0));
                Assert.That(sights.GuideVisible, Is.False, "no guide while reloading");
                Assert.That(sights.RingVisible, Is.True);
                Assert.That(sights.RingFillPoints, Is.Zero, "just started: nothing filled");

                sights.Refresh(Aiming(true, 0.5f));
                Assert.That(sights.RingFillPoints, Is.EqualTo(25), "half of 48 segments, plus the start");

                sights.Refresh(Aiming(false, 1));
                Assert.That(sights.GuideVisible, Is.True, "back after the reload");
                Assert.That(sights.RingVisible, Is.False);
                Assert.That(sights.RingFillPoints, Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(sights.gameObject);
            }
        }

        [Test]
        public void TheRingGoesRoundTheFeetFromTheTopOfTheScreen()
        {
            var sights = new GameObject("Sights").AddComponent<GunSights>();
            try
            {
                var state = Aiming(true, 0.25f);
                state.Feet = new Vector3(5, 2, 5);
                state.RingStartYaw = 90; // camera looking east: the ring starts east of the feet
                sights.Refresh(state);
                Vector3 start = sights.RingFillPoint(0), end = sights.RingFillPoint(sights.RingFillPoints - 1);
                Assert.That(start.x, Is.GreaterThan(5.8f), "starts east");
                Assert.That(start.y, Is.EqualTo(2.12f).Within(1e-3f), "just above flat ground at the feet");
                Assert.That(end.z, Is.LessThan(4.2f), "a quarter clockwise from east is south");
            }
            finally
            {
                Object.DestroyImmediate(sights.gameObject);
            }
            Assert.That(System.Array.FindAll(Object.FindObjectsByType<LineRenderer>(FindObjectsSortMode.None),
                line => line.name.StartsWith("Reload") || line.name == "Aim Guide"), Is.Empty, "its lines go with it");
        }
    }
}
