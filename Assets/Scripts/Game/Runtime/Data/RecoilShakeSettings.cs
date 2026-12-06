using System;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// How hard a gun's shots shake the camera of a player nearby (<see cref="RecoilShakeListener"/>): the shake each
    /// shot adds at the gun, how far away it is still felt (fading with distance), and how far the camera is knocked back
    /// against the shot. Values on each <see cref="GunDefinition"/>; the camera's own limits are in <see cref="CameraShakeTuning"/>.
    /// </summary>
    [Serializable]
    public struct RecoilShakeSettings
    {
        [SerializeField, Range(0, 1), Tooltip("Shake each shot adds for a player standing at the gun (the shooter itself). It builds "
            + "up over fast fire and wears off by itself. 0 turns it off.")]
        private float trauma;
        [SerializeField, Min(0.1f), Tooltip("Meters from the muzzle where the shake has faded to nothing (it falls off with the "
            + "square of the remaining share).")]
        private float range;
        [SerializeField, Min(0), Tooltip("Meters the camera is knocked back against the shot, at the gun; it springs back.")]
        private float kick;

        /// <summary>A rifle's: 0.22 per shot, felt to 6 m, a 5 cm knock.</summary>
        public static RecoilShakeSettings Default => new RecoilShakeSettings(0.22f, 6, 0.05f);

        public RecoilShakeSettings(float trauma, float range, float kick)
        {
            this.trauma = Mathf.Clamp01(trauma);
            this.range = Mathf.Max(0.1f, range);
            this.kick = Mathf.Max(0, kick);
        }

        public float Trauma => Mathf.Clamp01(trauma);
        public float Range => Mathf.Max(0.1f, range);
        public float Kick => Mathf.Max(0, kick);

        /// <summary>The share (0..1) of the shake felt <paramref name="distance"/> meters from the muzzle.</summary>
        public float Falloff(float distance)
        {
            float left = Mathf.Clamp01(1 - distance / Range);
            return left * left;
        }

        public RecoilShakeSettings WithTrauma(float value) => new RecoilShakeSettings(value, Range, Kick);
    }
}
