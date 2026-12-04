using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Keeps the visual rifle in the dominant hand and turns its forward axis toward the aim during fire.</summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10)] // Pose the rifle before the player's LateUpdate draws the aim guide.
    public sealed class HeldRifle : MonoBehaviour
    {
        [SerializeField, Tooltip("The carry orientation at the animated right wrist.")]
        private Transform carrySocket;
        private Transform grip;
        private float aimWeight;

        internal void FollowGrip(Transform rightGrip, float weight)
        {
            grip = rightGrip;
            aimWeight = Mathf.Clamp01(weight);
        }

        private void LateUpdate()
        {
            if (grip == null || grip.parent == null || carrySocket == null)
                return;

            // Arm IK Targets and the rifle mesh share the same local frame. Keep the right grip at the
            // solved wrist even while blending the visual back into the hand's animated carry rotation.
            Transform aimFrame = grip.parent;
            Quaternion rotation = Quaternion.Slerp(carrySocket.rotation, aimFrame.rotation, aimWeight);
            Vector3 gripOffset = Vector3.Scale(grip.localPosition, aimFrame.lossyScale);
            transform.SetPositionAndRotation(carrySocket.position - rotation * gripOffset, rotation);
        }
    }
}
