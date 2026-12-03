using System;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Where the camera looks besides the player, as pure functions of the view (no state, no devices):
    /// <list type="bullet">
    /// <item>the cursor pulls the view towards it: past a dead zone round the screen centre, the focus slides along the
    /// ground in the cursor's direction until, at <c>limitPull</c> of the way to the screen edge, the player reaches the
    /// screen limit (a margin of <c>screenMargin</c> on every side, see <see cref="SlideToLimit"/>);</item>
    /// <item>pulled further (<see cref="Overflow"/>), the slide stays at the limit and the camera tilts from its orbit
    /// pitch down to <c>forwardPitch</c> by as much as the cursor pulls past, whichever way it is;</item>
    /// <item>zoomed in (closer than <see cref="CloseDistance"/>), it tilts down by up to <c>maxPitchDrop</c> (never below
    /// <c>minPitch</c>) and leads ahead of the player.</item>
    /// </list>
    /// <see cref="GameCamera"/> eases towards what this returns.
    /// </summary>
    [Serializable]
    public sealed class CameraFraming
    {
        /// <summary>Where a camera stands and how it is turned.</summary>
        public readonly struct ViewPose
        {
            public readonly Vector3 Position;
            public readonly Quaternion Rotation;

            public ViewPose(Vector3 position, Quaternion rotation)
            {
                Position = position;
                Rotation = rotation;
            }
        }

        [Header("Cursor look-ahead")]
        [SerializeField, Range(0, 0.9f), Tooltip("Share of the half screen round the centre where the cursor moves nothing.")]
        private float deadZone = 0.15f;
        [SerializeField, Range(0.1f, 1), Tooltip("How far the cursor pulls (0 at the dead zone, 1 at the screen edge) when the player reaches the screen limit. Further, the camera tilts.")]
        private float limitPull = 0.7f;
        [SerializeField, Range(0.1f, 2), Tooltip("Longest slide, as a share of the camera distance. Where the limit is further (low pitch, cursor below), the player stays inside it.")]
        private float maxSlide = 0.6f;
        [SerializeField, Min(0), Tooltip("How fast the view follows the cursor (1/s).")]
        private float shiftSharpness = 4;
        [SerializeField, Range(0, 0.49f), Tooltip("The player stays at least this share of the screen away from every edge.")]
        private float screenMargin = 1 / 3f;

        [Header("Looking ahead past the limit")]
        [SerializeField, Range(-10, 45), Tooltip("Pitch the camera tilts to when the cursor pulls past the screen limit.")]
        private float forwardPitch = 10;
        [SerializeField, Min(0), Tooltip("How fast it tilts to and from that pitch (1/s).")]
        private float forwardSharpness = 1.5f;

        [Header("Close-up tilt")]
        [SerializeField, Min(0), Tooltip("Closer than this the camera tilts towards the horizon and leads ahead.")]
        private float closeDistance = 10;
        [SerializeField, Range(0, 45), Tooltip("Degrees taken off the pitch at the nearest zoom.")]
        private float maxPitchDrop = 14;
        [SerializeField, Range(-10, 45), Tooltip("The close-up tilt never goes below this pitch.")]
        private float minPitch = 6;
        [SerializeField, Min(0), Tooltip("Meters the focus leads ahead of the player at the nearest zoom.")]
        private float closeLead = 2;

        public float ShiftSharpness => shiftSharpness;
        public float ForwardSharpness => forwardSharpness;
        public float CloseDistance => closeDistance;
        public float ScreenMargin => screenMargin;

        // ------------------------------------------------------------------------- cursor

        /// <summary>A screen pixel as -1..1 from the centre (x right, y up), clamped to the screen.</summary>
        public static Vector2 CursorFromScreen(Vector2 pixel, Vector2 screenSize)
        {
            if (screenSize.x <= 0 || screenSize.y <= 0)
                return Vector2.zero;
            return new Vector2(Mathf.Clamp(pixel.x / screenSize.x * 2 - 1, -1, 1), Mathf.Clamp(pixel.y / screenSize.y * 2 - 1, -1, 1));
        }

        /// <summary>How hard the cursor pulls: 0 inside the dead zone, 1 at the screen edge, eased between.</summary>
        public float Pull(Vector2 cursor)
        {
            float magnitude = cursor.magnitude;
            if (magnitude <= deadZone)
                return 0;
            return Mathf.SmoothStep(0, 1, (Mathf.Min(magnitude, 1) - deadZone) / (1 - deadZone));
        }

        /// <summary>Share (0..1) of the slide to the screen limit for this pull: all of it from <c>limitPull</c> on.</summary>
        public float SlideShare(float pull) => Mathf.Clamp01(pull / limitPull);

        /// <summary>How far (0..1) the cursor pulls past the point where the player reaches the limit: 1 at the screen edge.</summary>
        public float Overflow(float pull) => limitPull >= 1 ? 0 : Mathf.Clamp01((pull - limitPull) / (1 - limitPull));

        /// <summary>
        /// The slide of the view from <paramref name="focus"/>, along the ground in the cursor's direction (screen right is
        /// the view's right, screen up its forward), that puts <paramref name="subject"/> on the screen limit, at most
        /// <c>maxSlide</c> of the distance. Zero for a centred cursor.
        /// </summary>
        public Vector3 SlideToLimit(Vector2 cursor, Vector3 subject, Vector3 focus, float pitch, float yaw, float distance,
            float verticalFov, float aspect)
        {
            if (cursor.sqrMagnitude < 1e-8f)
                return Vector3.zero;
            Vector2 direction = cursor.normalized;
            Vector3 probe = Quaternion.Euler(0, yaw, 0) * new Vector3(direction.x, 0, direction.y) * (distance * maxSlide);
            return probe * AllowedShare(subject, focus, probe, pitch, yaw, distance, verticalFov, aspect);
        }

        // ------------------------------------------------------------------------- screen limit

        /// <summary>The camera looking at <paramref name="lookAt"/> from <paramref name="distance"/> meters at this pitch and yaw.</summary>
        public static ViewPose Place(Vector3 lookAt, float pitch, float yaw, float distance)
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0);
            return new ViewPose(lookAt - rotation * Vector3.forward * distance, rotation);
        }

        /// <summary>Viewport position (0..1, origin bottom left) of a world point; NaN behind the camera.</summary>
        public static Vector2 ToViewport(Vector3 world, ViewPose pose, float verticalFov, float aspect)
        {
            Vector3 local = Quaternion.Inverse(pose.Rotation) * (world - pose.Position);
            if (local.z <= 1e-4f)
                return new Vector2(float.NaN, float.NaN);
            float tanY = Mathf.Tan(verticalFov * 0.5f * Mathf.Deg2Rad), tanX = tanY * aspect;
            return new Vector2(0.5f + local.x / (local.z * tanX) * 0.5f, 0.5f + local.y / (local.z * tanY) * 0.5f);
        }

        /// <summary>True when a viewport point keeps the margin from every edge.</summary>
        public bool InsideLimit(Vector2 viewport) =>
            viewport.x >= screenMargin - 1e-4f && viewport.x <= 1 - screenMargin + 1e-4f &&
            viewport.y >= screenMargin - 1e-4f && viewport.y <= 1 - screenMargin + 1e-4f;

        /// <summary>
        /// The largest share (0..1) of <paramref name="shift"/> the view can slide from <paramref name="focus"/> and still keep
        /// <paramref name="subject"/> (the player) inside the limit. 1 when the whole slide fits; 0 when even none does.
        /// </summary>
        public float AllowedShare(Vector3 subject, Vector3 focus, Vector3 shift, float pitch, float yaw, float distance,
            float verticalFov, float aspect)
        {
            bool Fits(float share) => InsideLimit(ToViewport(subject, Place(focus + shift * share, pitch, yaw, distance), verticalFov, aspect));
            if (shift.sqrMagnitude < 1e-8f || Fits(1))
                return 1;
            if (!Fits(0))
                return 0;
            float low = 0, high = 1;
            for (int i = 0; i < 12; i++)
            {
                float middle = (low + high) * 0.5f;
                if (Fits(middle)) low = middle; else high = middle;
            }
            return low;
        }

        // ------------------------------------------------------------------------- looking ahead

        /// <summary><paramref name="pitch"/> tilted towards <c>forwardPitch</c> by <paramref name="ahead"/> (0..1); never raised.</summary>
        public float AheadPitch(float pitch, float ahead) =>
            Mathf.Lerp(pitch, Mathf.Min(pitch, forwardPitch), Mathf.Clamp01(ahead));

        // ------------------------------------------------------------------------- close up

        /// <summary>0 at <see cref="CloseDistance"/> or further, 1 at <paramref name="nearest"/>, eased between.</summary>
        public float Closeness(float distance, float nearest)
        {
            if (closeDistance <= nearest)
                return 0;
            return Mathf.SmoothStep(0, 1, (closeDistance - distance) / (closeDistance - nearest));
        }

        /// <summary>The pitch to show for the orbit's <paramref name="pitch"/> at this closeness; never raises it.</summary>
        public float Pitch(float pitch, float closeness) =>
            pitch <= minPitch ? pitch : Mathf.Max(minPitch, pitch - maxPitchDrop * Mathf.Clamp01(closeness));

        /// <summary>How far ahead (along compass <paramref name="yaw"/>) the focus leads at this closeness.</summary>
        public Vector3 Lead(float yaw, float closeness) =>
            Quaternion.Euler(0, yaw, 0) * Vector3.forward * (closeLead * Mathf.Clamp01(closeness));
    }
}
