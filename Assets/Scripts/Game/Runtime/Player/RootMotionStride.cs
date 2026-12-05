using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The walking clips move the body: sits on the character model's Animator (Apply Root Motion on) and hands each
    /// frame's root motion, on the ground, to the body's <see cref="IGroundTraveler"/>. Because this component handles
    /// <c>OnAnimatorMove</c>, the Animator does not move the model itself, so the model stays at the body's feet.
    /// The intended velocity reaches the clips through the Animator's parameters (<see cref="PlayerBody.Animate"/>), and
    /// steers their steps (<see cref="RootMotionAim"/>).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class RootMotionStride : MonoBehaviour, IStride
    {
        internal const string RollState = "Roll";
        private static readonly int Roll = Animator.StringToHash(RollState), Death = Animator.StringToHash("Death");

        private readonly RootMotionAim aim = new RootMotionAim();
        private Animator animator;
        private IGroundTraveler traveler;
        private int layer = -1;
        private bool hasRoll, rollRequested;

        internal bool Rolling => hasRoll && (rollRequested || IsPlaying(Roll));

        /// <summary>Sends the root motion to <paramref name="target"/> from now on.</summary>
        public void Bind(IGroundTraveler target)
        {
            traveler = target;
            animator = GetComponent<Animator>();
            layer = animator.GetLayerIndex(PlayerBody.LocomotionLayer);
            if (layer < 0)
                return;
            foreach (var parameter in animator.parameters)
                if (parameter.nameHash == Roll && parameter.type == AnimatorControllerParameterType.Trigger)
                    hasRoll = animator.HasState(layer, Roll);
        }

        internal bool TryRoll()
        {
            if (!hasRoll || !animator.isActiveAndEnabled || Rolling || IsPlaying(Death))
                return false;
            animator.SetTrigger(Roll);
            rollRequested = true;
            return true;
        }

        private bool IsPlaying(int state) => layer >= 0 &&
            (animator.GetCurrentAnimatorStateInfo(layer).shortNameHash == state ||
             (animator.IsInTransition(layer) && animator.GetNextAnimatorStateInfo(layer).shortNameHash == state));

        // The clips make the steps (see OnAnimatorMove); this only keeps the way the body wants to go.
        public void Step(Vector3 intendedVelocity, float dt) => aim.Want(intendedVelocity);

        private void OnAnimatorMove()
        {
            if (traveler == null || animator == null)
                return;
            if (rollRequested && (IsPlaying(Roll) || IsPlaying(Death)))
            {
                rollRequested = false;
                animator.ResetTrigger(Roll);
            }
            Vector3 delta = aim.Steer(animator.deltaPosition);
            if (delta.sqrMagnitude > 1e-12f)
                traveler.Travel(delta);
        }
    }

    /// <summary>
    /// Root motion's pace, the body's way: a step goes as far as the clips travelled on the ground, toward where the body
    /// wants to go. The rifle clips have no side or back walks, so the blend tree mixes the forward walk into a slow
    /// strafe and the clips' own direction strays up to 18°; the steering keeps the body on its course while the feet
    /// keep the clips' pace. Standing (nothing wanted), a step is the clips' own run-out.
    /// </summary>
    public sealed class RootMotionAim
    {
        private Vector3 direction;

        /// <summary>The body wants to move at <paramref name="velocity"/> (only its direction on the ground counts).</summary>
        public void Want(Vector3 velocity)
        {
            velocity.y = 0;
            direction = velocity.sqrMagnitude > 1e-6f ? velocity.normalized : Vector3.zero;
        }

        /// <summary>The ground step for the clips' <paramref name="rootMotion"/>.</summary>
        public Vector3 Steer(Vector3 rootMotion)
        {
            rootMotion.y = 0;
            return direction == Vector3.zero ? rootMotion : direction * rootMotion.magnitude;
        }
    }
}
