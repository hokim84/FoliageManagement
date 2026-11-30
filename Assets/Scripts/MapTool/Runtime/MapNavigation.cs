using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    [DisallowMultipleComponent, RequireComponent(typeof(MapTerrainRoot))]
    public sealed class MapNavigation : MonoBehaviour
    {
        [Min(0.1f)] public float cellSize = 0.5f;
        [Min(0)] public float agentRadius = 0.3f;
        [Range(0, 89)] public float maximumSlope = 40;
        [Min(0)] public float maximumStep = 0.35f;
        public Vector2 entranceXZ = new Vector2(64, 3);
        public Vector2 plazaXZ = new Vector2(64, 50);
        public List<Rect> manualBlocksXZ = new List<Rect>();
        [SerializeField] private MapNavigationGrid grid;

        public MapNavigationGrid Grid => grid;
        public void SetGrid(MapNavigationGrid value) => grid = value;

        public bool TryFindPath(Vector3 from, Vector3 to, List<Vector3> path)
        {
            if (grid != null)
                return grid.TryFindPath(from, to, path);
            path.Clear();
            return false;
        }
    }
}
