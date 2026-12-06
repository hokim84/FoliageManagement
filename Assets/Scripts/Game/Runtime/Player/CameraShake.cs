using System;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Something whose view shakes (the game camera): shots tell it how much (<see cref="RecoilShakeListener"/>).</summary>
    public interface ICameraShake
    {
        /// <summary>Adds <paramref name="trauma"/> (0..1) of shake and knocks the view by <paramref name="kick"/> (world meters).</summary>
        void Shake(float trauma, Vector3 kick);
    }

    /// <summary>The camera's limits for shaking. Set on the <see cref="GameCamera"/>.</summary>
    [Serializable]
    public struct CameraShakeTuning
    {
        [SerializeField, Min(0), Tooltip("Most degrees the view turns at full shake (up/down and sideways together).")]
        private float maxAngle;
        [SerializeField, Min(0), Tooltip("Degrees the view rolls at full shake.")]
        private float maxRoll;
        [SerializeField, Min(0), Tooltip("Meters the camera moves at full shake.")]
        private float maxOffset;
        [SerializeField, Min(0.1f), Tooltip("How fast it jitters (noise steps per second).")]
        private float frequency;
        [SerializeField, Min(0.01f), Tooltip("Shake that wears off per second (1: full shake is gone in a second).")]
        private float recovery;
        [SerializeField, Range(1, 3), Tooltip("Shake shown = trauma ^ this: higher keeps small shakes small and big ones big.")]
        private float power;
        [SerializeField, Min(0.1f), Tooltip("How fast the knock-back springs back (1/s).")]
        private float kickRecovery;

        /// <summary>1° turn, 1° roll, 12 cm, 22 Hz, wears off at 1.4/s, power 1.5, knock springs back at 16/s.</summary>
        public static CameraShakeTuning Default => new CameraShakeTuning(1, 1, 0.12f, 22, 1.4f, 1.5f, 16);

        public CameraShakeTuning(float maxAngle, float maxRoll, float maxOffset, float frequency, float recovery, float power, float kickRecovery)
        {
            this.maxAngle = maxAngle;
            this.maxRoll = maxRoll;
            this.maxOffset = maxOffset;
            this.frequency = frequency;
            this.recovery = recovery;
            this.power = power;
            this.kickRecovery = kickRecovery;
        }

        public float MaxAngle => maxAngle;
        public float MaxRoll => maxRoll;
        public float MaxOffset => maxOffset;
        public float Frequency => Mathf.Max(0.1f, frequency);
        public float Recovery => Mathf.Max(0.01f, recovery);
        public float Power => Mathf.Clamp(power, 1, 3);
        public float KickRecovery => Mathf.Max(0.1f, kickRecovery);
    }

    /// <summary>
    /// A view's shake: trauma that shots add (capped at 1) and that wears off by itself, shown as smooth noise in the view's
    /// turn, roll and position (trauma ^ power, so light shakes stay light), plus a knock-back that springs back.
    /// Plain C#: <see cref="Tick"/> it and read <see cref="Angles"/> and <see cref="Offset"/>.
    /// </summary>
    public sealed class CameraShake
    {
        private readonly float seed;
        private float time;
        private Vector3 kick;

        public CameraShake(CameraShakeTuning tuning, int seed = 0)
        {
            Tuning = tuning;
            this.seed = (seed & 1023) * 7.31f + 3.7f;
        }

        public CameraShakeTuning Tuning { get; }
        /// <summary>0..1: how shaken it is now.</summary>
        public float Trauma { get; private set; }
        /// <summary>How much of the full shake shows now (trauma ^ power).</summary>
        public float Amount => Mathf.Pow(Trauma, Tuning.Power);
        /// <summary>The view's turn now: pitch (x), yaw (y), roll (z), degrees.</summary>
        public Vector3 Angles { get; private set; }
        /// <summary>The camera's move now (world meters): jitter plus knock-back.</summary>
        public Vector3 Offset { get; private set; }
        /// <summary>The knock-back part of <see cref="Offset"/>.</summary>
        public Vector3 Kick => kick;

        public void Add(float trauma, Vector3 knock)
        {
            Trauma = Mathf.Clamp01(Trauma + Mathf.Max(0, trauma));
            kick += knock;
        }

        /// <summary>Wears it off by <paramref name="dt"/> seconds and works out the view's turn and move, given its <paramref name="rotation"/>.</summary>
        public void Tick(float dt, Quaternion rotation)
        {
            time += dt;
            Trauma = Mathf.Max(0, Trauma - Tuning.Recovery * dt);
            kick *= Mathf.Exp(-Tuning.KickRecovery * dt);
            if (kick.sqrMagnitude < 1e-8f)
                kick = Vector3.zero;
            float amount = Amount;
            float t = time * Tuning.Frequency;
            // Up/down and sideways together never pass the most turn (not √2 times it on a diagonal).
            Vector2 turn = Vector2.ClampMagnitude(new Vector2(Noise(0, t), Noise(1, t)), 1) * (Tuning.MaxAngle * amount);
            Angles = new Vector3(turn.x, turn.y, Tuning.MaxRoll * amount * Noise(2, t));
            Vector3 jitter = rotation * new Vector3(Noise(3, t), Noise(4, t), 0) * (Tuning.MaxOffset * amount);
            Offset = jitter + kick;
        }

        // Smooth noise in -1..1, a separate stream per channel.
        private float Noise(int channel, float t) => Mathf.PerlinNoise(seed + channel * 31.7f, t) * 2 - 1;
    }
}
