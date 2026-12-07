using UnityEngine;

namespace PWTA.Game
{
    /// <summary>One hit as an effect sees it: where, the surface's normal, which way the hitter flew, and whether it glanced off. A value.</summary>
    public readonly struct Impact
    {
        public Impact(Vector3 point, Vector3 normal, Vector3 direction, bool glancing = false)
        {
            Point = point;
            Normal = normal;
            Direction = direction;
            Glancing = glancing;
        }

        public Vector3 Point { get; }
        /// <summary>The hit surface's normal (zero when unknown, e.g. a kick).</summary>
        public Vector3 Normal { get; }
        /// <summary>Which way the hitter flew (zero when unknown).</summary>
        public Vector3 Direction { get; }
        /// <summary>The round bounced off instead of stopping (a ricochet).</summary>
        public bool Glancing { get; }

        /// <summary>The way an effect sprays: out of the surface, else back along the hit, else up.</summary>
        public Vector3 Facing =>
            Normal.sqrMagnitude > 1e-8f ? Normal.normalized : Direction.sqrMagnitude > 1e-8f ? -Direction.normalized : Vector3.up;
    }

    /// <summary>Where impact effects draw (<see cref="EffectManager.Impacts"/>; tests record instead).</summary>
    public interface IImpactView
    {
        /// <summary>Plays a particle effect prefab once at <paramref name="point"/>, its forward along <paramref name="facing"/>.</summary>
        void Burst(ParticleSystem prefab, Vector3 point, Vector3 facing, float scale);
        /// <summary>A sphere flash that swells to <paramref name="size"/> meters, of an HDR colour.</summary>
        void Flash(Vector3 point, float size, Color hdr);
    }

    /// <summary>
    /// What a hit looks like on one surface: particles, a flash, several of them… Each kind is its own class; a new kind (a
    /// decal, a sound) is a new subclass. Chosen by <see cref="ImpactSet.On"/>.
    /// </summary>
    public abstract class ImpactEffect : ScriptableObject
    {
        public abstract void Play(IImpactView view, in Impact impact);
    }
}
