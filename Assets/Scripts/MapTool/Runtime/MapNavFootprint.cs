using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    public enum MapNavFootprintMode
    {
        /// <summary>The shapes below are the outline the navigation bake uses.</summary>
        Shapes,
        /// <summary>Never blocks and is not recorded on the grid (e.g. a rock sunk into the ground).</summary>
        Passable,
        /// <summary>Counts only as ground cover (grass density), like plants without colliders.</summary>
        GroundCover
    }

    /// <summary>One part of a footprint, in the prefab root's local space (before the root's scale).</summary>
    [Serializable]
    public struct MapNavFootprintShape
    {
        public MapNavShape shape;
        [Tooltip("Centre on the ground, local X and Z.")]
        public Vector2 center;
        [Tooltip("Box: width (X) and depth (Z). Circle: X is the diameter.")]
        public Vector2 size;
        [Tooltip("Rotation of a box around the vertical axis, degrees.")]
        public float yaw;
        [Tooltip("Top of this part above the pivot, in the root's local units like the centre and size. Profiles step over parts no taller than their Max Step.")]
        [Min(0)] public float height;

        public static MapNavFootprintShape Box(Vector2 center, Vector2 size, float yaw, float height) =>
            new MapNavFootprintShape { shape = MapNavShape.Box, center = center, size = size, yaw = yaw, height = height };

        public static MapNavFootprintShape Circle(Vector2 center, float radius, float height) =>
            new MapNavFootprintShape { shape = MapNavShape.Circle, center = center, size = new Vector2(radius * 2, radius * 2), height = height };

        /// <summary>Circle: radius in X. Box: half width and half depth.</summary>
        public Vector2 HalfExtents => shape == MapNavShape.Circle ? new Vector2(size.x * 0.5f, 0) : size * 0.5f;
    }

    /// <summary>
    /// Navigation outline of a prefab: what part of the ground it takes and how tall each part is. Without this component
    /// the bake fits an outline to the colliders (or meshes) above the lowest step height. Only read by the editor bake;
    /// it does nothing at runtime.
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu("Map Tool/Navigation Footprint")]
    public sealed class MapNavFootprint : MonoBehaviour
    {
        public const int MaxShapes = 8;

        public MapNavFootprintMode mode = MapNavFootprintMode.Shapes;
        [Tooltip("Occupant kind. None guesses it from the resource catalog and the prefab name.")]
        public MapNavKind kind = MapNavKind.None;
        public List<MapNavFootprintShape> shapes = new List<MapNavFootprintShape>();
        [Tooltip("Fit from mesh ignores everything below this height (meters above the pivot at instance scale 1): the part a mover steps over.")]
        [Min(0)] public float fitFromHeight = 0.25f;

        private void OnValidate()
        {
            if (shapes != null && shapes.Count > MaxShapes)
                shapes.RemoveRange(MaxShapes, shapes.Count - MaxShapes);
        }
    }
}
