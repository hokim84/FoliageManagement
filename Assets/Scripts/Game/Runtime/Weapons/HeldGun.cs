using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A gun's model in a character's hands: the root of a weapon prefab. It names the <see cref="GunDefinition"/> it fires
    /// with, the bullet prefab it fires (<see cref="BulletModel"/>), its muzzle (and the light that flashes there), and where the left hand holds it. The character loads the prefab
    /// at run time and <see cref="Mount"/>s it in its hand-target frame (see <see cref="ArmAim.Hold"/>); the gun then keeps
    /// itself in the right hand (<see cref="FollowAim"/>).
    /// <para>
    /// Every weapon prefab is built the same way: its origin is the right hand's grip (the wrist's IK point while the hand
    /// holds the pistol grip), +Z points out of the muzzle and +Y up. The character owns the right hand's target, so every gun
    /// lands in the same place in the hand whatever its length; the gun only says where the left hand goes.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10)] // Pose the gun before the player's LateUpdate draws the aim guide.
    public sealed class HeldGun : MonoBehaviour
    {
        [SerializeField, Tooltip("How the gun fires: rate of fire, magazine, recoil, spread, weight. Empty: a default gun.")]
        private GunDefinition definition;
        [SerializeField, Tooltip("The bullet prefab it fires: damage, speed and range, and its look. Empty: a default bullet.")]
        private BulletModel bullet;
        [SerializeField, Tooltip("Where rounds leave the gun. Its rotation does not matter: rounds fly along the aim.")]
        private Transform muzzle;
        [SerializeField, Tooltip("The left hand's IK target: its position and rotation in this prefab (the origin is the right "
            + "hand's grip).")]
        private Transform leftGrip;
        [SerializeField, Tooltip("Lit for a moment on every shot. Optional.")]
        private Light muzzleFlash;
        [SerializeField, Min(0.01f), Tooltip("Seconds the muzzle light stays on after a shot.")]
        private float flashSeconds = 0.055f;

        private Transform carrySocket;
        private Transform aimFrame;
        private float aimWeight;
        private float flashLeft;

        /// <summary>The gun's specs (null: a default gun).</summary>
        public GunDefinition Definition => definition;
        /// <summary>The bullet prefab it fires (null: a default bullet).</summary>
        public BulletModel Bullet => bullet;
        public Transform Muzzle => muzzle;
        public Transform LeftGrip => leftGrip;
        public float FlashSeconds => flashSeconds;
        /// <summary>True while the muzzle light is on.</summary>
        public bool Flashing => flashLeft > 0;
        /// <summary>The left grip relative to the gun's origin (the right hand's grip).</summary>
        public Pose LeftGripPose => LocalPose(leftGrip);
        /// <summary>True when the left grip is set, so the left hand has somewhere to go.</summary>
        public bool HasLeftGrip => leftGrip != null;

        private void Awake() => StopFlash();

        /// <summary>
        /// Puts the gun in the hand-target <paramref name="frame"/> with its origin on the right hand's target
        /// (<paramref name="rightHand"/>, in the frame) and its axes on the frame's; <paramref name="socket"/> is the carry
        /// orientation at the animated right wrist, where the gun rests while the hands are not aiming.
        /// </summary>
        internal void Mount(Transform frame, Vector3 rightHand, Transform socket)
        {
            transform.SetParent(frame, false);
            transform.localPosition = rightHand;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            aimFrame = frame;
            carrySocket = socket;
        }

        /// <summary>How strongly the hands follow the aim this frame: 0 carries the gun in the animated hand, 1 points it down the aim frame.</summary>
        internal void FollowAim(float weight) => aimWeight = Mathf.Clamp01(weight);

        private void LateUpdate()
        {
            if (aimFrame == null || carrySocket == null)
                return;

            // The origin is the right grip: keep it on the solved wrist, and blend the gun between the hand's animated
            // carry rotation and the aim frame's.
            Quaternion rotation = Quaternion.Slerp(carrySocket.rotation, aimFrame.rotation, aimWeight);
            transform.SetPositionAndRotation(carrySocket.position, rotation);
        }

        /// <summary>A shot: the muzzle light comes on for <see cref="FlashSeconds"/>.</summary>
        public void Flash()
        {
            if (muzzleFlash == null)
                return;
            flashLeft = flashSeconds;
            muzzleFlash.enabled = true;
        }

        /// <summary>Counts down the muzzle light.</summary>
        public void TickFlash(float dt)
        {
            if (flashLeft <= 0)
                return;
            flashLeft -= dt;
            if (flashLeft <= 0)
                StopFlash();
        }

        public void StopFlash()
        {
            flashLeft = 0;
            if (muzzleFlash != null)
                muzzleFlash.enabled = false;
        }

        private Pose LocalPose(Transform part)
        {
            if (part == null)
                return Pose.identity;
            return new Pose(transform.InverseTransformPoint(part.position),
                Quaternion.Inverse(transform.rotation) * part.rotation);
        }
    }
}
