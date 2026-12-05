using System;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>How much the player's aim wanders and kicks (the Player's inspector). Fractions of the screen height.</summary>
    [Serializable]
    public sealed class AimSwaySettings
    {
        [SerializeField, Min(0), Tooltip("Screen heights the aim wanders at full running speed (0.045 is about 50 px at 1080p). "
            + "Less when walking (it grows faster than speed), none standing still.")]
        private float moveSway = 0.045f;
        [SerializeField, Range(0, 1), Tooltip("In cover the wander and each shot's kick are multiplied by this: the steadiest stance.")]
        private float coverSteadiness = 0.35f;
        [SerializeField, Min(0.1f), Tooltip("How fast a shot's kick settles back (per second; 7 leaves 0.1% after a second).")]
        private float recovery = 7;
        [SerializeField, Min(0.05f), Tooltip("Hz: how quickly the wander drifts about.")]
        private float wanderFrequency = 0.9f;
        [SerializeField, Min(0.1f), Tooltip("How fast the wander grows or shrinks to a new stance or speed (per second).")]
        private float followRate = 6;

        public float MoveSway { get => moveSway; internal set => moveSway = value; }
        public float CoverSteadiness { get => coverSteadiness; internal set => coverSteadiness = value; }
        public float Recovery { get => recovery; internal set => recovery = value; }
        public float WanderFrequency { get => wanderFrequency; internal set => wanderFrequency = value; }
        public float FollowRate { get => followRate; internal set => followRate = value; }
    }

    /// <summary>
    /// The shake on the player's aim: a slow wander while the body moves, wider the faster it goes and narrowest in cover
    /// (none standing still), plus each shot's
    /// kick (mostly up the screen), which settles back. Measured in fractions of the screen height, so it looks the same at
    /// any resolution; <see cref="Shake"/> moves a cursor by it. The player aims (and shoots) at the shaken point, and the
    /// crosshair is drawn there. No devices or time: call <see cref="Tick"/> each frame and <see cref="Kick"/> on each shot.
    /// </summary>
    public sealed class AimSway
    {
        // Above this a speed fraction counts as full speed; the wander grows faster than the speed (walking stays steadier).
        private const float SpeedCurve = 1.3f;
        // A shot's kick along the aim line, as a share of its kick across it (along the line does not turn the shot).
        private const float AlongKick = 0.2f;
        private readonly AimSwaySettings settings;
        private readonly System.Random random;
        private readonly float noiseX, noiseY;
        private float time;
        private Vector2 wander;

        public AimSway(AimSwaySettings settings, int seed = 0)
        {
            this.settings = settings ?? new AimSwaySettings();
            random = new System.Random(seed);
            noiseX = (float)random.NextDouble() * 100;
            noiseY = 100 + (float)random.NextDouble() * 100;
        }

        public AimSwaySettings Settings => settings;
        /// <summary>How far (screen heights) the aim wanders now: the stance and speed's, eased toward.</summary>
        public float Spread { get; private set; }
        /// <summary>The shots' kick not yet settled (screen heights; +y is up the screen).</summary>
        public Vector2 KickOffset { get; private set; }
        /// <summary>Where the aim sits off the cursor now (screen heights; +y is up the screen).</summary>
        public Vector2 Offset => wander + KickOffset;
        /// <summary>True when the last <see cref="Tick"/> was in cover.</summary>
        public bool Braced { get; private set; }

        /// <summary>
        /// The wander (screen heights) for a body moving at <paramref name="speed01"/> of its full running speed, in cover
        /// when <paramref name="braced"/>.
        /// </summary>
        public float SpreadFor(float speed01, bool braced) =>
            settings.MoveSway * Mathf.Pow(Mathf.Clamp01(speed01), SpeedCurve) * (braced ? settings.CoverSteadiness : 1);

        /// <summary>Advances <paramref name="dt"/> seconds with the body at <paramref name="speed01"/> of full running speed.</summary>
        public void Tick(float dt, float speed01, bool braced)
        {
            if (dt <= 0)
                return;
            Braced = braced;
            time += dt;
            Spread = Mathf.Lerp(Spread, SpreadFor(speed01, braced), 1 - Mathf.Exp(-settings.FollowRate * dt));
            float t = time * settings.WanderFrequency;
            var drift = new Vector2(Mathf.PerlinNoise(t, noiseX) * 2 - 1, Mathf.PerlinNoise(noiseY, t) * 2 - 1);
            wander = Vector2.ClampMagnitude(drift * 1.6f, 1) * Spread; // Perlin rarely leaves ±0.6; stretch it to the edge
            KickOffset *= Mathf.Exp(-settings.Recovery * dt);
        }

        /// <summary>
        /// A shot kicked the aim <paramref name="amount"/> screen heights across <paramref name="aimLine"/> (the screen
        /// direction from the shooter to the cursor), to a random side by 50–100% of it, and a little along it (times the cover
        /// steadiness when <paramref name="braced"/>).
        /// <para>
        /// Across, not up the screen: the camera looks down at the ground, so a point moved along the aim line is only further
        /// along the same line of fire, and the shot would not turn. Moved across, the shot turns by the angle the crosshair moved.
        /// </para>
        /// </summary>
        public void Kick(float amount, bool braced, Vector2 aimLine)
        {
            if (amount <= 0)
                return;
            Vector2 along = aimLine.sqrMagnitude > 1e-6f ? aimLine.normalized : Vector2.up;
            var across = new Vector2(-along.y, along.x);
            float side = (random.NextDouble() < 0.5 ? -1 : 1) * Mathf.Lerp(0.5f, 1, (float)random.NextDouble());
            KickOffset += (across * side + along * AlongKick) * (amount * (braced ? settings.CoverSteadiness : 1));
        }

        /// <summary>The <paramref name="cursor"/> (pixels) moved by <see cref="Offset"/> on a screen <paramref name="screenHeight"/> pixels tall.</summary>
        public Vector2 Shake(Vector2 cursor, float screenHeight) => cursor + Offset * screenHeight;

        /// <summary>Back to still: no kick, no wander (after a teleport or reset).</summary>
        public void Settle()
        {
            KickOffset = Vector2.zero;
            wander = Vector2.zero;
            Spread = 0;
        }
    }
}
