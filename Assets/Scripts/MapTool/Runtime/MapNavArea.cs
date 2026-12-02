using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Marks the ground under this object's mesh as a navigation surface (water, mud...). The navigation bake projects the
    /// mesh triangles straight down onto the grid; roads still win where they cross it (bridges, fords).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapNavArea : MonoBehaviour
    {
        public MapNavSurface surface = MapNavSurface.ShallowWater;
        [Tooltip("Mesh to project. Empty uses this object's MeshFilter, then its MeshCollider.")]
        public Mesh meshOverride;

        public Mesh Mesh
        {
            get
            {
                if (meshOverride != null) return meshOverride;
                if (TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null) return filter.sharedMesh;
                return TryGetComponent<MeshCollider>(out var collider) ? collider.sharedMesh : null;
            }
        }
    }
}
