using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>What an occupant of the navigation grid is. An occupant has exactly one kind; profiles combine them.</summary>
    [Flags]
    public enum MapNavKind
    {
        None = 0,
        Tree = 1,
        Rock = 2,
        Bush = 4,
        Building = 8,
        Prop = 16,
        Manual = 32,
        All = Tree | Rock | Bush | Building | Prop | Manual
    }

    /// <summary>Ground type of a cell. Each profile gives every surface a cost (0 = cannot enter).</summary>
    public enum MapNavSurface : byte { Ground, Road, Mud, Rock, Sand, ShallowWater, DeepWater, Farmland }

    public enum MapNavShape : byte { Circle, Box }

    /// <summary>Where an occupant came from: the bake, or (<see cref="Actor"/>) a moving <see cref="INaviActor"/>.</summary>
    public enum MapNavSource : byte { Placement, TreeObject, TerrainTree, LayerInstance, Manual, Actor }

    /// <summary>
    /// An abstract object standing on the grid: a tree, rock, building or similar. The grid stores what is there; each
    /// <see cref="MapNavProfile"/> decides whether it blocks.
    /// </summary>
    [Serializable]
    public struct MapNavOccupant
    {
        public MapNavKind kind;
        public MapNavShape shape;
        public MapNavSource source;
        [Tooltip("False for things that never block (e.g. a placement with Blocks Movement off).")]
        public bool blocks;
        public Vector2 center;
        [Tooltip("Circle: x is the radius. Box: half width and half depth before yaw.")]
        public Vector2 halfExtents;
        public float yaw;
        [Tooltip("Height of the occupant above the ground at its centre, in meters.")]
        public float height;
        public string label;
        [Tooltip("Placement ID, GlobalObjectId, tree:<terrain tree index> or layer:<index>.")]
        public string sourceKey;
        public string resourceId;
        [Tooltip("0 for the first (or only) part of an object; otherwise how many entries back its first part is.")]
        public int partOffset;

        public float Radius => shape == MapNavShape.Circle ? halfExtents.x : halfExtents.magnitude;

        /// <summary>Distance from a world XZ point to the occupant's outline (0 inside).</summary>
        public float Distance(Vector2 point)
        {
            Vector2 offset = point - center;
            if (shape == MapNavShape.Circle)
                return Mathf.Max(0, offset.magnitude - halfExtents.x);
            float radians = -yaw * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians), sin = Mathf.Sin(radians);
            // Unity yaw turns +Z toward +X; undo it to get local coordinates.
            float localX = offset.x * cos + offset.y * sin;
            float localZ = -offset.x * sin + offset.y * cos;
            float dx = Mathf.Max(Mathf.Abs(localX) - halfExtents.x, 0);
            float dz = Mathf.Max(Mathf.Abs(localZ) - halfExtents.y, 0);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>World XZ rectangle that contains the occupant grown by <paramref name="margin"/>.</summary>
        public Rect Bounds(float margin)
        {
            float reach = Radius + margin;
            return new Rect(center.x - reach, center.y - reach, reach * 2, reach * 2);
        }
    }
}
