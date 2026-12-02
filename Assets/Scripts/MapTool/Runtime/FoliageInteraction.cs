using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWTA.MapTool
{
    /// <summary>
    /// Pushes vegetation aside along the paths of <see cref="FoliageInteractor"/> objects (characters,
    /// vehicles). The path is kept as segments: each interactor owns a live segment from its last
    /// trail point to where it is now, and every finished segment stays behind as trail whose strength
    /// fades out over the interactor's recovery time. Because the shader measures the distance to a
    /// segment rather than to separate points, nothing appears or vanishes abruptly while walking.
    ///
    /// The bending is done by the wind code in BotD_Wind_ShaderGraph.cginc (GetFoliagePush), scaled
    /// per material by BotD/Lit's Character Push (_InteractionResponse); materials at 0 ignore it.
    /// </summary>
    public static class FoliageInteraction
    {
        /// <summary>Segments the shader takes at once (live interactors plus trail).</summary>
        public const int MaxSlots = 16;

        private struct TrailSegment
        {
            public Vector3 start, end;
            public float time, radius, strength, reach, recovery;
        }

        private static readonly List<FoliageInteractor> interactors = new List<FoliageInteractor>();
        private static readonly List<TrailSegment> trail = new List<TrailSegment>();
        private static readonly Vector4[] segmentStart = new Vector4[MaxSlots];
        private static readonly Vector4[] segmentEnd = new Vector4[MaxSlots];
        private static readonly Vector4[] parameters = new Vector4[MaxSlots];
        private static int count;

        private static readonly int StartId = Shader.PropertyToID("_FoliagePushA");
        private static readonly int EndId = Shader.PropertyToID("_FoliagePushB");
        private static readonly int ParamsId = Shader.PropertyToID("_FoliagePushParams");
        private static readonly int CountId = Shader.PropertyToID("_FoliagePushCount");

        internal static float Now => Application.isPlaying ? Time.time : Time.realtimeSinceStartup;

        /// <summary>
        /// Trail segments each interactor may keep alive at once so that, with one live segment per
        /// interactor, everything fits in <see cref="MaxSlots"/>. Segments cut off for lack of slots
        /// would make plants spring back early.
        /// </summary>
        internal static float TrailBudget
        {
            get
            {
                int n = Mathf.Max(1, interactors.Count);
                return Mathf.Max(1f, (MaxSlots - n) / (float)n);
            }
        }

        /// <summary>Slots filled by the last <see cref="Collect"/>.</summary>
        public static int ActiveCount => count;
        /// <summary>Uploaded segment starts: position xyz and radius w.</summary>
        public static IReadOnlyList<Vector4> SegmentStarts => segmentStart;
        /// <summary>Uploaded segment ends: position xyz and faded strength w.</summary>
        public static IReadOnlyList<Vector4> SegmentEnds => segmentEnd;
        /// <summary>Trail segments still fading (not counting live ones).</summary>
        public static int TrailCount => trail.Count;

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register()
        {
            // Both attributes can fire in the editor, and static state survives with domain reload off.
            RenderPipelineManager.beginCameraRendering -= UploadForCamera;
            RenderPipelineManager.beginCameraRendering += UploadForCamera;
            interactors.Clear();
            trail.Clear();
            count = 0;
        }

        public static void Register(FoliageInteractor interactor)
        {
            if (interactor != null && !interactors.Contains(interactor))
                interactors.Add(interactor);
        }

        public static void Unregister(FoliageInteractor interactor)
        {
            interactors.Remove(interactor);
        }

        /// <summary>Removes every trail segment, for example when a map is reloaded.</summary>
        public static void ClearTrail() => trail.Clear();

        /// <summary>Leaves a finished piece of an interactor's path behind to fade out.</summary>
        internal static void AddTrailSegment(Vector3 start, Vector3 end, float radius, float strength, float reach, float recovery)
        {
            if (recovery <= 0f || strength <= 0f)
                return;
            trail.Add(new TrailSegment
            {
                start = start, end = end, time = Now, radius = radius, strength = strength, reach = reach,
                recovery = recovery
            });
            // Segments beyond what the shader can take are never drawn; drop them now.
            if (trail.Count > MaxSlots * 2)
                trail.RemoveRange(0, trail.Count - MaxSlots * 2);
        }

        /// <summary>
        /// Strength left in a trail segment <paramref name="age"/> seconds old: it holds at first,
        /// then eases back up (smoothstep), so plants neither jump at the start nor at the end.
        /// </summary>
        public static float Fade(float age, float recovery)
        {
            float t = Mathf.Clamp01(age / Mathf.Max(recovery, 1e-4f));
            return 1f - t * t * (3f - 2f * t);
        }

        /// <summary>Fills the upload arrays: live segments first, then the newest trail segments.</summary>
        public static void Collect()
        {
            float now = Now;
            trail.RemoveAll(p => now - p.time >= p.recovery);

            count = 0;
            for (int i = interactors.Count - 1; i >= 0; i--)
            {
                FoliageInteractor it = interactors[i];
                if (it == null)
                {
                    interactors.RemoveAt(i);
                    continue;
                }
                if (count < MaxSlots && it.isActiveAndEnabled && it.Strength > 0f)
                    Write(it.SegmentStart, it.PushPosition, it.Radius, it.Strength, it.VerticalReach);
            }
            // Newest first, so the ones left out when slots run short are the most faded.
            for (int i = trail.Count - 1; i >= 0 && count < MaxSlots; i--)
            {
                TrailSegment p = trail[i];
                Write(p.start, p.end, p.radius, p.strength * Fade(now - p.time, p.recovery), p.reach);
            }
            for (int i = count; i < MaxSlots; i++)
            {
                segmentStart[i] = Vector4.zero;
                segmentEnd[i] = Vector4.zero;
                parameters[i] = Vector4.zero;
            }
        }

        private static void Write(Vector3 start, Vector3 end, float radius, float strength, float reach)
        {
            segmentStart[count] = new Vector4(start.x, start.y, start.z, radius);
            segmentEnd[count] = new Vector4(end.x, end.y, end.z, strength);
            parameters[count] = new Vector4(reach, 0, 0, 0);
            count++;
        }

        private static void UploadForCamera(ScriptableRenderContext context, Camera camera)
        {
            Collect();
            Shader.SetGlobalVectorArray(StartId, segmentStart);
            Shader.SetGlobalVectorArray(EndId, segmentEnd);
            Shader.SetGlobalVectorArray(ParamsId, parameters);
            Shader.SetGlobalFloat(CountId, count);
        }
    }
}
