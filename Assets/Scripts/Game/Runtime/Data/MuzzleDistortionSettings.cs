using System;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The air a shot blasts out of the muzzle, seen as a torn shell of bent light (<see cref="MuzzleDistortion"/>): how far
    /// it bends the picture behind it, how wide the shell bursts, how briefly it lives, how thick and how ragged it is.
    /// Values on each <see cref="GunDefinition"/>.
    /// </summary>
    [Serializable]
    public struct MuzzleDistortionSettings
    {
        [SerializeField, Min(0), Tooltip("Meters the picture behind the blast is pushed outwards at its strongest (0.1 is about 9 px "
            + "at 1080p from the game camera). 0 turns it off.")]
        private float strength;
        [SerializeField, Min(0.05f), Tooltip("Meters: the blast's radius when it has burst out (it reaches further forward along the shot).")]
        private float radius;
        [SerializeField, Min(0.02f), Tooltip("Seconds from the shot until it is gone: it is at full strength within the first eighth.")]
        private float seconds;
        [SerializeField, Range(0.05f, 1), Tooltip("Thickness of the shell, as a share of its radius.")]
        private float width;
        [SerializeField, Tooltip("Meters from the muzzle tip along the shot where the blast is centred.")]
        private float forward;
        [SerializeField, Range(0, 1), Tooltip("0: a clean round ring. 1: torn, lopsided and broken into lobes. Every shot tears differently.")]
        private float ragged;

        /// <summary>A rifle's: 10 cm, bursting to 0.8 m and gone in 0.11 s, ragged 0.75, 10 cm ahead of the muzzle.</summary>
        public static MuzzleDistortionSettings Default => new MuzzleDistortionSettings(0.1f, 0.8f, 0.11f, 0.3f, 0.1f, 0.75f);

        public MuzzleDistortionSettings(float strength, float radius, float seconds, float width = 0.3f, float forward = 0.1f,
            float ragged = 0.75f)
        {
            this.strength = Mathf.Max(0, strength);
            this.radius = Mathf.Max(0.05f, radius);
            this.seconds = Mathf.Max(0.02f, seconds);
            this.width = Mathf.Clamp(width, 0.05f, 1);
            this.forward = forward;
            this.ragged = Mathf.Clamp01(ragged);
        }

        /// <summary>Meters the picture is pushed at the ring's strongest; 0: none.</summary>
        public float Strength => strength;
        public float Radius => Mathf.Max(0.05f, radius);
        public float Seconds => Mathf.Max(0.02f, seconds);
        public float Width => Mathf.Clamp(width, 0.05f, 1);
        public float Forward => forward;
        public float Ragged => Mathf.Clamp01(ragged);

        /// <summary>Where the ring of a shot from <paramref name="muzzle"/> along <paramref name="direction"/> is centred.</summary>
        public Vector3 Origin(Vector3 muzzle, Vector3 direction) =>
            muzzle + (direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector3.zero) * forward;

        public MuzzleDistortionSettings WithStrength(float value) => new MuzzleDistortionSettings(value, Radius, Seconds, Width, Forward, Ragged);
    }
}
