using System;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// The shock waves of the procedural grass ("Planting Day/Procedural Grass"): up to <see cref="MaxWaves"/> at once, so
    /// a wave keeps travelling while the next one starts, and where they overlap their pushes add up (the shader caps the
    /// bend at the material's Max Bend). When all slots are busy a new wave takes the slot of the one that ends soonest,
    /// which has nearly settled by then.
    /// <para>
    /// Sustained fire: a wave with a hold (<see cref="GrassShockSettings.Hold"/>) keeps blades down that long after its front
    /// has passed. Another trigger from the same source with the same settings before the hold runs out does not start a
    /// new wave: it moves the wave to the new spot and holds it longer, so the grass stays down while a gun keeps firing and
    /// springs back once it stops.
    /// </para>
    /// <para>
    /// <see cref="Trigger"/> hands the shaders every wave's center, start time, settings and hold as globals; nothing is
    /// uploaded per frame. Each blade works out from its root's world XZ when a front reaches it (distance / speed after
    /// the start) and leans away from that wave's center, on the same clock the shaders run on (<see cref="FoliageClock"/>:
    /// game time in Play, real time in the editor). A scene's <see cref="FoliageEffects"/> owns one
    /// (<see cref="FoliageEffects.GrassWaves"/>). The globals are cleared whenever Play starts, so an impact from an
    /// earlier run can never go off again.
    /// </para>
    /// </summary>
    public sealed class GrassShockwaves
    {
        /// <summary>Waves the shader takes at once. Same as GRASS_MAX_SHOCKS in ProceduralGrassDeform.hlsl.</summary>
        public const int MaxWaves = 8;
        /// <summary>Blades this close to a center fade that wave's push out (they have no outward direction). Same as the shader.</summary>
        public const float CenterFade = 0.35f;

        /// <summary>Duration (seconds) of the transient over-bend pulse on each carried-on sustained shot.</summary>
        public const float PulseDuration = 0.14f;
        /// <summary>Peak additional lean ratio added by a sustained-fire pulse.</summary>
        public const float PulseStrength = 0.28f;

        public static readonly int CountId = Shader.PropertyToID("_GrassWaveCount");
        public static readonly int CentersId = Shader.PropertyToID("_GrassWaveCenters");
        public static readonly int ParamsId = Shader.PropertyToID("_GrassWaveParams");
        public static readonly int HoldsId = Shader.PropertyToID("_GrassWaveHolds");
        public static readonly int PulsesId = Shader.PropertyToID("_GrassWavePulses");

        /// <summary>Sentinel cos(halfAngle) uploaded when a wave is a full 360° circle.</summary>
        public const float FullCircleCos = -2f;

        private struct Wave
        {
            public Vector3 center;
            public float startTime, holdUntil, lastPulseTime;
            public Vector2 direction;
            public float cosHalfAngle;
            public GrassShockSettings settings;
            public object source;

            /// <summary>Seconds blades stay down after the front (0 without a hold).</summary>
            public float Held => settings.Hold > 0 ? holdUntil - startTime : 0;

            public float End(GrassShockResponse response) =>
                startTime + settings.MaxRadius / settings.Speed + settings.PassTime + Held + response.SettleTime;
        }

        private readonly Func<float> clock;
        private readonly Wave[] waves = new Wave[MaxWaves];
        private readonly Vector4[] centers = new Vector4[MaxWaves];
        private readonly Vector4[] parameters = new Vector4[MaxWaves];
        private readonly Vector4[] holds = new Vector4[MaxWaves];
        private readonly Vector4[] pulses = new Vector4[MaxWaves];
        private int count;

        /// <summary>Waves timed by <paramref name="now"/> (seconds; default: the shaders' clock, <see cref="FoliageClock"/>).</summary>
        public GrassShockwaves(Func<float> now = null) => clock = now ?? FoliageClock.Now;

        /// <summary>
        /// How the grass material responds (only used to tell when a wave has settled; the shader reads the material).
        /// Set it to <see cref="GrassShockResponse.From"/> the material if its recovery is much slower than the default.
        /// </summary>
        public GrassShockResponse Response { get; set; } = GrassShockResponse.Default;

        /// <summary>Waves some blade still moves with (settled ones are dropped first).</summary>
        public int Count
        {
            get
            {
                RemoveSettled(clock());
                return count;
            }
        }

        /// <summary>Some wave is still moving.</summary>
        public bool IsMoving => Count > 0;

        /// <summary>
        /// Starts a wave at <paramref name="position"/> (world) with <paramref name="shock"/> (the defaults when omitted) and
        /// sets the shader globals. When <see cref="GrassShockSettings.IsSector"/> is true and <paramref name="direction"/> has
        /// a non-zero XZ component, the wave pushes only blades inside that forward fan/sector. With a hold, a trigger from the
        /// same <paramref name="source"/> (compared by reference; null never matches) with the same settings within the hold
        /// carries that wave on instead (updating center, direction, and hold).
        /// </summary>
        public void Trigger(Vector3 position, GrassShockSettings? shock = null, object source = null, Vector3? direction = null)
        {
            GrassShockSettings settings = shock ?? GrassShockSettings.Default;
            if (settings.Strength <= 0)
                return;
            ResolveSector(settings, direction, out Vector2 dirXZ, out float cosHalf);
            float now = clock();
            RemoveSettled(now);
            if (settings.Hold > 0 && source != null)
                for (int i = 0; i < count; i++)
                {
                    // Still holding: no blade has started back yet, so a longer hold cannot snap one down again.
                    if (!ReferenceEquals(waves[i].source, source) || !waves[i].settings.SameAs(settings) || now > waves[i].holdUntil)
                        continue;
                    waves[i].center = position;
                    waves[i].direction = dirXZ;
                    waves[i].cosHalfAngle = cosHalf;
                    waves[i].holdUntil = now + settings.Hold;
                    waves[i].lastPulseTime = now;
                    Upload();
                    return;
                }
            if (count == MaxWaves)
            {
                int soonest = 0;
                for (int i = 1; i < count; i++)
                    if (waves[i].End(Response) < waves[soonest].End(Response))
                        soonest = i;
                RemoveAt(soonest);
            }
            waves[count++] = new Wave
            {
                center = position, startTime = now, holdUntil = now + settings.Hold, lastPulseTime = -1f,
                direction = dirXZ, cosHalfAngle = cosHalf, settings = settings, source = source,
            };
            Upload();
        }

        private static void ResolveSector(GrassShockSettings settings, Vector3? direction, out Vector2 dirXZ, out float cosHalf)
        {
            if (settings.IsSector && direction.HasValue)
            {
                var flat = new Vector2(direction.Value.x, direction.Value.z);
                float len = flat.magnitude;
                if (len > 1e-5f)
                {
                    dirXZ = flat / len;
                    cosHalf = Mathf.Cos(settings.Angle * 0.5f * Mathf.Deg2Rad);
                    return;
                }
            }
            dirXZ = Vector2.zero;
            cosHalf = FullCircleCos;
        }

        /// <summary>Stops every wave at once.</summary>
        public void Clear()
        {
            count = 0;
            UploadNone();
        }

        /// <summary>Center of wave <paramref name="index"/> (0 .. <see cref="Count"/> − 1, oldest first until slots are reused).</summary>
        public Vector3 Center(int index) => waves[index].center;
        public float StartTime(int index) => waves[index].startTime;
        public GrassShockSettings Settings(int index) => waves[index].settings;
        /// <summary>Seconds wave <paramref name="index"/> holds blades down after its front (0: no hold).</summary>
        public float Held(int index) => waves[index].Held;
        /// <summary>Unit XZ forward direction of sector wave <paramref name="index"/> (zero for circular waves).</summary>
        public Vector2 Direction(int index) => waves[index].direction;

        /// <summary>Seconds from the impact until the farthest blade has settled, for a wave without a carried-on hold.</summary>
        public static float Duration(GrassShockSettings shock, GrassShockResponse response) =>
            shock.MaxRadius / shock.Speed + shock.PassTime + shock.Hold + response.SettleTime;

        /// <summary>When the front of wave <paramref name="index"/> reaches a blade rooted at <paramref name="root"/>.</summary>
        public float ArrivalTime(int index, Vector3 root) => waves[index].startTime + DistanceXZ(waves[index].center, root) / waves[index].settings.Speed;

        /// <summary>
        /// The push of wave <paramref name="index"/> on a blade rooted at <paramref name="root"/> at <paramref name="time"/>
        /// (the waves' clock), as the shader works it out: 0 before the front arrives and outside the max radius, up to the
        /// wave's strength while the front passes (and its hold lasts), negative while it rebounds. Multiply by the
        /// material's shock lean (<see cref="GrassShockResponse.Bend"/>) for radians.
        /// </summary>
        public float Push(int index, Vector3 root, float time, GrassShockResponse? response = null)
        {
            Wave w = waves[index];
            GrassShockResponse r = response ?? Response;
            var offset = new Vector2(root.x - w.center.x, root.z - w.center.z);
            float dist = offset.magnitude;
            if (w.settings.Strength <= 0 || dist >= w.settings.MaxRadius)
                return 0;
            float sectorFade = 1f;
            if (w.cosHalfAngle > -1f)
            {
                if (dist <= 1e-5f)
                    return 0;
                float alignment = Vector2.Dot(offset / dist, w.direction);
                if (alignment <= w.cosHalfAngle)
                    return 0;
                float edgeSoft = Mathf.Max(0.08f, (1f - w.cosHalfAngle) * 0.25f);
                sectorFade = Smoothstep(w.cosHalfAngle, Mathf.Min(1f, w.cosHalfAngle + edgeSoft), alignment);
            }
            float tau = time - w.startTime - dist / w.settings.Speed;
            float lean = Lean(tau, w.settings.PassTime, r.Rebound, r.RecoveryHz, w.Held);
            if (w.Held > 0f && w.lastPulseTime >= 0f && tau > 0f && tau < w.settings.PassTime + w.Held)
                lean = ApplySustainedRipple(lean, tau, time - w.lastPulseTime);
            float falloff = 1 - Smoothstep(w.settings.MaxRadius * Mathf.Min(r.FadeStart, 0.99f), w.settings.MaxRadius, dist);
            return w.settings.Strength * lean * falloff * Smoothstep(0, CenterFade, dist) * sectorFade;
        }

        /// <summary>
        /// Traveling ripple train applied while a sustained-fire wave is actively receiving shots:
        /// pumps between 0.78 and 1.26 along <paramref name="tau"/> across the full radius, fading out once firing stops.
        /// Mirrored by GrassShockBend in ProceduralGrassDeform.hlsl.
        /// </summary>
        public static float ApplySustainedRipple(float baseLean, float tau, float timeSinceLastPulse)
        {
            float active = 1f - Smoothstep(0.06f, 0.15f, timeSinceLastPulse);
            float wave = 0.5f + 0.5f * Mathf.Sin(tau * 34f);
            float ripple = wave * wave;
            return Mathf.Lerp(baseLean, 0.78f + ripple * 0.48f, active);
        }

        /// <summary>
        /// The bend of all waves on a blade rooted at <paramref name="root"/>: the sum of each wave's push away from its
        /// center, on the ground plane (x, z), radians at the tip, before the material's Max Bend caps it.
        /// </summary>
        public Vector2 Bend(Vector3 root, float time, GrassShockResponse? response = null)
        {
            GrassShockResponse r = response ?? Response;
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < count; i++)
            {
                var offset = new Vector2(root.x - waves[i].center.x, root.z - waves[i].center.z);
                float dist = offset.magnitude;
                if (dist > 1e-5f)
                    sum += offset / dist * (Push(i, root, time, r) * r.Bend);
            }
            return sum;
        }

        /// <summary>
        /// How far a blade leans <paramref name="tau"/> seconds after a front reached it (0 upright, 1 down, negative on the
        /// rebound), for a front that takes <paramref name="passTime"/> seconds to pass and holds it <paramref name="held"/>
        /// seconds more: down fast, held, then a damped spring whose first swing back reaches <paramref name="rebound"/>.
        /// GrassShockResponse in ProceduralGrassDeform.hlsl does the same.
        /// </summary>
        public static float Lean(float tau, float passTime, float rebound, float recoveryHz, float held = 0)
        {
            if (tau <= 0)
                return 0;
            float attack = Mathf.Clamp(passTime * 0.35f, 0.03f, 0.12f);
            float down = passTime + Mathf.Max(0, held);
            if (tau < down)
                return Smoothstep(0, attack, tau);
            float pressed = Smoothstep(0, attack, down);
            float r = Mathf.Clamp(rebound, 0.001f, 0.9f), lr = Mathf.Log(r);
            float zeta = -lr / Mathf.Sqrt(Mathf.PI * Mathf.PI + lr * lr);
            float omega = 2 * Mathf.PI * Mathf.Max(recoveryHz, 0.05f);
            float omegaD = omega * Mathf.Sqrt(1 - zeta * zeta);
            float y = tau - down;
            float settle = 5f / (zeta * omega);
            if (y >= settle)
                return 0;
            float spring = Mathf.Exp(-zeta * omega * y) * (Mathf.Cos(omegaD * y) + zeta * omega / omegaD * Mathf.Sin(omegaD * y));
            return pressed * spring * (1 - Smoothstep(settle * 0.6f, settle, y));
        }

        /// <summary>Tells the shaders there are no waves.</summary>
        public static void UploadNone() => Shader.SetGlobalFloat(CountId, 0);

        // Shader globals outlive Play in the editor, and Play restarts its clock: clear them before the first scene loads.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearWhenPlayStarts() => UploadNone();

        private void Upload()
        {
            for (int i = 0; i < MaxWaves; i++)
            {
                if (i >= count)
                {
                    centers[i] = parameters[i] = holds[i] = pulses[i] = Vector4.zero;
                    continue;
                }
                Wave w = waves[i];
                centers[i] = new Vector4(w.center.x, w.center.y, w.center.z, w.startTime);
                parameters[i] = new Vector4(w.settings.Strength, w.settings.Speed, w.settings.Width, w.settings.MaxRadius);
                holds[i] = new Vector4(w.Held, w.direction.x, w.direction.y, w.cosHalfAngle);
                pulses[i] = new Vector4(w.lastPulseTime, 0, 0, 0);
            }
            Shader.SetGlobalVectorArray(CentersId, centers);
            Shader.SetGlobalVectorArray(ParamsId, parameters);
            Shader.SetGlobalVectorArray(HoldsId, holds);
            Shader.SetGlobalVectorArray(PulsesId, pulses);
            Shader.SetGlobalFloat(CountId, count);
        }

        private void RemoveAt(int index) => waves[index] = waves[--count];

        // A settled wave pushes nothing in the shader either, so dropping it needs no upload.
        private void RemoveSettled(float now)
        {
            for (int i = count - 1; i >= 0; i--)
                if (now > waves[i].End(Response))
                    RemoveAt(i);
        }

        private static float DistanceXZ(Vector3 a, Vector3 b) => new Vector2(b.x - a.x, b.z - a.z).magnitude;

        private static float Smoothstep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3 - 2 * t);
        }
    }
}
