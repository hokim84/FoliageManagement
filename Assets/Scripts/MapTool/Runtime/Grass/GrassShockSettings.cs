using System;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// One shock wave through the procedural grass: how hard it pushes, how fast its front travels, how wide the pushed
    /// ring is, how far it reaches, and how long blades stay down after the front (sustained fire). Values, not an asset:
    /// pass them with each <see cref="GrassShockwaves.Trigger"/>.
    /// </summary>
    [Serializable]
    public struct GrassShockSettings
    {
        [SerializeField, Min(0), Tooltip("How far the blades lie down: 1 leans them the material's full shock lean.")]
        private float strength;
        [SerializeField, Min(0.1f), Tooltip("Meters per second the wave front travels out from the impact.")]
        private float speed;
        [SerializeField, Min(0.05f), Tooltip("Meters of grass the front holds down at once; a blade stays down while it passes (width / speed seconds).")]
        private float width;
        [SerializeField, Min(0.1f), Tooltip("Meters from the impact where the wave has faded out completely.")]
        private float maxRadius;
        [SerializeField, Min(0), Tooltip("Seconds blades stay down after the front has passed. A trigger from the same source with the "
            + "same settings within that time carries the wave on (moved to the new spot, held longer) instead of starting another: "
            + "set it longer than the time between shots and the grass stays down while a gun keeps firing. 0: no hold.")]
        private float hold;
        [SerializeField, Range(0, 360), Tooltip("Total spread angle in degrees for a fan/sector wave. 0 or 360: full 360° circle.")]
        private float angle;

        /// <summary>Strength 1, 16 m/s, 1.5 m wide, out to 12 m.</summary>
        public static GrassShockSettings Default => new GrassShockSettings(1, 16, 1.5f, 12);

        public GrassShockSettings(float strength, float speed, float width, float maxRadius, float hold = 0, float angle = 0)
        {
            this.strength = Mathf.Max(0, strength);
            this.speed = Mathf.Max(0.1f, speed);
            this.width = Mathf.Max(0.05f, width);
            this.maxRadius = Mathf.Max(0.1f, maxRadius);
            this.hold = Mathf.Max(0, hold);
            this.angle = Mathf.Clamp(angle, 0, 360);
        }

        public float Strength => strength;
        /// <summary>Meters per second (never below 0.1, so an unset value cannot freeze the wave).</summary>
        public float Speed => Mathf.Max(0.1f, speed);
        /// <summary>Meters.</summary>
        public float Width => Mathf.Max(0.05f, width);
        /// <summary>Meters.</summary>
        public float MaxRadius => Mathf.Max(0.1f, maxRadius);
        /// <summary>Seconds blades stay down after the front has passed (0: none).</summary>
        public float Hold => Mathf.Max(0, hold);
        /// <summary>Total spread angle in degrees (0 or 360 = full circle; 0 &lt; angle &lt; 360 = fan/sector).</summary>
        public float Angle => Mathf.Clamp(angle, 0, 360);
        /// <summary>True when this shock is a directional fan/sector rather than a full circle.</summary>
        public bool IsSector => Angle > 0f && Angle < 360f;
        /// <summary>Seconds a blade stays pushed while the front passes it.</summary>
        public float PassTime => Width / Speed;

        public GrassShockSettings WithStrength(float value) => new GrassShockSettings(value, Speed, Width, MaxRadius, Hold, Angle);
        public GrassShockSettings WithHold(float seconds) => new GrassShockSettings(Strength, Speed, Width, MaxRadius, seconds, Angle);
        public GrassShockSettings WithAngle(float degrees) => new GrassShockSettings(Strength, Speed, Width, MaxRadius, Hold, degrees);

        public bool SameAs(GrassShockSettings other) => Strength == other.Strength && Speed == other.Speed && Width == other.Width
            && MaxRadius == other.MaxRadius && Hold == other.Hold && Angle == other.Angle;

        public override string ToString() =>
            $"strength {Strength}, {Speed} m/s, {Width} m wide, radius {MaxRadius} m"
            + (Hold > 0 ? $", hold {Hold} s" : "")
            + (IsSector ? $", sector {Angle:0.#}°" : "");
    }

    /// <summary>
    /// How a blade responds once a front has reached it: the lean at strength 1, the rebound after the front passes, how
    /// quickly it settles, and where the fade towards the max radius starts. These are the material's shock settings
    /// (<c>_ShockBend</c>, <c>_ShockRebound</c>, <c>_ShockRecoveryHz</c>, <c>_ShockFadeStart</c>); C# reads them only to
    /// predict the shader (tools, tests).
    /// </summary>
    public readonly struct GrassShockResponse
    {
        public readonly float Bend, Rebound, RecoveryHz, FadeStart;

        public GrassShockResponse(float bend, float rebound, float recoveryHz, float fadeStart)
        {
            Bend = bend;
            Rebound = rebound;
            RecoveryHz = recoveryHz;
            FadeStart = fadeStart;
        }

        /// <summary>The shader's defaults.</summary>
        public static GrassShockResponse Default => new GrassShockResponse(1.1f, 0.2f, 1.4f, 0.6f);

        /// <summary>The response a procedural grass material is set to (the defaults where it lacks a property).</summary>
        public static GrassShockResponse From(Material material)
        {
            GrassShockResponse d = Default;
            if (material == null)
                return d;
            float Get(string name, float fallback) => material.HasProperty(name) ? material.GetFloat(name) : fallback;
            return new GrassShockResponse(Get("_ShockBend", d.Bend), Get("_ShockRebound", d.Rebound),
                Get("_ShockRecoveryHz", d.RecoveryHz), Get("_ShockFadeStart", d.FadeStart));
        }

        /// <summary>Seconds after the front passes until a blade has settled (the shader cuts the spring off there).</summary>
        public float SettleTime
        {
            get
            {
                float r = Mathf.Clamp(Rebound, 0.001f, 0.9f), lr = Mathf.Log(r);
                float zeta = -lr / Mathf.Sqrt(Mathf.PI * Mathf.PI + lr * lr);
                return 5f / (zeta * 2 * Mathf.PI * Mathf.Max(RecoveryHz, 0.05f));
            }
        }
    }
}
