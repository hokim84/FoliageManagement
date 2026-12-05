using NUnit.Framework;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>The aim's shake (<see cref="AimSway"/>) by stance, speed and shots, and the crosshair drawn round it.</summary>
    public sealed class AimSwayTests
    {
        // Ticks long enough for the wander to reach the stance's size.
        private static AimSway Settled(float speed01, bool braced, int seed = 1)
        {
            var sway = new AimSway(new AimSwaySettings(), seed);
            for (int i = 0; i < 120; i++)
                sway.Tick(1 / 60f, speed01, braced);
            return sway;
        }

        [Test]
        public void StandingStillDoesNotWanderAndRunningShakesMost()
        {
            AimSway still = Settled(0, false);
            Assert.That(still.Spread, Is.LessThan(1e-6f), "no wander standing still");
            Assert.That(still.Offset.magnitude, Is.LessThan(1e-6f));
            Assert.That(Settled(0, true).Spread, Is.LessThan(1e-6f), "nor in cover");
            float walk = Settled(0.5f, false).Spread, run = Settled(1, false).Spread;
            Assert.That(walk, Is.GreaterThan(0));
            Assert.That(walk, Is.LessThan(run * 0.5f), "walking is much steadier than running");
            Assert.That(Settled(1, true).Spread, Is.LessThan(run * 0.5f), "cover steadies even a moving body");
        }

        [Test]
        public void AShotKicksTheAimAcrossTheLineOfFireAndItSettlesBack()
        {
            var sway = new AimSway(new AimSwaySettings(), 3);
            sway.Kick(0.02f, false, new Vector2(0, 300)); // firing up the screen: the kick goes left or right
            Assert.That(Mathf.Abs(sway.KickOffset.x), Is.InRange(0.01f - 1e-6f, 0.02f + 1e-6f), "50–100% across");
            Assert.That(sway.KickOffset.y, Is.EqualTo(0.004f).Within(1e-6f), "a fifth along");
            var sideways = new AimSway(new AimSwaySettings(), 3);
            sideways.Kick(0.02f, false, new Vector2(500, 0)); // firing right: the kick goes up or down
            Assert.That(Mathf.Abs(sideways.KickOffset.y), Is.GreaterThan(Mathf.Abs(sideways.KickOffset.x)));
            bool left = false, right = false;
            for (int i = 0; i < 40; i++)
            {
                var shot = new AimSway(new AimSwaySettings(), i);
                shot.Kick(0.02f, false, Vector2.up);
                left |= shot.KickOffset.x < 0;
                right |= shot.KickOffset.x > 0;
            }
            Assert.That(left && right, Is.True, "both sides");
            for (int i = 0; i < 60; i++)
                sway.Tick(1 / 60f, 0, false);
            Assert.That(sway.KickOffset.magnitude, Is.LessThan(0.02f * 0.05f), "settled after a second");
        }

        [Test]
        public void CoverSoftensTheKick()
        {
            var settings = new AimSwaySettings();
            var free = new AimSway(settings, 5);
            var braced = new AimSway(settings, 5);
            free.Kick(0.02f, false, Vector2.up);
            braced.Kick(0.02f, true, Vector2.up);
            Assert.That(braced.KickOffset.x, Is.EqualTo(free.KickOffset.x * settings.CoverSteadiness).Within(1e-6f));
            Assert.That(braced.KickOffset.y, Is.EqualTo(free.KickOffset.y * settings.CoverSteadiness).Within(1e-6f));
        }

        [Test]
        public void TheOffsetStaysWithinTheWanderAndKickAndRepeatsForASeed()
        {
            AimSway a = new AimSway(new AimSwaySettings(), 9), b = new AimSway(new AimSwaySettings(), 9);
            for (int i = 0; i < 300; i++)
            {
                if (i % 7 == 0)
                {
                    a.Kick(0.015f, false, new Vector2(3, 4));
                    b.Kick(0.015f, false, new Vector2(3, 4));
                }
                a.Tick(1 / 60f, 0.8f, false);
                b.Tick(1 / 60f, 0.8f, false);
                Assert.That(a.Offset.magnitude, Is.LessThanOrEqualTo(a.Spread + a.KickOffset.magnitude + 1e-5f));
                Assert.That(a.Offset, Is.EqualTo(b.Offset));
            }
        }

        [Test]
        public void TheShakeScalesWithTheScreen()
        {
            var sway = new AimSway(new AimSwaySettings(), 2);
            sway.Kick(0.01f, false, Vector2.up);
            Vector2 small = sway.Shake(new Vector2(100, 100), 540) - new Vector2(100, 100);
            Vector2 large = sway.Shake(new Vector2(100, 100), 1080) - new Vector2(100, 100);
            Assert.That(Vector2.Distance(large, small * 2), Is.LessThan(1e-3f));
            Assert.That(large.magnitude, Is.GreaterThan(0.01f * 0.5f * 1080), "at least half of 0.01 of 1080 px");
            sway.Settle();
            Assert.That(sway.Offset, Is.EqualTo(Vector2.zero));
        }

        // The yaw (degrees) from the shooter at the origin to where a screen point aims on a level 0.5 m up.
        private static float AimYaw(Camera camera, Vector2 screen)
        {
            Ray ray = camera.ScreenPointToRay(screen);
            float distance = (0.5f - ray.origin.y) / ray.direction.y;
            Vector3 point = ray.GetPoint(distance);
            return Mathf.Atan2(point.x, point.z) * Mathf.Rad2Deg;
        }

        [Test]
        public void UnderACameraLookingDownTheKickTurnsTheShot()
        {
            var texture = new RenderTexture(1920, 1080, 16);
            var camera = new GameObject("Probe Camera").AddComponent<Camera>();
            try
            {
                camera.targetTexture = texture;
                camera.transform.SetPositionAndRotation(new Vector3(0, 12, -10), Quaternion.Euler(55, 0, 0));
                Vector2 muzzle = camera.WorldToScreenPoint(new Vector3(0, 1.4f, 0));
                Vector2 cursor = camera.WorldToScreenPoint(new Vector3(0, 0.5f, 12));
                var sway = new AimSway(new AimSwaySettings(), 4);
                sway.Kick(0.015f, false, cursor - muzzle);
                float turned = Mathf.Abs(Mathf.DeltaAngle(AimYaw(camera, cursor), AimYaw(camera, sway.Shake(cursor, 1080))));
                Assert.That(turned, Is.GreaterThan(1), "the shot turns by a visible angle");
                // The old kick, straight up the screen, only moves the point further down the same line of fire.
                float upOnly = Mathf.Abs(Mathf.DeltaAngle(AimYaw(camera, cursor), AimYaw(camera, cursor + Vector2.up * 0.015f * 1080)));
                Assert.That(upOnly, Is.LessThan(0.01f));
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void GunsKickTheAimByDefault()
        {
            GunDefinition gun = GunDefinition.CreateDefault();
            try
            {
                Assert.That(gun.AimKick, Is.EqualTo(0.015f));
            }
            finally
            {
                Object.DestroyImmediate(gun);
            }
        }

        [Test]
        public void TheCrosshairTicksSpreadWithTheWander()
        {
            Assert.That(Crosshair.Gap(0, 5), Is.EqualTo(5));
            Assert.That(Crosshair.Gap(20, 5), Is.EqualTo(25));
            Rect[] ticks = Crosshair.Ticks(new Vector2(100, 50), 10, 8, 2);
            Assert.That(ticks[0].xMin, Is.EqualTo(110), "right");
            Assert.That(ticks[1].xMax, Is.EqualTo(90), "left");
            Assert.That(ticks[2].yMax, Is.EqualTo(40), "up (GUI y down)");
            Assert.That(ticks[3].yMin, Is.EqualTo(60), "down");
            Assert.That(Crosshair.ToGui(new Vector2(30, 200), 1080), Is.EqualTo(new Vector2(30, 880)));
        }
    }
}
