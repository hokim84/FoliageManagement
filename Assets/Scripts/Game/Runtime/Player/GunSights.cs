using PWTA.MapTool;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWTA.Game
{
    /// <summary>What <see cref="GunSights"/> shows in one frame.</summary>
    public struct GunSightState
    {
        /// <summary>The cursor points somewhere the gun can aim.</summary>
        public bool HasAim;
        /// <summary>The point on the character from which the aim guide is measured.</summary>
        public Vector3 GuideOrigin;
        public Vector3 AimPoint;
        /// <summary>The aim rests on a target (the guide turns red at its end).</summary>
        public bool OnTarget;
        public bool Reloading;
        /// <summary>0 when the reload starts, 1 when it is done.</summary>
        public float ReloadProgress;
        /// <summary>The character's feet: the reload ring goes round them.</summary>
        public Vector3 Feet;
        /// <summary>Compass yaw where the ring starts filling (the top of the screen: the camera's yaw).</summary>
        public float RingStartYaw;
        /// <summary>The ground the ring lies on; null: flat at the feet.</summary>
        public MapNavigationGrid Ground;
    }

    /// <summary>
    /// The gun's state round the <see cref="Player"/>: the aim guide from the character toward the cursor, hidden while
    /// reloading, and then a ring on the ground round the character that fills clockwise as the reload completes.
    /// The player calls <see cref="Refresh"/> after the character and rifle poses have updated.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GunSights : MonoBehaviour
    {
        private const int RingSegments = 48;
        private const float RingLift = 0.12f;

        [Header("Aim guide")]
        [SerializeField, Min(1)] private float guideLength = 25;
        [SerializeField, Min(0), Tooltip("Distance from the character along the aim line before the guide starts.")]
        private float guideStartOffset = 1f;
        [SerializeField, Min(0.001f)] private float guideWidth = 0.025f;
        [SerializeField] private Color guideColor = new Color(1f, 0.6f, 0.2f, 0.7f);
        [SerializeField] private Color guideTargetColor = new Color(1f, 0.2f, 0.15f, 0.9f);
        [Header("Reload ring")]
        [SerializeField, Min(0.1f)] private float ringRadius = 0.85f;
        [SerializeField, Min(0.001f)] private float ringWidth = 0.07f;
        [SerializeField] private Color ringTrackColor = new Color(1f, 1f, 1f, 0.22f);
        [SerializeField] private Color ringFillColor = new Color(1f, 0.78f, 0.25f, 0.95f);

        private LineRenderer guide, track, fill;
        private Material material;

        /// <summary>The aim guide is drawn now.</summary>
        public bool GuideVisible => guide != null && guide.positionCount > 0;
        /// <summary>The reload ring is drawn now.</summary>
        public bool RingVisible => track != null && track.positionCount > 0;
        /// <summary>Points of the filled part of the ring (0 when hidden or empty).</summary>
        public int RingFillPoints => fill != null ? fill.positionCount : 0;
        /// <summary>A point of the filled part of the ring, from its start (0) to its end (<see cref="RingFillPoints"/> - 1).</summary>
        public Vector3 RingFillPoint(int index) => fill.GetPosition(index);

        /// <summary>Shows the guide or the reload ring for <paramref name="state"/>.</summary>
        public void Refresh(in GunSightState state)
        {
            if (guide == null)
                Build();
            if (state.HasAim && !state.Reloading)
                ShowGuide(state);
            else
                guide.positionCount = 0;
            if (state.Reloading)
                ShowRing(state);
            else
                track.positionCount = fill.positionCount = 0;
        }

        private void ShowGuide(in GunSightState state)
        {
            Vector3 line = Vector3.ClampMagnitude(state.AimPoint - state.GuideOrigin, guideLength);
            float length = line.magnitude;
            if (length <= guideStartOffset)
            {
                guide.positionCount = 0;
                return;
            }

            guide.positionCount = 2;
            guide.SetPosition(0, state.GuideOrigin + line * (guideStartOffset / length));
            guide.SetPosition(1, state.GuideOrigin + line);
            guide.startColor = guideColor;
            guide.endColor = state.OnTarget ? guideTargetColor : new Color(guideColor.r, guideColor.g, guideColor.b, 0.1f);
        }

        private void ShowRing(in GunSightState state)
        {
            track.positionCount = RingSegments;
            for (int i = 0; i < RingSegments; i++)
                track.SetPosition(i, RingPoint(state, i / (float)RingSegments));

            float progress = Mathf.Clamp01(state.ReloadProgress);
            int steps = Mathf.CeilToInt(RingSegments * progress);
            fill.positionCount = steps > 0 ? steps + 1 : 0;
            for (int i = 0; i <= steps && steps > 0; i++)
                fill.SetPosition(i, RingPoint(state, progress * i / steps));
        }

        // A point of the ring, a share of the way round clockwise (seen from above) from the start yaw.
        private Vector3 RingPoint(in GunSightState state, float share)
        {
            float yaw = state.RingStartYaw + share * 360;
            Vector3 point = state.Feet + Quaternion.Euler(0, yaw, 0) * Vector3.forward * ringRadius;
            point.y = (state.Ground != null ? state.Ground.SampleHeight(point) : state.Feet.y) + RingLift;
            return point;
        }

        private void Build()
        {
            Shader unlit = Shader.Find("Sprites/Default");
            material = new Material(unlit != null ? unlit : Shader.Find("Universal Render Pipeline/Unlit")) { hideFlags = HideFlags.DontSave };
            guide = Line("Aim Guide", guideWidth, false);
            track = Line("Reload Ring Track", ringWidth, true);
            track.startColor = track.endColor = ringTrackColor;
            fill = Line("Reload Ring", ringWidth * 1.3f, false);
            fill.startColor = fill.endColor = ringFillColor;
        }

        private LineRenderer Line(string name, float width, bool loop)
        {
            // A child, so it goes with the player; drawn in world space, so the player's transform does not move it.
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = true;
            line.sharedMaterial = material;
            line.widthMultiplier = width;
            line.loop = loop;
            line.numCornerVertices = 2;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            return line;
        }

        // The lines are children and go with the player; the material is this component's own.
        private void OnDestroy()
        {
            if (material != null)
                Destroy(material);
        }
    }
}
