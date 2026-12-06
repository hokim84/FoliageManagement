using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Secondary spring-damper physics for a bone-attached prop (backpack, pouch, charm):
    /// keeps the pivot locked to its parent bone in <c>LateUpdate</c> while swinging (<see cref="Pitch"/>, <see cref="Roll"/>)
    /// and bouncing (<see cref="BounceY"/>) in response to world linear acceleration, turning inertia, and gravity.
    /// Forward pitch is tightly clamped so a backpack never clips through the character's torso.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SpringAttachment : MonoBehaviour
    {
        [Header("Rest Pose (local to parent)")]
        [SerializeField] private Vector3 restLocalPosition;
        [SerializeField] private Vector3 restLocalEuler;

        [Header("Swing Spring (Pitch & Roll)")]
        [SerializeField, Min(1f)] private float stiffness = 140f;
        [SerializeField, Min(0.1f)] private float damping = 22f;
        [SerializeField, Min(0f), Tooltip("How strongly horizontal acceleration drives angular swing (deg per m/s^2).")]
        private float linearInertia = 0.55f;
        [SerializeField, Range(0f, 1f), Tooltip("How much gravity pulls the pack downward when the torso leans.")]
        private float gravityPull = 0.10f;
        [SerializeField, Range(0f, 75f), Tooltip("Max tilt away from the back (+X pitch, degrees).")]
        private float maxPitchBack = 10f;
        [SerializeField, Range(0f, 45f), Tooltip("Max tilt into the back (-X pitch, degrees). Keep small to prevent torso clipping.")]
        private float maxPitchForward = 2.5f;
        [SerializeField, Range(0f, 75f), Tooltip("Max sideways swing (±Z roll, degrees).")]
        private float maxRoll = 8f;

        [Header("Vertical Bounce & Filtering")]
        [SerializeField, Min(1f)] private float bounceStiffness = 115f;
        [SerializeField, Min(0.1f)] private float bounceDamping = 13f;
        [SerializeField, Min(0f)] private float bounceInertia = 0.012f;
        [SerializeField, Min(0f)] private float maxBounce = 0.065f;
        [SerializeField, Min(1f), Tooltip("Low-pass filter rate (Hz) on anchor velocity to remove animation bone jitter.")]
        private float velocitySmoothing = 16f;
        [SerializeField, Min(1f), Tooltip("Maximum world acceleration (m/s^2) fed into the spring.")]
        private float maxAcceleration = 18f;

        private bool initialised;
        private Vector3 prevAnchorPos;
        private Vector3 smoothedVelocity;
        private Vector3 prevSmoothedVelocity;
        private float pitch, pitchVel;
        private float roll, rollVel;
        private float bounceY, bounceVel;

        /// <summary>Current pitch deflection in degrees (+ tilts away from back).</summary>
        public float Pitch => pitch;
        /// <summary>Current sideways roll deflection in degrees.</summary>
        public float Roll => roll;
        /// <summary>Current vertical bounce offset in meters.</summary>
        public float BounceY => bounceY;

        public void Configure(
            Vector3 restPosition,
            Quaternion restRotation,
            float swingStiffness = 140f,
            float swingDamping = 22f,
            float inertia = 0.55f,
            float gravity = 0.10f,
            float pitchBackLimit = 10f,
            float pitchForwardLimit = 2.5f,
            float rollLimit = 8f,
            float verticalMaxBounce = 0.065f,
            float verticalBounceStiffness = 115f,
            float verticalBounceDamping = 13f,
            float verticalBounceInertia = 0.012f)
        {
            restLocalPosition = restPosition;
            restLocalEuler = restRotation.eulerAngles;
            stiffness = Mathf.Max(1f, swingStiffness);
            damping = Mathf.Max(0.1f, swingDamping);
            linearInertia = Mathf.Max(0f, inertia);
            gravityPull = Mathf.Clamp01(gravity);
            maxPitchBack = Mathf.Clamp(pitchBackLimit, 0f, 75f);
            maxPitchForward = Mathf.Clamp(pitchForwardLimit, 0f, 45f);
            maxRoll = Mathf.Clamp(rollLimit, 0f, 75f);
            maxBounce = Mathf.Max(0f, verticalMaxBounce);
            bounceStiffness = Mathf.Max(1f, verticalBounceStiffness);
            bounceDamping = Mathf.Max(0.1f, verticalBounceDamping);
            bounceInertia = Mathf.Max(0f, verticalBounceInertia);
            Snap();
        }

        /// <summary>Resets all spring deflection and velocity to rest (call on teleport/reset).</summary>
        public void Snap()
        {
            pitch = pitchVel = 0f;
            roll = rollVel = 0f;
            bounceY = bounceVel = 0f;
            smoothedVelocity = Vector3.zero;
            prevSmoothedVelocity = Vector3.zero;
            initialised = false;
            ApplyTransform();
        }

        /// <summary>
        /// Advances the spring simulation by <paramref name="dt"/> seconds for an anchor at
        /// (<paramref name="anchorWorldPos"/>, <paramref name="anchorWorldRot"/>) and applies the result.
        /// Exposed for deterministic Edit Mode tests.
        /// </summary>
        public void Step(Vector3 anchorWorldPos, Quaternion anchorWorldRot, float dt)
        {
            if (dt <= 1e-5f)
                return;
            dt = Mathf.Min(dt, 0.05f);

            if (!initialised)
            {
                prevAnchorPos = anchorWorldPos;
                smoothedVelocity = Vector3.zero;
                prevSmoothedVelocity = Vector3.zero;
                initialised = true;
                ApplyTransform();
                return;
            }

            Vector3 rawVelocity = (anchorWorldPos - prevAnchorPos) / dt;
            // Ignore huge velocity spikes (e.g. unannounced teleports) so the spring never explodes.
            if (rawVelocity.sqrMagnitude > 400f)
            {
                prevAnchorPos = anchorWorldPos;
                smoothedVelocity = Vector3.zero;
                prevSmoothedVelocity = Vector3.zero;
                return;
            }

            // Low-pass filter velocity before differentiating so animation bone jitter does not make the pack tremble.
            float alpha = 1f - Mathf.Exp(-Mathf.Max(1f, velocitySmoothing) * dt);
            smoothedVelocity = Vector3.Lerp(smoothedVelocity, rawVelocity, alpha);
            Vector3 worldAccel = Vector3.ClampMagnitude((smoothedVelocity - prevSmoothedVelocity) / dt, Mathf.Max(1f, maxAcceleration));
            prevAnchorPos = anchorWorldPos;
            prevSmoothedVelocity = smoothedVelocity;

            // Convert world acceleration into the rest frame (+Z forward, +Y up, +X right).
            Quaternion restWorldRot = anchorWorldRot * Quaternion.Euler(restLocalEuler);
            Quaternion invRot = Quaternion.Inverse(restWorldRot);
            Vector3 localAccel = invRot * worldAccel;
            Vector3 localDown = invRot * Vector3.down;

            // Forward acceleration (+Z) lags the pack backward (+pitch); right acceleration (+X) lags it left (+roll).
            float targetPitch = localAccel.z * linearInertia + localDown.z * (-gravityPull * 45f);
            float targetRoll = localAccel.x * linearInertia + localDown.x * (gravityPull * 45f);
            float targetBounce = Mathf.Clamp(-localAccel.y * bounceInertia, -maxBounce, maxBounce);

            // Semi-implicit Euler spring-damper integration (no bounce-back at limits for a firm strapped feel).
            pitchVel += ((targetPitch - pitch) * stiffness - pitchVel * damping) * dt;
            pitch += pitchVel * dt;
            if (pitch > maxPitchBack) { pitch = maxPitchBack; if (pitchVel > 0f) pitchVel = 0f; }
            else if (pitch < -maxPitchForward) { pitch = -maxPitchForward; if (pitchVel < 0f) pitchVel = 0f; }

            rollVel += ((targetRoll - roll) * stiffness - rollVel * damping) * dt;
            roll += rollVel * dt;
            if (roll > maxRoll) { roll = maxRoll; if (rollVel > 0f) rollVel = 0f; }
            else if (roll < -maxRoll) { roll = -maxRoll; if (rollVel < 0f) rollVel = 0f; }

            bounceVel += ((targetBounce - bounceY) * bounceStiffness - bounceVel * bounceDamping) * dt;
            bounceY += bounceVel * dt;
            if (bounceY > maxBounce) { bounceY = maxBounce; if (bounceVel > 0f) bounceVel = 0f; }
            else if (bounceY < -maxBounce) { bounceY = -maxBounce; if (bounceVel < 0f) bounceVel = 0f; }

            ApplyTransform();
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying)
                return;
            Transform parent = transform.parent;
            Vector3 anchorPos = parent != null ? parent.TransformPoint(restLocalPosition) : transform.position;
            Quaternion anchorRot = parent != null ? parent.rotation : Quaternion.identity;
            Step(anchorPos, anchorRot, Time.deltaTime);
        }

        private void ApplyTransform()
        {
            transform.localPosition = restLocalPosition + new Vector3(0f, bounceY, 0f);
            transform.localRotation = Quaternion.Euler(restLocalEuler) * Quaternion.Euler(pitch, 0f, roll);
        }
    }
}
