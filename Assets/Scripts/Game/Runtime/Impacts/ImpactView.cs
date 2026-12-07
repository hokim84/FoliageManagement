using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The world's <see cref="IImpactView"/>: bursts through <see cref="EffectManager.HitBurst"/> (pooled) and flashes
    /// through <see cref="EffectManager.Spark"/>, one additive material per colour, kept with the world.
    /// </summary>
    public sealed class ImpactView : IImpactView
    {
        private readonly EffectManager effects;
        private readonly Dictionary<Color, Material> flashes = new Dictionary<Color, Material>();

        public ImpactView(EffectManager effects) => this.effects = effects;

        public void Burst(ParticleSystem prefab, Vector3 point, Vector3 facing, float scale) =>
            effects.HitBurst(prefab, point, facing, scale);

        public void Flash(Vector3 point, float size, Color hdr)
        {
            if (!flashes.TryGetValue(hdr, out Material material) || material == null)
                flashes[hdr] = material = effects.Keep(EffectManager.Additive(hdr));
            effects.Spark(point, size, material);
        }
    }
}
