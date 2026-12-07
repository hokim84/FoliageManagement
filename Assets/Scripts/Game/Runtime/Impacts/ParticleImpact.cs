using UnityEngine;

namespace PWTA.Game
{
    /// <summary>A particle effect prefab played once where it hits, spraying back along the hit.</summary>
    [CreateAssetMenu(menuName = "Planting Day/Impact/Particles", fileName = "Particle Impact")]
    public sealed class ParticleImpact : ImpactEffect
    {
        [SerializeField, Tooltip("Played once (no loop, not on awake). Its forward points back along the hit; scaling mode "
            + "Hierarchy lets Scale size it.")]
        private ParticleSystem prefab;
        [SerializeField, Min(0.01f)] private float scale = 1;
        [SerializeField, Range(0, 2), Tooltip("Scale share for a round that glances off.")] private float glancingScale = 0.6f;

        public ParticleSystem Prefab { get => prefab; internal set => prefab = value; }
        public float Scale => scale;

        public override void Play(IImpactView view, in Impact impact)
        {
            if (prefab != null)
                view.Burst(prefab, impact.Point, impact.Facing, scale * (impact.Glancing ? glancingScale : 1));
        }
    }
}
