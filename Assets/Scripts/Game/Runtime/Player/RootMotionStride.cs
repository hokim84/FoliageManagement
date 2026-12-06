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

        // The clips make the steps (see OnAnimatorMove); this only keeps the way and speed the body wants to go.
        public void Step(Vector3 intendedVelocity, float dt) => aim.Want(intendedVelocity, dt);

        private void OnAnimatorMove()
        {
            if (traveler == null || animator == null)
                return;
            if (rollRequested && (IsPlaying(Roll) || IsPlaying(Death)))
            {
                rollRequested = false;
                animator.ResetTrigger(Roll);
            }
            bool useClipSpeed = Rolling || IsPlaying(Death);
            Vector3 delta = aim.Steer(animator.deltaPosition, matchIntendedSpeed: !useClipSpeed);
            if (delta.sqrMagnitude > 1e-12f)
                traveler.Travel(delta);
        }
    }

    /// <summary>
    /// Root motion's direction and speed control: while moving normally, normalizes ground step length to the intended
    /// velocity so every direction (including left/right diagonals) travels at the exact same speed regardless of
    /// blend-tree root-motion asymmetry. During rolls, death, or stop run-out, falls back to the clip's own root motion.
    /// </summary>
    public sealed class RootMotionAim
    {
        private Vector3 direction;
        private float wantedStep;
        private bool hasWantedStep;

        /// <summary>The body wants to move at <paramref name="velocity"/> (only its direction on the ground counts).</summary>
        public void Want(Vector3 velocity)
        {
            velocity.y = 0;
            direction = velocity.sqrMagnitude > 1e-6f ? velocity.normalized : Vector3.zero;
            wantedStep = 0;
            hasWantedStep = false;
        }

        /// <summary>The body wants to move at <paramref name="velocity"/> over <paramref name="dt"/> seconds on the ground.</summary>
        public void Want(Vector3 velocity, float dt)
        {
            velocity.y = 0;
            float speed = velocity.magnitude;
            if (speed > 1e-3f)
            {
                direction = velocity / speed;
                wantedStep = speed * Mathf.Max(0, dt);
                hasWantedStep = dt > 0;
            }
            else
            {
                direction = Vector3.zero;
                wantedStep = 0;
                hasWantedStep = false;
            }
        }

        /// <summary>The ground step for the clips' <paramref name="rootMotion"/> at the clips' own pace.</summary>
        public Vector3 Steer(Vector3 rootMotion) => Steer(rootMotion, matchIntendedSpeed: false);

        /// <summary>
        /// The ground step for <paramref name="rootMotion"/>. When <paramref name="matchIntendedSpeed"/> is true and an
        /// intended speed was provided via <see cref="Want(Vector3, float)"/>, the step length matches that intended speed
        /// so diagonal movement is perfectly symmetric across left and right.
        /// </summary>
        public Vector3 Steer(Vector3 rootMotion, bool matchIntendedSpeed)
        {
            rootMotion.y = 0;
            if (direction == Vector3.zero)
                return rootMotion;
            if (matchIntendedSpeed && hasWantedStep)
            {
                hasWantedStep = false;
                return direction * wantedStep;
            }
            return direction * rootMotion.magnitude;
        }
    }
}
