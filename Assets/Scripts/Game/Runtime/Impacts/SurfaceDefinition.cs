using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// What something hit is made of: soil, stone, wood, metal, flesh… A hitter's <see cref="ImpactSet"/> and a hit thing
    /// meet here. The ground, props and turrets get theirs from <see cref="ISurfaceProbe"/>; a target (a monster, the
    /// player) knows its own. A new material is a new asset.
    /// </summary>
    [CreateAssetMenu(menuName = "Planting Day/Surface", fileName = "Surface")]
    public sealed class SurfaceDefinition : ScriptableObject
    {
        [SerializeField, Tooltip("The hit's look when the hitter's impact set has nothing for this surface. Empty: the set's own default.")]
        private ImpactEffect defaultImpact;

        public ImpactEffect DefaultImpact { get => defaultImpact; internal set => defaultImpact = value; }

        /// <summary>A runtime surface (not saved), for tests and setup code.</summary>
        public static SurfaceDefinition Create(string name, ImpactEffect defaultImpact = null)
        {
            var surface = CreateInstance<SurfaceDefinition>();
            surface.name = name;
            surface.hideFlags = HideFlags.DontSave;
            surface.defaultImpact = defaultImpact;
            return surface;
        }
    }
}
