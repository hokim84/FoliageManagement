using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Names what a prop or building is made of: a round hitting any collider at or under it takes this surface (before
    /// physics materials and the terrain; see <see cref="WorldSurfaces"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SurfaceMarker : MonoBehaviour
    {
        [SerializeField] private SurfaceDefinition surface;

        public SurfaceDefinition Surface { get => surface; internal set => surface = value; }
    }
}
