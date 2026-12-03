using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Puts a ground step on a body (the grid, a planned route and the ground decide where it ends up).</summary>
    public interface IGroundTraveler
    {
        /// <summary>Moves the body by <paramref name="delta"/> on the ground; its height is ignored.</summary>
        void Travel(Vector3 delta);
    }

    /// <summary>
    /// Where a body's ground steps come from each frame: the code (<see cref="ScriptedStride"/>) or the walking clips'
    /// root motion (<see cref="RootMotionStride"/>). Either way the steps go to an <see cref="IGroundTraveler"/>.
    /// </summary>
    public interface IStride
    {
        /// <summary>The body wants to move at <paramref name="intendedVelocity"/> (m/s, world, on the ground) for <paramref name="dt"/> seconds.</summary>
        void Step(Vector3 intendedVelocity, float dt);
    }

    /// <summary>The code moves the body: the intended velocity for the frame, at once. The capsule body and tests use it.</summary>
    public sealed class ScriptedStride : IStride
    {
        private readonly IGroundTraveler traveler;

        public ScriptedStride(IGroundTraveler traveler) => this.traveler = traveler;

        public void Step(Vector3 intendedVelocity, float dt)
        {
            Vector3 delta = intendedVelocity * dt;
            delta.y = 0;
            if (delta.sqrMagnitude > 1e-12f)
                traveler.Travel(delta);
        }
    }
}
