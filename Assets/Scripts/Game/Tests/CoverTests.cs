using System;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>
    /// Cover behind low walls, with no player, devices or Play mode: a wall's nearest side (<see cref="CoverBox"/>), the
    /// player's cover state (<see cref="PlayerCover"/>: taking cover, shuffling along the wall, leaving it, standing up to
    /// shoot) and the world's walls (<see cref="CoverManager"/>).
    /// </summary>
    public sealed class CoverTests
    {
        private const float Tolerance = 1e-4f;

        // A wall along X, 3 m long and 0.4 m thick, at the origin: its sides face +Z and −Z.
        private static readonly CoverBox Wall = new CoverBox(Vector3.zero, new Vector2(1.5f, 0.2f), 0, 1);

        [Test]
        public void TheNearestSideFacesTheBody()
        {
            CoverSpot front = Wall.Nearest(new Vector3(0.5f, 0, 0.8f));
            Assert.That(Vector3.Distance(front.Point, new Vector3(0.5f, 0, 0.2f)), Is.LessThan(Tolerance));
            Assert.That(Vector3.Distance(front.Normal, Vector3.forward), Is.LessThan(Tolerance), "out of the wall, toward the body");
            Assert.That(front.Distance, Is.EqualTo(0.6f).Within(Tolerance));
            Assert.That(front.Top, Is.EqualTo(1));
            Assert.That(Mathf.Abs(Vector3.Dot(front.Tangent, front.Normal)), Is.LessThan(Tolerance), "the tangent runs along the side");

            CoverSpot end = Wall.Nearest(new Vector3(2.5f, 0, 0.1f));
            Assert.That(Vector3.Distance(end.Normal, Vector3.right), Is.LessThan(Tolerance), "past the end: the end face");
            Assert.That(end.Distance, Is.EqualTo(1).Within(Tolerance));

            CoverSpot corner = Wall.Nearest(new Vector3(1.6f, 0, 1.2f));
            Assert.That(Vector3.Distance(corner.Normal, Vector3.forward), Is.LessThan(Tolerance), "at a corner: the side it is further out from");
            Assert.That(corner.Distance, Is.EqualTo(new Vector2(0.1f, 1).magnitude).Within(Tolerance));
        }

        [Test]
        public void ATurnedWallTurnsItsSides()
        {
            var turned = new CoverBox(new Vector3(10, 0, 10), new Vector2(1.5f, 0.2f), 90, 1); // along Z, sides face ±X
            CoverSpot spot = turned.Nearest(new Vector3(9, 0, 10.5f));
            Assert.That(Vector3.Distance(spot.Normal, Vector3.left), Is.LessThan(Tolerance));
            Assert.That(Vector3.Distance(spot.Point, new Vector3(9.8f, 0, 10.5f)), Is.LessThan(Tolerance));
            Assert.That(spot.Distance, Is.EqualTo(0.8f).Within(Tolerance));

            CoverSpot inside = turned.Nearest(new Vector3(10.1f, 0, 10));
            Assert.That(inside.Distance, Is.Zero, "a point inside is on the wall");
            Assert.That(Vector3.Distance(inside.Normal, Vector3.right), Is.LessThan(Tolerance), "pushed out of the nearest side");
        }

        private static PlayerCover NewCover()
        {
            var settings = new CoverSettings { Reach = 1, LeaveDot = 0.5f, ShuffleSpeed = 1.2f, RaiseSeconds = 0.2f, LowerDelay = 0.6f };
            return new PlayerCover(settings);
        }

        // In front of the wall (+Z side), 0.6 m out.
        private static CoverSpot Near => Wall.Nearest(new Vector3(0, 0, 0.8f));

        // A velocity of 3 m/s that leaves the wall at this angle (0 along it toward +X, 90 straight out).
        private static Vector3 Away(float degrees) =>
            new Vector3(Mathf.Cos(degrees * Mathf.Deg2Rad), 0, Mathf.Sin(degrees * Mathf.Deg2Rad)) * 3;

        [Test]
        public void NearAWallItCrouchesAndShufflesAlongIt()
        {
            PlayerCover cover = NewCover();
            cover.Tick(null, Vector3.zero, false, false, 0.1f);
            Assert.That(cover.InCover, Is.False, "no wall in reach");

            cover.Tick(Near, Vector3.zero, false, false, 0.1f);
            Assert.That(cover.InCover && cover.Crouched, Is.True, "standing by a wall: crouched in cover");

            Assert.That(Mathf.DeltaAngle(cover.FacingYaw, 180), Is.EqualTo(0).Within(Tolerance), "crouched, it faces the wall (−Z)");
            cover.Tick(Near, Away(25), false, false, 0.1f);
            Assert.That(cover.Crouched, Is.True, "25° off the wall (· normal 0.42 < 0.5) stays");
            Assert.That(Mathf.DeltaAngle(cover.FacingYaw, 135), Is.EqualTo(0).Within(Tolerance),
                "+X is the left of a body facing −Z: it turns 45° toward the forward-left crouch walk");
            Vector3 local = Quaternion.Inverse(Quaternion.Euler(0, cover.FacingYaw, 0)) * cover.Steer(Away(25)).normalized;
            Assert.That(Vector3.Distance(local, new Vector3(-1, 0, 1).normalized), Is.LessThan(Tolerance),
                "so the walk along the wall is the clip's own forward-left");
            Vector3 shuffle = cover.Steer(Away(25));
            Assert.That(Vector3.Distance(shuffle, Vector3.right * 1.2f), Is.LessThan(Tolerance), "along the wall at the shuffle speed");
            Assert.That(Vector3.Distance(cover.Steer(-Away(60)), Vector3.left * 1.2f), Is.LessThan(Tolerance), "into the wall and left: left only");
            Assert.That(cover.Steer(new Vector3(0, 0, -3)), Is.EqualTo(Vector3.zero), "straight into the wall goes nowhere");

            cover.Tick(Near, -Away(60), false, false, 0.1f);
            Assert.That(cover.Crouched, Is.True, "into the wall stays");
            cover.Tick(Near, Away(35), false, false, 0.1f);
            Assert.That(cover.InCover, Is.False, "35° off the wall (· normal 0.57 ≥ 0.5) leaves");
            Assert.That(cover.Steer(Away(35)), Is.EqualTo(Away(35)), "out of cover: the walk it wanted");

            cover.Tick(Near, Vector3.zero, false, false, 0.1f);
            cover.Tick(Near, Vector3.zero, false, true, 0.1f);
            Assert.That(cover.InCover, Is.False, "a roll or a route leaves cover");
        }

        [Test]
        public void TheTriggerStandsItUpAndItCrouchesAgainAfterTheShooting()
        {
            PlayerCover cover = NewCover();
            cover.Tick(Near, Vector3.zero, false, false, 0.1f);
            Assert.That(cover.ReadyToFire, Is.False, "crouched: the muzzle is behind the wall");

            cover.Tick(Near, Vector3.zero, true, false, 0.1f);
            Assert.That(cover.InCover && !cover.Crouched, Is.True, "the trigger stands it up");
            Assert.That(cover.ReadyToFire, Is.False, "still standing up");
            cover.Tick(Near, Vector3.zero, true, false, 0.1f);
            Assert.That(cover.ReadyToFire, Is.True, "up for 0.2 s: over the wall");

            cover.Tick(Near, Vector3.zero, false, false, 0.5f);
            Assert.That(cover.Crouched, Is.False, "stays up a while after the trigger is let go");
            Assert.That(cover.ReadyToFire, Is.True, "and shoots again at once");
            cover.Tick(Near, Vector3.zero, false, false, 0.15f);
            Assert.That(cover.Crouched, Is.True, "0.6 s after the shooting: down again");
            Assert.That(cover.ReadyToFire, Is.False);
        }

        [Test]
        public void TheActionLayerShowsOnlyWhileAReloadPlays()
        {
            Assert.That(PlayerBody.ActionTargetWeight(1.0f, 0), Is.EqualTo(1), "reloading: full weight");
            Assert.That(PlayerBody.ActionTargetWeight(0.1f, 0), Is.Zero, "the reload's last moments fade back");
            Assert.That(PlayerBody.ActionTargetWeight(0, 0.3f), Is.EqualTo(0.3f), "otherwise the controller's own weight");
        }

        [Test]
        public void TheLastShotDoesNotCutOffTheReloadItStarts()
        {
            // The last round starts the reload (PlayerBody.Reloading) before the shot is reported (PlayerBody.Fired); a Fire
            // trigger then would take Any State → Fire on the next frame and cut the reload clip off.
            Assert.That(PlayerBody.FireRestartsPose(2.2f), Is.False, "a reload is playing");
            Assert.That(PlayerBody.FireRestartsPose(0), Is.True, "otherwise each shot restarts the firing pose");
        }

        [Test]
        public void UpOverCoverTheHandsTakeTheFiringHoldBeforeTheFirstShot()
        {
            Assert.That(ArmAim.RaisedWeight(true, false), Is.EqualTo(ArmAim.FiringWeight(true, true, 0, false)),
                "standing up to shoot: the same hold as firing");
            Assert.That(ArmAim.RaisedWeight(true, true), Is.Zero, "not while reloading");
            Assert.That(ArmAim.RaisedWeight(false, false), Is.Zero, "crouched or out of cover: only the firing clip holds");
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

        private static CoverWall NewWall(Vector3 position, float yaw)
        {
            var wall = new GameObject("Cover Wall");
            var box = wall.AddComponent<BoxCollider>();
            box.size = new Vector3(3, 1.2f, 0.35f);
            box.center = new Vector3(0, 0.4f, 0);
            wall.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            return wall.AddComponent<CoverWall>();
        }

        [Test]
        public void TheWorldFindsTheNearestWallInReach()
        {
            WithWorld(world =>
            {
                CoverWall near = NewWall(new Vector3(0, 0, 0), 0), far = NewWall(new Vector3(0, 0, 3), 0);
                near.Join(world);
                far.Join(world);
                near.Join(world);
                Assert.That(world.Covers.All, Has.Count.EqualTo(2), "each wall once");

                Assert.That(world.Covers.TryFindNearest(new Vector3(0.5f, 0, 1), 1, out CoverSpot spot), Is.True);
                Assert.That(spot.Distance, Is.EqualTo(1 - 0.175f).Within(Tolerance), "the near wall's side");
                Assert.That(spot.Top, Is.EqualTo(1).Within(Tolerance), "the wall's top, from its collider");
                Assert.That(Vector3.Distance(spot.Normal, Vector3.forward), Is.LessThan(Tolerance));
                Assert.That(world.Covers.TryFindNearest(new Vector3(0.5f, 0, 1.9f), 1, out spot) && spot.Normal.z < 0, Is.True,
                    "closer to the far wall: its side facing back");
                Assert.That(world.Covers.TryFindNearest(new Vector3(10, 0, 10), 1, out _), Is.False, "nothing in reach");

                Object.DestroyImmediate(far.gameObject);
                Assert.That(world.Covers.TryFindNearest(new Vector3(0.5f, 0, 1.9f), 1, out _), Is.False, "a destroyed wall is gone");
                Assert.That(world.Covers.All, Has.Count.EqualTo(1));

                world.Shutdown();
                Assert.That(world.Covers.All, Is.Empty, "shutdown lets go of the walls");
                Object.DestroyImmediate(near.gameObject);
            });
        }
    }
}
