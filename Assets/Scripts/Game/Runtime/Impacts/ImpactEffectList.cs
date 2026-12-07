using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Several effects at once (particles and a flash, say).</summary>
    [CreateAssetMenu(menuName = "Planting Day/Impact/List", fileName = "Impact List")]
    public sealed class ImpactEffectList : ImpactEffect
    {
        [SerializeField] private ImpactEffect[] effects = new ImpactEffect[0];

        public override void Play(IImpactView view, in Impact impact)
        {
            foreach (ImpactEffect effect in effects)
                if (effect != null && effect != this)
                    effect.Play(view, impact);
        }

        /// <summary>Replaces the effects (setup code).</summary>
        internal void Set(params ImpactEffect[] newEffects) => effects = newEffects ?? new ImpactEffect[0];
    }
}
