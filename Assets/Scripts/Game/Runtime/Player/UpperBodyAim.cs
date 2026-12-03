using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Aim IK for a humanoid character's upper body: after the Animator has posed the bones, turns the spine (spread over
    /// its bones) as if the hips stood as in the idle, turned to the aim point, whatever the legs and hips do. The rifle
    /// clips turn the whole torso with the hips (20° in the walk, 57° in the side run, ±7° rocking in the run), so without
    /// it the rifle points off the aim while moving. The upper-body layer's own spine pose stays (the firing clip leans
    /// in, the reload bends): locking the chest to the idle's instead raised the fired rifle 16°. Arms, rifle and head
    /// ride on the chest; the hips and legs play as animated, so the feet stay where the clips put them.
    /// <see cref="PlayerBody"/> adds it to the model and gives it the aim point each frame.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Animator))]
    public sealed class UpperBodyAim : MonoBehaviour
    {
        private readonly SpineAim aim = new SpineAim();
        // Lowest first: the bones that turn.
        private Transform[] spine = new Transform[0];
        private Transform hips;
        // The hips' turn in the model's frame standing in the idle, facing straight ahead.
        private Quaternion idleHips = Quaternion.identity;
        private Vector3? point;
        private float weight = 1;

        /// <summary>How much the chest faces the aim (0: as animated, 1: fully).</summary>
        public float Weight
        {
            get => weight;
            set => weight = Mathf.Clamp01(value);
        }

        /// <summary>
        /// Works on <paramref name="animator"/>'s spine (a humanoid's). Poses it now, in its default states (standing in the
        /// idle), to learn how the hips sit facing ahead.
        /// </summary>
        public void Bind(Animator animator)
        {
            var bones = new System.Collections.Generic.List<Transform>();
            foreach (var bone in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest })
            {
                Transform t = animator.GetBoneTransform(bone);
                if (t != null)
                    bones.Add(t);
            }
            spine = bones.ToArray();
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            if (spine.Length == 0 || hips == null)
                return;
            animator.Update(0);
            idleHips = Quaternion.Inverse(transform.rotation) * hips.rotation;
            aim.Reset();
        }

        /// <summary>The point to face this frame (world); null: straight ahead of the body.</summary>
        public void AimAt(Vector3? target) => point = target;

        // After the Animator wrote this frame's pose (it writes every bone each frame, so nothing builds up).
        private void LateUpdate()
        {
            if (spine.Length == 0 || hips == null || weight <= 0)
                return;
            Quaternion facing = aim.Facing(transform.rotation, spine[spine.Length - 1].position, point, Time.deltaTime);
            // The spine above hips standing as in the idle, turned to the aim, keeps its pose on them.
            Quaternion error = Quaternion.Slerp(Quaternion.identity, facing * idleHips * Quaternion.Inverse(hips.rotation), weight);
            // An even share per bone: each turns its children too, so the chest gets the whole turn.
            Quaternion share = Quaternion.Slerp(Quaternion.identity, error, 1f / spine.Length);
            foreach (var bone in spine)
                bone.rotation = share * bone.rotation;
        }
    }

    /// <summary>
    /// Which way the chest of a body should face to aim at a point: the body's own heading turned toward it, as far as a
    /// spine twists (<see cref="MaxTwist"/>) and bends (<see cref="MaxPitch"/>), eased so a jumping aim point (the cursor
    /// crossing an enemy) does not snap. The turn is kept relative to the body, so the body turning is not lag.
    /// </summary>
    public sealed class SpineAim
    {
        /// <summary>Degrees the chest turns left or right of the body at most.</summary>
        public const float MaxTwist = 70;
        /// <summary>Degrees the chest bends up or down at most.</summary>
        public const float MaxPitch = 30;
        // Seconds: how quickly the chest follows the aim.
        private const float FollowTime = 0.06f;
        private float yaw, pitch;
        private bool started;

        /// <summary>
        /// The facing (world: a yaw, then a pitch) for a body turned <paramref name="body"/> with its chest at
        /// <paramref name="chest"/>, aiming at <paramref name="point"/> (null: ahead), after <paramref name="dt"/> seconds.
        /// </summary>
        public Quaternion Facing(Quaternion body, Vector3 chest, Vector3? point, float dt)
        {
            Vector3 ahead = body * Vector3.forward;
            float bodyYaw = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
            float wantYaw = 0, wantPitch = 0;
            if (point.HasValue)
            {
                Vector3 to = point.Value - chest;
                float flat = new Vector2(to.x, to.z).magnitude;
                if (flat > 1e-3f)
                {
                    wantYaw = Mathf.Clamp(Mathf.DeltaAngle(bodyYaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg), -MaxTwist, MaxTwist);
                    // Unity's pitch is down-positive.
                    wantPitch = Mathf.Clamp(-Mathf.Atan2(to.y, flat) * Mathf.Rad2Deg, -MaxPitch, MaxPitch);
                }
            }
            if (!started)
            {
                yaw = wantYaw;
                pitch = wantPitch;
                started = true;
            }
            else
            {
                float follow = 1 - Mathf.Exp(-Mathf.Max(0, dt) / FollowTime);
                yaw += (wantYaw - yaw) * follow;
                pitch += (wantPitch - pitch) * follow;
            }
            return Quaternion.Euler(0, bodyYaw + yaw, 0) * Quaternion.Euler(pitch, 0, 0);
        }

        /// <summary>Starts over: the next aim is taken at once.</summary>
        public void Reset() => started = false;
    }
}
