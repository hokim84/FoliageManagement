using System;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// How much terrain grass to draw: detail density (a share of what the map was painted with), the farthest distance
    /// details are drawn, and whether the procedural grass casts shadows. A value; <see cref="GrassQualityControl"/> applies
    /// it. Cost on a 1080p quarter view full of grass (RTX 5070 Ti): High ≈ 4 ms, Medium ≈ 1.1 ms, Low ≈ 0.65 ms.
    /// </summary>
    [Serializable]
    public struct GrassQuality : IEquatable<GrassQuality>
    {
        [SerializeField, Range(0, 1), Tooltip("Share of the painted detail density drawn (all detail layers of the map's terrains).")]
        private float density;
        [SerializeField, Min(0), Tooltip("Meters out to which details are drawn; never farther than the map's own detail distance.")]
        private float distance;
        [SerializeField, Tooltip("The procedural grass casts shadows (about half its cost).")]
        private bool shadows;

        public GrassQuality(float density, float distance, bool shadows)
        {
            this.density = Mathf.Clamp01(density);
            this.distance = Mathf.Max(0, distance);
            this.shadows = shadows;
        }

        /// <summary>Half the density, 50 m, no grass shadows.</summary>
        public static GrassQuality Low => new GrassQuality(0.5f, 50, false);
        /// <summary>Three quarters of the density, 65 m, no grass shadows.</summary>
        public static GrassQuality Medium => new GrassQuality(0.75f, 65, false);
        /// <summary>As painted, 80 m, with shadows.</summary>
        public static GrassQuality High => new GrassQuality(1, 80, true);

        public float Density => Mathf.Clamp01(density);
        public float Distance => Mathf.Max(0, distance);
        public bool Shadows => shadows;

        public GrassQuality WithDensity(float value) => new GrassQuality(value, Distance, Shadows);
        public GrassQuality WithDistance(float value) => new GrassQuality(Density, value, Shadows);
        public GrassQuality WithShadows(bool value) => new GrassQuality(Density, Distance, value);

        public bool Equals(GrassQuality other) => Density == other.Density && Distance == other.Distance && Shadows == other.Shadows;
        public override bool Equals(object obj) => obj is GrassQuality other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Density, Distance, Shadows);
        public override string ToString() => $"density {Density:0.##}, {Distance:0} m, shadows {(Shadows ? "on" : "off")}";
    }
}
