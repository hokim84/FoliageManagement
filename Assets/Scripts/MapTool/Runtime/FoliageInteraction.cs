using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Pushes vegetation aside along the paths of <see cref="FoliageInteractor"/> objects (characters, vehicles). The
    /// path is kept as segments: each interactor owns a live segment from its last trail point to where it is now, and
    /// every finished segment stays behind as trail whose strength fades out over the interactor's recovery time.
    /// Because the shader measures the distance to a segment rather than to separate points, nothing appears or vanishes
    /// abruptly while walking.
    /// <para>
    /// The bending is done by the wind code in BotD_Wind_ShaderGraph.cginc (GetFoliagePush), scaled per material by
    /// BotD/Lit's Character Push (_InteractionResponse); materials at 0 ignore it. A scene's <see cref="FoliageEffects"/>
    /// owns one and uploads it before each camera renders.
    /// </para>
    /// </summary>
    public sealed class FoliageInteraction
    {
        /// <summary>Segments the shader takes at once (live interactors plus trail).</summary>
        public const int MaxSlots = 16;

        private static readonly int StartId = Shader.PropertyToID("_FoliagePushA");
        private static readonly int EndId = Shader.PropertyToID("_FoliagePushB");
        private static readonly int ParamsId = Shader.PropertyToID("_FoliagePushParams");
        private static readonly int CountId = Shader.PropertyToID("_FoliagePushCount");

        private struct TrailSegment
        {
            public Vector3 start, end;
            public float time, radius, strength, reach, recovery;
        }

        private readonly Func<float> clock;
        private readonly List<FoliageInteractor> interactors = new List<FoliageInteractor>();
        private readonly List<TrailSegment> trail = new List<TrailSegment>();
        private readonly Vector4[] segmentStart = new Vector4[MaxSlots];
        private readonly Vector4[] segmentEnd = new Vector4[MaxSlots];
        private readonly Vector4[] parameters = new Vector4[MaxSlots];
        // Segments that could be drawn, ranked by distance to the viewer when there is one.
        private readonly List<Candidate> candidates = new List<Candidate>();
        private static readonly Comparison<Candidate> NearestFirst = (a, b) => a.distanceSq.CompareTo(b.distanceSq);
        private int count;

        private struct Candidate
        {
            public Vector3 start, end;
            public float radius, strength, reach, distanceSq;
        }

        /// <summary>Trail timed by <paramref name="now"/> (seconds; default <see cref="FoliageClock.Now"/>).</summary>
        public FoliageInteraction(Func<float> now = null) => clock = now ?? FoliageClock.Now;

        /// <summary>The time trail segments are measured in.</summary>
        public float Now => clock();

        /// <summary>
        /// Trail segments each interactor may keep alive at once so that, with one live segment per interactor,
        /// everything fits in <see cref="MaxSlots"/>. Segments cut off for lack of slots would make plants spring back early.
        /// </summary>
        public float TrailBudget
        {
            get
            {
                int n = Mathf.Max(1, interactors.Count);
                return Mathf.Max(1f, (MaxSlots - n) / (float)n);
            }
        }

        /// <summary>Slots filled by the last <see cref="Collect"/>.</summary>
        public int ActiveCount => count;
        /// <summary>Collected segment starts: position xyz and radius w.</summary>
        public IReadOnlyList<Vector4> SegmentStarts => segmentStart;
        /// <summary>Collected segment ends: position xyz and faded strength w.</summary>
        public IReadOnlyList<Vector4> SegmentEnds => segmentEnd;
        /// <summary>Trail segments still fading (not counting live ones).</summary>
        public int TrailCount => trail.Count;
        public int InteractorCount => interactors.Count;

        public void Register(FoliageInteractor interactor)
        {
            if (interactor != null && !interactors.Contains(interactor))
                interactors.Add(interactor);
        }

        public void Unregister(FoliageInteractor interactor) => interactors.Remove(interactor);

        /// <summary>Removes every trail segment, for example when a map is reloaded.</summary>
        public void ClearTrail() => trail.Clear();

        /// <summary>Leaves a finished piece of an interactor's path behind to fade out.</summary>
        public void AddTrailSegment(Vector3 start, Vector3 end, float radius, float strength, float reach, float recovery)
        {
            if (recovery <= 0f || strength <= 0f)
                return;
            trail.Add(new TrailSegment
            {
                start = start, end = end, time = clock(), radius = radius, strength = strength, reach = reach,
                recovery = recovery
            });
            // Segments beyond what the shader can take are never drawn; drop them now.
            if (trail.Count > MaxSlots * 2)
                trail.RemoveRange(0, trail.Count - MaxSlots * 2);
        }

        /// <summary>
        /// Strength left in a trail segment <paramref name="age"/> seconds old: it holds at first, then eases back up
        /// (smoothstep), so plants neither jump at the start nor at the end.
        /// </summary>
        public static float Fade(float age, float recovery)
        {
            float t = Mathf.Clamp01(age / Mathf.Max(recovery, 1e-4f));
            return 1f - t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Fills the upload arrays. Without a <paramref name="viewer"/>: live segments first, then the newest trail segments.
        /// With one (the camera about to render): the segments nearest it first, live or trail, so a crowd far away cannot
        /// take every slot from the character in view.
        /// </summary>
        public void Collect(Vector3? viewer = null)
        {
            float now = clock();
            trail.RemoveAll(p => now - p.time >= p.recovery);

            candidates.Clear();
            for (int i = interactors.Count - 1; i >= 0; i--)
            {
                FoliageInteractor it = interactors[i];
                if (it == null)
                {
                    interactors.RemoveAt(i);
                    continue;
                }
                if (it.isActiveAndEnabled && it.Strength > 0f)
                    Add(it.SegmentStart, it.PushPosition, it.Radius, it.Strength, it.VerticalReach, viewer);
            }
            // Newest first, so the ones left out when slots run short are the most faded.
            for (int i = trail.Count - 1; i >= 0; i--)
            {
                TrailSegment p = trail[i];
                Add(p.start, p.end, p.radius, p.strength * Fade(now - p.time, p.recovery), p.reach, viewer);
            }
            if (viewer.HasValue)
                candidates.Sort(NearestFirst);

            count = 0;
            for (int i = 0; i < candidates.Count && count < MaxSlots; i++)
                Write(candidates[i].start, candidates[i].end, candidates[i].radius, candidates[i].strength, candidates[i].reach);
            for (int i = count; i < MaxSlots; i++)
            {
                segmentStart[i] = Vector4.zero;
                segmentEnd[i] = Vector4.zero;
                parameters[i] = Vector4.zero;
            }
        }

        /// <summary>Collects (nearest <paramref name="viewer"/> first, when given) and sets the shader globals.</summary>
        public void Upload(Vector3? viewer = null)
        {
            Collect(viewer);
            Shader.SetGlobalVectorArray(StartId, segmentStart);
            Shader.SetGlobalVectorArray(EndId, segmentEnd);
            Shader.SetGlobalVectorArray(ParamsId, parameters);
            Shader.SetGlobalFloat(CountId, count);
        }

        /// <summary>Tells the shaders nothing pushes (a scene's effects went away).</summary>
        public static void UploadNone() => Shader.SetGlobalFloat(CountId, 0);

        private void Add(Vector3 start, Vector3 end, float radius, float strength, float reach, Vector3? viewer)
        {
            // Distance to the segment's end on the ground plane (sorting is stable enough for a ranking).
            float d = viewer.HasValue ? new Vector2(end.x - viewer.Value.x, end.z - viewer.Value.z).sqrMagnitude : 0;
            candidates.Add(new Candidate { start = start, end = end, radius = radius, strength = strength, reach = reach, distanceSq = d });
        }

        private void Write(Vector3 start, Vector3 end, float radius, float strength, float reach)
        {
            segmentStart[count] = new Vector4(start.x, start.y, start.z, radius);
            segmentEnd[count] = new Vector4(end.x, end.y, end.z, strength);
            parameters[count] = new Vector4(reach, 0, 0, 0);
            count++;
        }
    }
}
