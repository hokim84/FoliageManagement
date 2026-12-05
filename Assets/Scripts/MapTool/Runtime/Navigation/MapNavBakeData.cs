using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>Why a cell is closed to a mover. Several reasons can apply at once.</summary>
    [Flags]
    public enum NavigationBlock : byte
    {
        None = 0,
        Boundary = 1,
        Hole = 2,
        /// <summary>Footprint of a <see cref="MapPrefabPlacement"/>.</summary>
        Prefab = 4,
        Manual = 8,
        /// <summary>A tree, rock, bush or other occupant that the profile cannot pass.</summary>
        Obstacle = 16,
        /// <summary>A surface the profile cannot enter (deep water, or shallow water for vehicles).</summary>
        Surface = 32,
        /// <summary>A moving <see cref="INaviActor"/> the profile cannot pass.</summary>
        Actor = 64
    }

    /// <summary>Everything one bake writes; see <see cref="MapNavigationGrid.SetBakedData"/>.</summary>
    public sealed class MapNavBakeData
    {
        public Vector3 origin;
        public float cellSize;
        public int width, depth;
        public Vector2 terrainSize;
        public float[] heights;
        public byte[] slopes, edgeSlopeEast, edgeSlopeNorth, surfaces, cover, holes;
        /// <summary>The map's objects; the grid stamps their outlines and follows their changes.</summary>
        public MapObjectIndex objects;
        public List<MapNavProfile> profiles;
        /// <summary>
        /// Per occupant kind (bit order of <see cref="MapNavKind"/>), the height an occupant had to exceed to be recorded:
        /// the lowest Max Step of the profiles blocked by that kind, or infinity when none is.
        /// </summary>
        public float[] recordedStep;
    }

    /// <summary>Connected-area labels of one baked profile (see <see cref="MapNavigationGrid.AreaAt"/>).</summary>
    [Serializable]
    internal sealed class MapNavAreaBake
    {
        /// <summary><see cref="MapNavProfile.SettingsHash"/> of the profile the labels belong to.</summary>
        public int profileHash;
        public int count;
        /// <summary>Per cell, its area (1..count), 0 for closed cells.</summary>
        public ushort[] labels;
    }
}
