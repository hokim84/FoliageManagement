using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>Camera framing and the camera itself, stepped by hand with no devices or Play mode.</summary>
    public sealed class GameCameraTests
    {
        private static readonly CameraFraming Framing = new CameraFraming();

        [Test]
        public void TheCursorSlidesToTheLimitThenTilts()
        {
            Assert.That(Framing.Pull(new Vector2(0.1f, 0.05f)), Is.Zero, "dead zone");
            Assert.That(Framing.Pull(new Vector2(1, 0)), Is.EqualTo(1), "screen edge");
            Assert.That(Framing.Pull(new Vector2(-0.7f, -0.7f)), Is.EqualTo(Framing.Pull(new Vector2(0.99f, 0))).Within(1e-3f), "any direction alike");

            Assert.That(Framing.SlideShare(0.35f), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(Framing.SlideShare(0.7f), Is.EqualTo(1), "the player reaches the limit at 0.7");
            Assert.That(Framing.Overflow(0.7f), Is.Zero, "no tilt until then");
            Assert.That(Framing.Overflow(0.85f), Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(Framing.Overflow(1), Is.EqualTo(1), "full tilt at the edge");
        }

        [Test]
        public void CloseUpTheViewTiltsDownWithinItsLimit()
        {
            float far = Framing.Closeness(11, 3), nearest = Framing.Closeness(3, 3), half = Framing.Closeness(6.5f, 3);
            Assert.That(far, Is.Zero);
            Assert.That(nearest, Is.EqualTo(1));
            Assert.That(half, Is.InRange(0.1f, 0.9f));

            Assert.That(Framing.Pitch(24, far), Is.EqualTo(24), "default zoom is untouched");
            Assert.That(Framing.Pitch(24, nearest), Is.EqualTo(10), "24 - 14");
            Assert.That(Framing.Pitch(15, nearest), Is.EqualTo(6), "never below the floor");
            Assert.That(Framing.Pitch(3, nearest), Is.EqualTo(3), "a pitch already low stays");
            Assert.That(Framing.Lead(0, nearest).z, Is.EqualTo(2).Within(1e-4f));
            Assert.That(Framing.Lead(0, far).magnitude, Is.Zero);
        }

        [Test]
        public void TheSlideStopsWhereThePlayerReachesTheLimitInEveryDirection()
        {
            Vector3 player = Vector3.zero;
            CameraFraming.ViewPose Pose(Vector3 slide) => CameraFraming.Place(player + slide, 24, 0, 11);

            Vector3 right = Framing.SlideToLimit(new Vector2(1, 0), player, player, 24, 0, 11, 60, 16 / 9f);
            Assert.That(right.x, Is.GreaterThan(1));
            Assert.That(CameraFraming.ToViewport(player, Pose(right), 60, 16 / 9f).x, Is.EqualTo(1 / 3f).Within(0.01f), "on the left limit");

            Vector3 up = Framing.SlideToLimit(new Vector2(0, 1), player, player, 24, 0, 11, 60, 16 / 9f);
            Assert.That(up.z, Is.GreaterThan(1));
            Assert.That(CameraFraming.ToViewport(player, Pose(up), 60, 16 / 9f).y, Is.EqualTo(1 / 3f).Within(0.01f), "on the lower limit");

            Vector3 down = Framing.SlideToLimit(new Vector2(0, -1), player, player, 24, 0, 11, 60, 16 / 9f);
            Assert.That(down.z, Is.LessThan(-1));
            Assert.That(down.magnitude, Is.EqualTo(11 * 0.6f).Within(1e-3f), "the upper limit is far off: the slide stops at its longest");
            Assert.That(CameraFraming.ToViewport(player, Pose(down), 60, 16 / 9f).y, Is.InRange(0.5f, 2 / 3f), "still inside the limit");

            Vector3 small = right * 0.2f;
            Assert.That(Framing.AllowedShare(player, player, small, 24, 0, 11, 60, 16 / 9f), Is.EqualTo(1), "a small slide fits");

            Assert.That(Framing.AheadPitch(70, 1), Is.EqualTo(10), "from top-down to the look-ahead pitch");
            Assert.That(Framing.AheadPitch(5, 1), Is.EqualTo(5), "never raised");
        }

        [Test]
        public void TheCameraKeepsThePlayerInTheMiddleAndTiltsWhenPulledPast()
        {
            var player = new GameObject("Player").transform;
            var view = new GameObject("Camera", typeof(Camera)).AddComponent<GameCamera>();
            Camera camera = view.Camera;
            camera.aspect = 16 / 9f;
            Vector2 Seen() => camera.WorldToViewportPoint(player.position + Vector3.up * 1.4f * 0.6f);
            void Run(CameraControls controls, int frames)
            {
                for (int i = 0; i < frames; i++)
                {
                    view.Step(controls, 1 / 30f);
                    Vector2 seen = Seen();
                    Assert.That(seen.x, Is.InRange(1 / 3f - 0.01f, 2 / 3f + 0.01f), $"frame {i}: x {seen.x}");
                    Assert.That(seen.y, Is.InRange(1 / 3f - 0.01f, 2 / 3f + 0.01f), $"frame {i}: y {seen.y}");
                }
            }
            try
            {
                view.Attach(player, 0);
                Assert.That(view.ViewPitch, Is.EqualTo(24));

                Run(new CameraControls { Cursor = new Vector2(0.5f, 0) }, 120);
                Assert.That(view.Shift.x, Is.GreaterThan(1), "half way to the right: slides there");
                Assert.That(view.Ahead, Is.Zero, "still inside the limit: no tilt");

                Run(new CameraControls { Cursor = new Vector2(1, 0) }, 150);
                Assert.That(Seen().x, Is.EqualTo(1 / 3f).Within(0.02f), "the player rests on the left limit");
                Assert.That(view.Ahead, Is.EqualTo(1).Within(0.02f), "pulled past it sideways: looking ahead too");
                Assert.That(view.ViewPitch, Is.EqualTo(10).Within(0.3f), "24 down to 10");

                Run(new CameraControls { Cursor = new Vector2(0, -1) }, 150);
                Assert.That(view.Ahead, Is.EqualTo(1).Within(0.02f), "pulled past it downwards: the same");
                Assert.That(view.ViewPitch, Is.EqualTo(10).Within(0.3f));
                Assert.That(view.Shift.z, Is.LessThan(-0.5f), "slid towards the cursor, behind the player");
                Assert.That(Seen().y, Is.GreaterThan(0.5f), "the player moved up the screen, inside the limit");

                Run(new CameraControls { Cursor = new Vector2(0, 1) }, 150);
                Assert.That(view.Ahead, Is.EqualTo(1).Within(0.02f));
                Assert.That(view.ViewPitch, Is.EqualTo(10).Within(0.3f), "looking ahead");
                Assert.That(view.Shift.z, Is.GreaterThan(2), "and further ahead than the plain view allowed");

                Run(new CameraControls { Cursor = Vector2.zero }, 200);
                Assert.That(view.Ahead, Is.LessThan(0.02f));
                Assert.That(view.ViewPitch, Is.EqualTo(24).Within(0.3f), "back to the orbit pitch");

                for (int i = 0; i < 20; i++)
                    view.Step(new CameraControls { Zoom = 1 }, 1 / 30f);
                Run(new CameraControls { Cursor = Vector2.zero }, 120);
                Assert.That(view.Distance, Is.EqualTo(3).Within(1e-3f));
                Assert.That(view.ViewPitch, Is.EqualTo(10).Within(1e-3f), "close up: tilted towards the horizon");
                Assert.That(view.Shift.z, Is.GreaterThan(0), "and leading ahead as far as the limit lets it");
            }
            finally
            {
                Object.DestroyImmediate(view.gameObject);
                Object.DestroyImmediate(player.gameObject);
            }
        }

        [Test]
        public void TheCameraStaysAboveTheGround()
        {
            var data = new TerrainData { heightmapResolution = 33 };
            data.size = new Vector3(100, 20, 100);
            GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
            terrainObject.transform.position = new Vector3(-50, 0, -50);
            var player = new GameObject("Player").transform;
            var view = new GameObject("Camera", typeof(Camera)).AddComponent<GameCamera>();
            try
            {
                view.Attach(player, 0, new WorldGround(null, null, terrainObject.GetComponent<Terrain>()));
                // Drag the orbit below the horizon: the camera would sink under the ground.
                view.Step(new CameraControls { Orbit = new Vector2(0, 1000) }, 1 / 30f);
                Assert.That(view.Pitch, Is.EqualTo(-10));
                Assert.That(view.transform.position.y, Is.EqualTo(0.6f).Within(1e-3f), "held at the clearance");
                Vector3 toFocus = (player.position + Vector3.up * 1.4f + view.Shift) - view.transform.position;
                Assert.That(Vector3.Angle(view.transform.forward, toFocus), Is.LessThan(0.1f), "still looking at the player");
            }
            finally
            {
                Object.DestroyImmediate(view.gameObject);
                Object.DestroyImmediate(player.gameObject);
                Object.DestroyImmediate(terrainObject);
                Object.DestroyImmediate(data);
            }
        }
    }
}
