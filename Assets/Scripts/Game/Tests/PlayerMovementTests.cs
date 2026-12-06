using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using PWTA.MapTool;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>
    /// How the player's ground steps reach its body, with no player, devices or Play mode: the code stride, and
    /// <see cref="PlayerMovement"/> on a baked grid (walls stop free steps; a route takes its own line whatever the step's
    /// direction, as root motion's may be). The root motion stride itself needs an Animator and is checked in Play mode.
    /// </summary>
    public sealed class PlayerMovementTests
    {
        private sealed class RecordingTraveler : IGroundTraveler
        {
            public readonly List<Vector3> Steps = new List<Vector3>();
            public void Travel(Vector3 delta) => Steps.Add(delta);
        }

        [Test]
        public void TheCodeStrideStepsTheIntendedVelocityForTheFrameOnTheGround()
        {
            var traveler = new RecordingTraveler();
            var stride = new ScriptedStride(traveler);

            stride.Step(new Vector3(2, 5, -4), 0.5f);
            Assert.That(traveler.Steps, Has.Count.EqualTo(1));
            Assert.That(traveler.Steps[0], Is.EqualTo(new Vector3(1, 0, -2)), "velocity × dt, height dropped");

            stride.Step(Vector3.zero, 0.5f);
            Assert.That(traveler.Steps, Has.Count.EqualTo(1), "standing still makes no step");
        }

        [Test]
        public void RootMotionGoesTheWayTheBodyWantsAtTheClipsPace()
        {
            var aim = new RootMotionAim();

            aim.Want(new Vector3(3, 0, 0));
            Assert.That(aim.Steer(new Vector3(0.03f, 0.2f, 0.04f)), Is.EqualTo(new Vector3(0.05f, 0, 0)).Using(Vector3EqualityComparer),
                "the clips' distance on the ground, the wanted direction");
            aim.Want(Vector3.zero);
            Assert.That(aim.Steer(new Vector3(0.03f, 0.2f, 0.04f)), Is.EqualTo(new Vector3(0.03f, 0, 0.04f)).Using(Vector3EqualityComparer),
                "stopping: the clips' own run-out, on the ground");
        }

        [Test]
        public void RootMotionNormalizedSpeedIsSymmetricAcrossLeftAndRightDiagonals()
        {
            var aim = new RootMotionAim();
            float dt = 0.02f;
            float speed = 4.2f;
            Vector3 leftDiag = new Vector3(-1, 0, 1).normalized * speed;
            Vector3 rightDiag = new Vector3(1, 0, 1).normalized * speed;

            // Even when blended clip root motion has asymmetric magnitudes, normalized steps match intended speed equally.
            aim.Want(leftDiag, dt);
            Vector3 leftStep = aim.Steer(new Vector3(-0.06f, 0.1f, 0.06f), matchIntendedSpeed: true);

            aim.Want(rightDiag, dt);
            Vector3 rightStep = aim.Steer(new Vector3(0.04f, 0.1f, 0.04f), matchIntendedSpeed: true);

            Assert.That(leftStep.magnitude, Is.EqualTo(speed * dt).Within(1e-5f), "left diagonal matches intended speed");
            Assert.That(rightStep.magnitude, Is.EqualTo(speed * dt).Within(1e-5f), "right diagonal matches intended speed");
            Assert.That(leftStep.magnitude, Is.EqualTo(rightStep.magnitude).Within(1e-6f), "left and right diagonals are identical");

            // Roll / death disables speed matching and keeps the clip's own root motion magnitude.
            aim.Want(new Vector3(0, 0, 1), dt);
            Vector3 rollStep = aim.Steer(new Vector3(0, 0, 0.12f), matchIntendedSpeed: false);
            Assert.That(rollStep, Is.EqualTo(new Vector3(0, 0, 0.12f)).Using(Vector3EqualityComparer));
        }

        private static readonly IEqualityComparer<Vector3> Vector3EqualityComparer = new Vector3Comparer();

        private sealed class Vector3Comparer : IEqualityComparer<Vector3>
        {
            public bool Equals(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-8f;
            public int GetHashCode(Vector3 v) => 0;
        }

        [Test]
        public void StepsStopAtAWallAndARouteKeepsToItsOwnLine()
        {
            MapTestMaps.WithFlatMap("MovementTest", f =>
            {
                MapNavigationAuthoring.AddManualBlock(f.Map, new Rect(50, 20, 4, 60)); // a wall x 50..54, z 20..80
                var grid = MapNavigationAuthoring.Bake(f.Map);
                var motor = new GridMotor(f.Map, grid, f.Character);
                var route = new RouteFollower(motor, new StatusLine());
                var body = new GameObject("Walker").transform;
                try
                {
                    body.position = f.At(40, 50);
                    var movement = new PlayerMovement(body, motor, route, 90);
                    movement.Teleported();

                    // Free steps east: up to the wall, never into it.
                    for (int i = 0; i < 100; i++)
                        movement.Travel(new Vector3(0.2f, 0, 0));
                    Assert.That(grid.IsWalkable(f.Character, body.position), Is.True);
                    Assert.That(body.position.x, Is.LessThan(50).And.GreaterThan(45), "stopped at the wall");
                    Assert.That(body.eulerAngles.y, Is.EqualTo(90).Within(0.01f), "stands facing its heading");

                    // On a route the step's length counts, not its direction: sideways root motion still walks the route.
                    body.position = f.At(40, 50);
                    Assert.That(route.PlanTo(body.position, f.At(64, 50)), Is.True);
                    for (int i = 0; i < 2000 && route.Active; i++)
                    {
                        movement.Travel(new Vector3(0, 0, 0.2f));
                        Assert.That(grid.IsWalkable(f.Character, body.position), Is.True, $"step {i} stays on open cells");
                    }
                    Assert.That(route.Active, Is.False, "arrived");
                    Assert.That(Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(64, 50)), Is.LessThan(0.6f));
                    movement.Measure(1);
                    movement.Measure(1);
                    Assert.That(movement.Speed, Is.EqualTo(0), "no movement since the last measure");
                }
                finally
                {
                    Object.DestroyImmediate(body.gameObject);
                }
            });
        }
    }
}
