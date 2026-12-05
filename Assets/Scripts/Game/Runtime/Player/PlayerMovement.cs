using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Puts the player's ground steps on its body: along the planned route while one is active, else wherever the grid
    /// allows (sliding along walls). It keeps the heading the body faces and the body's measured ground speed. The steps come from an <see cref="IStride"/>: the code, or the clips' root motion.
    /// </summary>
    public sealed class PlayerMovement : IGroundTraveler
    {
        private readonly Transform body;
        private readonly GridMotor motor;
        private readonly RouteFollower route;
        private float heading;
        private Vector3 measuredFrom;

        public PlayerMovement(Transform body, GridMotor motor, RouteFollower route, float heading)
        {
            this.body = body;
            this.motor = motor;
            this.route = route;
            this.heading = heading;
            measuredFrom = body.position;
        }

        /// <summary>Compass yaw the body faces.</summary>
        public float Heading => heading;
        /// <summary>Ground speed over the last frame (m/s), whatever moved the body.</summary>
        public float Speed { get; private set; }

        /// <summary>Turns the heading toward <paramref name="yaw"/> by at most <paramref name="maxDegrees"/>.</summary>
        public void Turn(float yaw, float maxDegrees) => heading = Mathf.MoveTowardsAngle(heading, yaw, maxDegrees);

        /// <summary>
        /// A step on the ground: on a route, that far along the route (its line, not the step's direction, so the body
        /// stays on the planned path); otherwise the step itself where the grid allows. Then the body stands on the ground.
        /// </summary>
        public void Travel(Vector3 delta)
        {
            if (!motor.HasGrid)
                return;
            delta.y = 0;
            if (route.Active)
                route.Advance(body, delta.magnitude);
            else
                motor.TryMove(body, delta);
            motor.Stand(body, heading);
        }

        /// <summary>Ends the frame's moves: the body stands on the ground facing its heading.</summary>
        public void Settle() => motor.Stand(body, heading);

        /// <summary>Measures the ground speed from where the body was at the last call, <paramref name="dt"/> seconds ago.</summary>
        public void Measure(float dt)
        {
            Vector3 moved = body.position - measuredFrom;
            moved.y = 0;
            Speed = dt > 0 ? moved.magnitude / dt : 0;
            measuredFrom = body.position;
        }

        /// <summary>The body was put somewhere new: no speed across the jump, standing on the ground.</summary>
        public void Teleported()
        {
            motor.Stand(body, heading);
            measuredFrom = body.position;
            Speed = 0;
        }
    }
}
