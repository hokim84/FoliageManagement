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
    /// Up to <see cref="MaxWaves"/> waves are active at once; a new wave replaces the oldest. A scene's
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

        private struct Wave
        {
            public Vector3 origin;
            public float startTime;
            public float strength, radius, speed, decay;

            public float Lifetime => radius / Mathf.Max(speed, 0.01f) + 6f / Mathf.Max(decay, 0.01f);
        }

        private readonly Func<float> clock;
        private readonly Wave[] waves = new Wave[MaxWaves];
        private readonly Vector4[] data = new Vector4[MaxWaves];
        private readonly Vector4[] parameters = new Vector4[MaxWaves];
        private int count;
        private float frequency = DefaultFrequency;

        /// <summary>Waves timed by <paramref name="now"/> (seconds; default: game time in Play, real time in the editor).</summary>
        public FoliageShockwaves(Func<float> now = null) => clock = now ?? FoliageClock.Now;

        /// <summary>Sway frequency in radians per second (about 1 Hz at 6.5).</summary>
        public float Frequency { get => frequency; set => frequency = Mathf.Max(0, value); }
        /// <summary>Waves still moving (expired ones are dropped first).</summary>
        public int Count { get { RemoveExpired(); return count; } }

        /// <summary>Starts a shock wave at <paramref name="origin"/> (world space).</summary>
        public void Trigger(Vector3 origin, float strength = DefaultStrength, float radius = DefaultRadius,
            float speed = DefaultSpeed, float decay = DefaultDecay)
        {
            var wave = new Wave
            {
                origin = origin,
                startTime = clock(),
                strength = strength,
                radius = Mathf.Max(radius, 0.1f),
                speed = Mathf.Max(speed, 0.1f),
                decay = Mathf.Max(decay, 0.01f)
            };
            RemoveExpired();
            if (count == MaxWaves)
            {
                int oldest = 0;
                for (int i = 1; i < count; i++)
                    if (waves[i].startTime < waves[oldest].startTime)
                        oldest = i;
                RemoveAt(oldest);
            }
            waves[count++] = wave;
        }

        /// <summary>Stops every wave.</summary>
        public void Clear() => count = 0;

        /// <summary>Origin of the active wave <paramref name="index"/> (0 .. <see cref="Count"/> − 1), for tools and tests.</summary>
        public Vector3 Origin(int index) => waves[index].origin;

        /// <summary>Sets the shader globals: each wave's origin and age, its settings, the frequency and the count.</summary>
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
            }
            for (int i = count; i < MaxWaves; i++)
            {
                data[i] = Vector4.zero;
                parameters[i] = Vector4.zero;
            }
            Shader.SetGlobalVectorArray(DataId, data);
            Shader.SetGlobalVectorArray(ParamsId, parameters);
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
