using System;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Radial shock waves that bend vegetation. The wave front travels outward from its origin at its speed; a plant
    /// starts to sway when the front reaches it, leans away from the blast, then rebounds and settles (damped
    /// oscillation). The bending itself is done by the wind code in BotD_Wind_ShaderGraph.cginc, so every material that
    /// uses a BotD wind mode reacts, trees, bushes, ferns and grass alike, and no WindControl object is needed.
    /// <para>
    /// Sustained fire: a wave triggered with a hold time keeps each plant at its first lean (away from the blast) for that
    /// long instead of letting it swing back. Another trigger with the same settings before the hold ends does not start a
    /// new wave: it moves the wave to the new origin and extends the hold, so the plants stay down while the gun keeps
    /// firing and spring back (one damped rebound) once it stops.
    /// </para>
    /// <para>
    /// Up to <see cref="MaxWaves"/> waves are active at once; a new wave replaces the one that would end soonest. A scene's
    /// <see cref="FoliageEffects"/> owns one and uploads it to the shaders before each camera renders.
    /// </para>
    /// </summary>
    public sealed class FoliageShockwaves
    {
        public const int MaxWaves = 4;

        // Sway amplitude at the blast. The shader treats about 1 as a strong sway.
        public const float DefaultStrength = 1.5f;
        public const float DefaultRadius = 40f;     // meters; the wave fades out towards this distance
        public const float DefaultSpeed = 45f;      // meters per second
        public const float DefaultDecay = 1.4f;     // 1/s; higher settles faster
        public const float DefaultFrequency = 6.5f; // radians per second (about 1 Hz)

        private static readonly int DataId = Shader.PropertyToID("_ShockwaveData");
        private static readonly int ParamsId = Shader.PropertyToID("_ShockwaveParams");
        private static readonly int FrequencyId = Shader.PropertyToID("_ShockwaveFrequency");
        private static readonly int CountId = Shader.PropertyToID("_ShockwaveCount");
        private static readonly int HoldId = Shader.PropertyToID("_ShockwaveHold");

        private struct Wave
        {
            public Vector3 origin;
            public float startTime;
            public float strength, radius, speed, decay;
            // The hold setting (0: none) and when the last trigger's hold runs out.
            public float hold, holdUntil;

            /// <summary>Seconds each plant stays at its first lean (0 without a hold).</summary>
            public float Held => hold > 0 ? holdUntil - startTime : 0;
            public float Lifetime => radius / Mathf.Max(speed, 0.01f) + 6f / Mathf.Max(decay, 0.01f) + Held;
            public float End => startTime + Lifetime;

            public bool SameKind(in Wave other) => strength == other.strength && radius == other.radius && speed == other.speed &&
                decay == other.decay && hold == other.hold;
        }

        private readonly Func<float> clock;
        private readonly Wave[] waves = new Wave[MaxWaves];
        private readonly Vector4[] data = new Vector4[MaxWaves];
        private readonly Vector4[] parameters = new Vector4[MaxWaves];
        private readonly Vector4[] holds = new Vector4[MaxWaves];
        private int count;
        private float frequency = DefaultFrequency;

        /// <summary>Waves timed by <paramref name="now"/> (seconds; default: game time in Play, real time in the editor).</summary>
        public FoliageShockwaves(Func<float> now = null) => clock = now ?? FoliageClock.Now;

        /// <summary>Sway frequency in radians per second (about 1 Hz at 6.5).</summary>
        public float Frequency { get => frequency; set => frequency = Mathf.Max(0, value); }
        /// <summary>Waves still moving (expired ones are dropped first).</summary>
        public int Count { get { RemoveExpired(); return count; } }

        /// <summary>
        /// Starts a shock wave at <paramref name="origin"/> (world space). With a <paramref name="hold"/> (seconds) plants stay
        /// at their first lean that long; a trigger of the same kind within the hold carries the wave on instead of starting
        /// another (see the class notes).
        /// </summary>
        public void Trigger(Vector3 origin, float strength = DefaultStrength, float radius = DefaultRadius,
            float speed = DefaultSpeed, float decay = DefaultDecay, float hold = 0)
        {
            float now = clock();
            var wave = new Wave
            {
                origin = origin,
                startTime = now,
                strength = strength,
                radius = Mathf.Max(radius, 0.1f),
                speed = Mathf.Max(speed, 0.1f),
                decay = Mathf.Max(decay, 0.01f),
                hold = Mathf.Max(hold, 0),
                holdUntil = now + Mathf.Max(hold, 0)
            };
            RemoveExpired();
            if (wave.hold > 0)
                for (int i = 0; i < count; i++)
                {
                    // Still holding: no plant has started back yet, so a longer hold cannot snap one down again.
                    if (!waves[i].SameKind(wave) || now > waves[i].holdUntil)
                        continue;
                    waves[i].origin = origin;
                    waves[i].holdUntil = wave.holdUntil;
                    return;
                }
            if (count == MaxWaves)
            {
                int soonest = 0;
                for (int i = 1; i < count; i++)
                    if (waves[i].End < waves[soonest].End)
                        soonest = i;
                RemoveAt(soonest);
            }
            waves[count++] = wave;
        }

        /// <summary>Seconds the active wave <paramref name="index"/> holds each plant at its first lean (0: no hold).</summary>
        public float Held(int index) => waves[index].Held;

        /// <summary>
        /// The time a plant's sway is at, <paramref name="t"/> seconds after the front reached it, for a wave that holds it
        /// <paramref name="hold"/> seconds at its first lean, which it reaches at <paramref name="peak"/> (a quarter period).
        /// The same mapping as GetShockwave in BotD_Wind_ShaderGraph.cginc.
        /// </summary>
        public static float PlantTime(float t, float peak, float hold) =>
            hold <= 0 || t < peak ? t : Mathf.Max(peak, t - hold);

        /// <summary>Stops every wave.</summary>
        public void Clear() => count = 0;

        /// <summary>Origin of the active wave <paramref name="index"/> (0 .. <see cref="Count"/> − 1), for tools and tests.</summary>
        public Vector3 Origin(int index) => waves[index].origin;

        /// <summary>Sets the shader globals: each wave's origin and age, its settings and hold, the frequency and the count.</summary>
        public void Upload()
        {
            RemoveExpired();
            float now = clock();
            for (int i = 0; i < count; i++)
            {
                Wave w = waves[i];
                // The age travels to the GPU instead of a start time, so the shader needs no clock.
                data[i] = new Vector4(w.origin.x, w.origin.y, w.origin.z, now - w.startTime);
                parameters[i] = new Vector4(w.strength, w.radius, w.speed, w.decay);
                holds[i] = new Vector4(w.Held, 0, 0, 0);
            }
            for (int i = count; i < MaxWaves; i++)
            {
                data[i] = Vector4.zero;
                parameters[i] = Vector4.zero;
                holds[i] = Vector4.zero;
            }
            Shader.SetGlobalVectorArray(DataId, data);
            Shader.SetGlobalVectorArray(ParamsId, parameters);
            Shader.SetGlobalVectorArray(HoldId, holds);
            Shader.SetGlobalFloat(FrequencyId, frequency);
            Shader.SetGlobalFloat(CountId, count);
        }

        /// <summary>Tells the shaders there are no waves (a scene's effects went away).</summary>
        public static void UploadNone() => Shader.SetGlobalFloat(CountId, 0);

        private void RemoveAt(int index) => waves[index] = waves[--count];

        private void RemoveExpired()
        {
            float now = clock();
            for (int i = count - 1; i >= 0; i--)
                if (now - waves[i].startTime > waves[i].Lifetime)
                    RemoveAt(i);
        }
    }

    /// <summary>The time foliage effects run on: game time in Play, real time in the editor.</summary>
    public static class FoliageClock
    {
        public static float Now() => Application.isPlaying ? Time.time : Time.realtimeSinceStartup;
    }
}
