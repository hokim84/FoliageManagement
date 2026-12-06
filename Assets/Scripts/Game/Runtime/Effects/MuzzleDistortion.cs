using System;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// One muzzle blast: a torn shell of bent air that bursts from the muzzle and is gone a moment later (shader
    /// <c>Planting Day/Muzzle Distortion</c>, drawn on a camera-facing quad). It is at full strength almost at once
    /// (<see cref="Attack"/>) and dies away fast; the shell jumps out to a third of its size on the shot and slows as it
    /// grows. Each shot tears differently (its seed). It reuses its quad: <see cref="Start"/> sets it off, <see cref="Tick"/>
    /// grows it, and <see cref="Remove"/> hides it and hands it back to its pool.
    /// </summary>
    public sealed class MuzzleDistortion : IEffect
    {
        // The quad is this much wider than the blast, so its torn edge and forward reach fit inside it.
        internal const float QuadMargin = 1.9f;
        /// <summary>Share of its life it takes to reach full strength.</summary>
        public const float Attack = 0.12f;
        /// <summary>Share of its full size the shell has the moment it appears.</summary>
        public const float StartSpread = 0.35f;
        private static readonly int RingId = Shader.PropertyToID("_Ring");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int StrengthId = Shader.PropertyToID("_Strength");
        private static readonly int WidthId = Shader.PropertyToID("_Width");
        private static readonly int RaggedId = Shader.PropertyToID("_Ragged");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int DirectionId = Shader.PropertyToID("_Direction");

        private readonly Renderer view;
        private readonly Action<MuzzleDistortion> release;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private MuzzleDistortionSettings settings;
        private Vector4 seed, direction;
        private float age;

        /// <param name="quad">The quad it draws on (its material is the distortion's).</param>
        /// <param name="onRemove">Takes it back when it is over (a pool).</param>
        public MuzzleDistortion(Renderer quad, Action<MuzzleDistortion> onRemove = null)
        {
            view = quad;
            release = onRemove;
        }

        /// <summary>0 at the shot, 1 when it is over.</summary>
        public float Age01 => Mathf.Clamp01(age / settings.Seconds);
        /// <summary>The shell's radius now, as a share of its full radius: a third at once, then fast and slowing.</summary>
        public float Spread
        {
            get
            {
                float rest = 1 - Age01;
                return StartSpread + (1 - StartSpread) * (1 - rest * rest * rest);
            }
        }

        /// <summary>How strongly it bends now: half at the shot, full after <see cref="Attack"/>, then dying away fast.</summary>
        public float Fade
        {
            get
            {
                float t = Age01;
                if (t < Attack)
                    return Mathf.Lerp(0.5f, 1, t / Attack);
                float rest = 1 - (t - Attack) / (1 - Attack);
                return rest * rest;
            }
        }
        public MuzzleDistortionSettings Settings => settings;

        /// <summary>
        /// Sets it off at <paramref name="at"/> for a shot along <paramref name="shot"/> with <paramref name="shock"/>;
        /// <paramref name="tear"/> (any value) picks how this one tears.
        /// </summary>
        public void Start(Vector3 at, Vector3 shot, MuzzleDistortionSettings shock, float tear)
        {
            settings = shock;
            age = 0;
            direction = shot.sqrMagnitude > 1e-8f ? (Vector4)shot.normalized : new Vector4(0, 0, 1, 0);
            // Four phases around the circle, from the tear.
            seed = new Vector4(Mathf.Repeat(tear * 7.31f, 6.283f), Mathf.Repeat(tear * 13.7f, 6.283f),
                Mathf.Repeat(tear * 3.17f + 1.1f, 6.283f), Mathf.Repeat(tear * 21.9f + 2.3f, 6.283f));
            view.transform.position = at;
            view.transform.localScale = Vector3.one * shock.Radius * QuadMargin;
            view.enabled = true;
            Apply();
        }

        public bool Tick(float dt)
        {
            age += dt;
            Apply();
            return age >= settings.Seconds;
        }

        public void Remove()
        {
            if (view != null)
                view.enabled = false;
            release?.Invoke(this);
        }

        private void Apply()
        {
            if (view == null)
                return;
            view.GetPropertyBlock(block);
            block.SetFloat(RingId, Spread / QuadMargin);
            block.SetFloat(FadeId, Fade);
            block.SetFloat(StrengthId, settings.Strength);
            block.SetFloat(WidthId, settings.Width * Spread / QuadMargin);
            block.SetFloat(RaggedId, settings.Ragged);
            block.SetVector(SeedId, seed);
            block.SetVector(DirectionId, direction);
            view.SetPropertyBlock(block);
        }
    }
}
