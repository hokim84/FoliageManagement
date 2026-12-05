using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Gives the Animator two hand goals while its firing animation plays. The goals sit in a frame that follows the aim
    /// (Arm IK Targets). The right hand's target is the character's own; a held gun (<see cref="Hold"/>) sits with its origin
    /// on it and says where the left hand goes.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class ArmAim : MonoBehaviour
    {
        private const float FireWeight = 0.8f;
        private static readonly int Fire = Animator.StringToHash(PlayerBody.FireState);
        private static readonly int Reload = Animator.StringToHash(PlayerBody.ReloadState);
        [SerializeField, Tooltip("Adjust this transform's local position and rotation inside Arm IK Targets.")]
        private Transform rightHandTarget;
        [SerializeField, Tooltip("Adjust this transform's local position and rotation inside Arm IK Targets.")]
        private Transform leftHandTarget;
        [SerializeField, Tooltip("The carry orientation at the animated right wrist: where a held gun rests while the hands "
            + "are not aiming.")]
        private Transform carrySocket;
#if UNITY_EDITOR
        [SerializeField, Tooltip("In Play Mode, apply hand IK while inspecting the targets without firing.")]
        private bool previewPose;
#endif
        private Animator animator;
        private int actionLayer;
        private ArmChain right, left;
        private ArmIkTargets targets;
        private Vector3? direction;
        private bool reloading, raised;
        private float strength;
        private HeldGun gun;

        internal static ArmAim Bind(Animator animator)
        {
            if (!animator.isHuman || !animator.avatar.isValid || animator.runtimeAnimatorController == null)
                return null;

            int layer = animator.GetLayerIndex(PlayerBody.ActionLayer);
            if (layer < 0 || !animator.HasState(layer,
                    Animator.StringToHash(PlayerBody.ActionLayer + "." + PlayerBody.HoldState)))
                return null;

            ArmChain right = ArmChain.FromAnimator(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            ArmChain left = ArmChain.FromAnimator(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            if (right == null || left == null)
                return null;

            var aim = animator.GetComponent<ArmAim>();
            if (aim == null)
                aim = animator.gameObject.AddComponent<ArmAim>();
            aim.animator = animator;
            aim.actionLayer = layer;
            aim.right = right;
            aim.left = left;
            aim.targets = ArmIkTargets.FromPrefab(animator.transform, aim.rightHandTarget, aim.leftHandTarget) ?? aim.targets;
            aim.ResetAim();
            animator.Update(0);
            return aim;
        }

        /// <param name="isRaised">True while the body stands up to shoot over cover: the hands take the firing hold before the
        /// first shot, so the rifle is already over the wall when it fires.</param>
        internal void SetAim(Vector3? shotDirection, float weight, bool isReloading, bool isRaised = false)
        {
            direction = shotDirection;
            strength = weight;
            reloading = isReloading;
            raised = isRaised;
        }

        internal void ResetAim() => direction = null;

        /// <summary>
        /// Takes <paramref name="held"/> in both hands: the gun goes into the targets' frame with its origin on the right hand's
        /// target, and the left hand's target moves to its left grip. Null lets go (the left target keeps its last grip).
        /// Before the targets exist (no authored ones) the gun waits until they are made.
        /// </summary>
        internal void Hold(HeldGun held)
        {
            gun = held;
            Grip();
        }

        /// <summary>The gun in the hands (null: none).</summary>
        internal HeldGun Held => gun;

        private void Grip()
        {
            if (gun == null || targets == null || !targets.IsValid)
                return;
            if (gun.HasLeftGrip)
                targets.GripLeft(gun.LeftGripPose);
            gun.Mount(targets.Frame, targets.Right.localPosition, carrySocket);
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (animator == null || layerIndex != actionLayer)
                return;

            if (targets == null && rightHandTarget == null && leftHandTarget == null
                && animator.GetCurrentAnimatorStateInfo(actionLayer).IsName(PlayerBody.HoldState))
            {
                targets = ArmIkTargets.Create(transform, ReadGoal(AvatarIKGoal.RightHand), ReadGoal(AvatarIKGoal.LeftHand),
                    (right.Shoulder + left.Shoulder) * 0.5f, transform.up);
                Grip();
            }

            if (targets != null && targets.IsValid)
            {
                float alignment = GetFacing(out Quaternion facing);
                float reach = targets.Follow(facing, right.Shoulder, left.Shoulder, right.Reach, left.Reach);
                float weight = strength * reach * alignment * ActionWeight();
#if UNITY_EDITOR
                if (previewPose)
                    weight = strength * reach;
#endif
                // Hold the rigid prop at both grips while letting the clip contribute wrist rotation.
                float positionWeight = gun != null ? Mathf.Clamp01(weight / FireWeight) : weight;
                WriteGoal(AvatarIKGoal.RightHand, targets.Right, positionWeight, weight);
                WriteGoal(AvatarIKGoal.LeftHand, targets.Left, positionWeight, weight);
                if (gun != null)
                    gun.FollowAim(positionWeight);
                return;
            }

            WriteGoal(AvatarIKGoal.RightHand, null, 0, 0);
            WriteGoal(AvatarIKGoal.LeftHand, null, 0, 0);
            if (gun != null)
                gun.FollowAim(0);
        }

        private float GetFacing(out Quaternion facing)
        {
            facing = targets.RestFacing;
            Vector3 shot = direction.GetValueOrDefault();
            Vector3 horizontal = Vector3.ProjectOnPlane(shot, transform.up);
            if (horizontal.sqrMagnitude <= 1e-6f)
                return 0;

            // Release the hold when a route temporarily makes the body face away from the cursor.
            float yaw = Vector3.Angle(transform.forward, horizontal);
            if (yaw >= 100)
                return 0;
            facing = Quaternion.LookRotation(shot, transform.up);
            return Mathf.InverseLerp(100, 75, yaw);
        }

        private Pose ReadGoal(AvatarIKGoal hand) => new Pose(animator.GetIKPosition(hand), animator.GetIKRotation(hand));

        private void WriteGoal(AvatarIKGoal hand, Transform goal, float positionWeight, float rotationWeight)
        {
            animator.SetIKPositionWeight(hand, positionWeight);
            animator.SetIKRotationWeight(hand, rotationWeight);
            if (goal != null && positionWeight > 0)
            {
                animator.SetIKPosition(hand, goal.position);
                animator.SetIKRotation(hand, goal.rotation);
            }
        }

        private float ActionWeight()
        {
            int current = animator.GetCurrentAnimatorStateInfo(actionLayer).shortNameHash;
            bool inTransition = animator.IsInTransition(actionLayer);
            int next = inTransition ? animator.GetNextAnimatorStateInfo(actionLayer).shortNameHash : current;
            float transition = inTransition ? animator.GetAnimatorTransitionInfo(actionLayer).normalizedTime : 0;
            bool reloadingNow = reloading || current == Reload || next == Reload;
            return Mathf.Max(FiringWeight(current == Fire, next == Fire, transition, reloadingNow), RaisedWeight(raised, reloadingNow));
        }

        internal static float RaisedWeight(bool raised, bool reloading) => raised && !reloading ? FireWeight : 0;

        internal static float FiringWeight(bool firing, bool nextFiring, float transition, bool reloading) =>
            reloading ? 0 : Mathf.Lerp(firing ? FireWeight : 0, nextFiring ? FireWeight : 0, transition);

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            Color previous = Gizmos.color;
            DrawTarget(targets?.Right ?? rightHandTarget, right?.Hand, new Color(1f, 0.48f, 0.16f));
            DrawTarget(targets?.Left ?? leftHandTarget, left?.Hand, new Color(0.2f, 0.85f, 1f));
            Gizmos.color = previous;
        }

        private static void DrawTarget(Transform target, Transform hand, Color color)
        {
            if (target == null)
                return;
            Gizmos.color = color;
            Gizmos.DrawWireSphere(target.position, 0.035f);
            Gizmos.DrawRay(target.position, target.forward * 0.12f);
            if (hand != null)
            {
                Gizmos.color = new Color(color.r, color.g, color.b, 0.5f);
                Gizmos.DrawLine(target.position, hand.position);
            }
        }
#endif
    }

    /// <summary>Editable hand targets in a shared frame that follows the aim.</summary>
    internal sealed class ArmIkTargets
    {
        private readonly Transform frame;
        private readonly Quaternion restFacing;

        private ArmIkTargets(Transform frame, Transform right, Transform left)
        {
            this.frame = frame;
            restFacing = frame.localRotation;
            Right = right;
            Left = left;
        }

        internal Transform Right { get; }
        internal Transform Left { get; }
        internal bool IsValid => frame != null && frame.parent != null
            && Right != null && Right.parent == frame && Left != null && Left.parent == frame;
        internal Quaternion RestFacing => frame.parent.rotation * restFacing;
        /// <summary>The frame that follows the aim; the hand targets (and a held gun) are its children.</summary>
        internal Transform Frame => frame;

        /// <summary>
        /// Moves the left hand's target to a gun's left grip, given from the gun's origin. The gun sits with its origin on the
        /// right hand's target and its axes on this frame's.
        /// </summary>
        internal void GripLeft(Pose left) =>
            Left.SetLocalPositionAndRotation(Right.localPosition + left.position, left.rotation);

        internal static ArmIkTargets FromPrefab(Transform model, Transform right, Transform left)
        {
            if (right == null || left == null || right == left || right.parent == null)
                return null;
            Transform frame = right.parent;
            return frame.parent == model && left.parent == frame ? new ArmIkTargets(frame, right, left) : null;
        }

        internal static ArmIkTargets Create(Transform parent, Pose right, Pose left, Vector3 center, Vector3 up)
        {
            Vector3 forward = left.position - right.position;
            if (Vector3.Cross(forward, up).sqrMagnitude <= 1e-6f)
                return null;
            Transform frame = NewTarget("Arm IK Targets", parent, new Pose(center, Quaternion.LookRotation(forward, up)));
            return new ArmIkTargets(frame, NewTarget("Right Hand IK Target", frame, right),
                NewTarget("Left Hand IK Target", frame, left));
        }

        private static Transform NewTarget(string name, Transform parent, Pose worldPose)
        {
            Transform target = new GameObject(name) { layer = parent.gameObject.layer }.transform;
            target.SetParent(parent, false);
            target.SetPositionAndRotation(worldPose.position, worldPose.rotation);
            return target;
        }

        internal float Follow(Quaternion facing, Vector3 rightShoulder, Vector3 leftShoulder, float rightReach, float leftReach)
        {
            frame.rotation = facing;
            Vector3 center = (rightShoulder + leftShoulder) * 0.5f;
            Vector3 rightReachCenter = rightShoulder - (Right.position - frame.position);
            Vector3 leftReachCenter = leftShoulder - (Left.position - frame.position);

            // Move the whole hold inward before reducing its influence. The reachable centers for each grip
            // form a sphere. Adjust the parent so local edits to each hand survive every update.
            Vector3 adjusted = center;
            for (int i = 0; i < 6; i++)
            {
                adjusted = rightReachCenter + Vector3.ClampMagnitude(adjusted - rightReachCenter, rightReach * 0.98f);
                adjusted = leftReachCenter + Vector3.ClampMagnitude(adjusted - leftReachCenter, leftReach * 0.98f);
            }
            frame.position = Vector3.MoveTowards(center, adjusted, Mathf.Min(rightReach, leftReach) * 0.25f);
            return Mathf.Min(ReachWeight(rightReach, rightShoulder, Right.position),
                ReachWeight(leftReach, leftShoulder, Left.position));
        }

        private static float ReachWeight(float reach, Vector3 shoulder, Vector3 goal) =>
            Mathf.InverseLerp(reach * 1.25f, reach, Vector3.Distance(shoulder, goal));
    }

    /// <summary>The mapped bones used to measure an arm's reach.</summary>
    internal sealed class ArmChain
    {
        private readonly Transform upper, lower, hand;

        private ArmChain(Transform upper, Transform lower, Transform hand)
        {
            this.upper = upper;
            this.lower = lower;
            this.hand = hand;
        }

        internal static ArmChain FromAnimator(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand)
        {
            Transform root = animator.GetBoneTransform(upper);
            Transform mid = animator.GetBoneTransform(lower);
            Transform tip = animator.GetBoneTransform(hand);
            return root != null && mid != null && tip != null && mid.IsChildOf(root) && tip.IsChildOf(mid)
                ? new ArmChain(root, mid, tip)
                : null;
        }

        internal Vector3 Shoulder => upper.position;
        internal Transform Hand => hand;
        internal float Reach => Vector3.Distance(Shoulder, lower.position) + Vector3.Distance(lower.position, Hand.position);
    }
}
