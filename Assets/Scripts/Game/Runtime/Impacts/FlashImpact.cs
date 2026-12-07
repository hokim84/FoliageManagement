using UnityEngine;

namespace PWTA.Game
{
    /// <summary>A coloured sphere flash where it hits (a round's spark).</summary>
    [CreateAssetMenu(menuName = "Planting Day/Impact/Flash", fileName = "Flash Impact")]
    public sealed class FlashImpact : ImpactEffect
    {
        [SerializeField, ColorUsage(false, true)] private Color color = new Color(1f, 0.45f, 0.1f) * 4.5f;
        [SerializeField, Min(0.01f), Tooltip("Meters across at its largest.")] private float size = 0.5f;
        [SerializeField, Range(0, 2), Tooltip("Size share for a round that glances off.")] private float glancingScale = 1.1f;

        public Color Color => color;
        public float Size => size;

        public override void Play(IImpactView view, in Impact impact) =>
            view.Flash(impact.Point, size * (impact.Glancing ? glancingScale : 1), color);

        /// <summary>A runtime flash (not saved): a bullet prefab's spark colour when its round has no impact set.</summary>
        public static FlashImpact Create(string name, Color hdr, float size = 0.5f)
        {
            var flash = CreateInstance<FlashImpact>();
            flash.name = name;
            flash.hideFlags = HideFlags.DontSave;
            flash.color = hdr;
            flash.size = size;
            return flash;
        }
    }
}
