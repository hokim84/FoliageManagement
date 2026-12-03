using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Makes vegetation lean away from this object (a character, a vehicle) and from the path it has
    /// just walked. The lean grows gradually toward the object, plants on the path itself point the
    /// way it went, and everything straightens again over <see cref="Recovery"/> seconds. Only
    /// materials whose BotD/Lit Character Push (_InteractionResponse) is above 0 react.
    /// It joins its scene's <see cref="FoliageEffects"/> when enabled (see <see cref="FoliageInteraction"/>).
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Map Tool/Foliage Interactor")]
    public class FoliageInteractor : MonoBehaviour
    {
        [SerializeField, Min(0.05f), Tooltip("Meters from the path within which plants lean. The outward lean peaks at 40% of it.")]
        private float radius = 1.5f;
        [SerializeField, Min(0f), Tooltip("Lean at the peak, multiplied by each material's Character Push. 1 x Character Push 1 is a full lean; above that the area of full lean widens.")]
        private float strength = 1f;
        [SerializeField, Min(0f), Tooltip("Seconds plants take to straighten after the object has passed. 0 = at once.")]
        private float recovery = 1.2f;
        [SerializeField, Min(0.1f), Tooltip("Plants more than this far above or below the path are not pushed (fades out over the same distance again).")]
        private float verticalReach = 1.5f;
        [SerializeField, Tooltip("Push point relative to the object's pivot, in world space.")]
        private Vector3 offset = Vector3.zero;

        // A finished trail segment every 0.6 radius of movement; shorter only follows curves closer.
        // Faster movement makes segments longer, so the trail never needs more shader slots than it has.
        private const float SegmentLengthFraction = 0.6f;
        private Vector3 segmentStart;
        private float segmentStartTime;
        private Vector3 lastPosition;
        private bool hasSegmentStart;
        // The scene's push field, found when enabled.
        private FoliageInteraction field;

        public float Radius { get => radius; set => radius = Mathf.Max(0.05f, value); }
        public float Strength { get => strength; set => strength = Mathf.Max(0f, value); }
        public float Recovery { get => recovery; set => recovery = Mathf.Max(0f, value); }
        public float VerticalReach { get => verticalReach; set => verticalReach = Mathf.Max(0.1f, value); }
        public Vector3 Offset { get => offset; set => offset = value; }
        public Vector3 PushPosition => transform.position + offset;
        /// <summary>Start of the live segment: where the last finished trail segment ended.</summary>
        public Vector3 SegmentStart => hasSegmentStart ? segmentStart : PushPosition;

        private void OnEnable()
        {
            hasSegmentStart = false;
            Join();
        }

        // Registers with the scene's push field (null while the scene is still loading: LateUpdate tries again).
        private void Join()
        {
            field = FoliageEffects.For(this)?.Interaction;
            field?.Register(this);
        }

        private void OnDisable()
        {
            if (field != null)
            {
                field.Unregister(this);
                // Let the plants under it straighten instead of snapping back.
                field.AddTrailSegment(SegmentStart, PushPosition, radius, strength, verticalReach, recovery);
            }
            field = null;
            hasSegmentStart = false;
        }

        private void LateUpdate()
        {
            if (field == null)
                Join();
            if (field == null)
                return;
            Vector3 position = PushPosition;
            float now = field.Now;
            // A jump in one frame (teleport, reset) leaves no trail along the jump.
            if (!hasSegmentStart || (position - lastPosition).magnitude >= 5f * radius)
            {
                segmentStart = position;
                segmentStartTime = now;
                lastPosition = position;
                hasSegmentStart = true;
                return;
            }
            lastPosition = position;

            float moved = (position - segmentStart).magnitude;
            float length = Mathf.Max(0.1f, radius * SegmentLengthFraction);
            float elapsed = now - segmentStartTime;
            if (elapsed > 1e-4f && recovery > 0f)
            {
                // Moving at this speed, a trail lasting `recovery` seconds spans speed * recovery meters.
                float speed = moved / elapsed;
                length = Mathf.Max(length, speed * recovery / field.TrailBudget);
            }
            if (moved < length)
                return;
            field.AddTrailSegment(segmentStart, position, radius, strength, verticalReach, recovery);
            segmentStart = position;
            segmentStartTime = now;
        }

        /// <summary>Forgets the live segment, for example after moving the object by hand.</summary>
        public void ResetPath() => hasSegmentStart = false;
    }
}
