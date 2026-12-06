using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>One kind of mover: its size, climbing limits, what stops it and what each surface costs.</summary>
    [Serializable]
    public sealed class MapNavProfile
    {
        public static readonly int SurfaceCount = Enum.GetValues(typeof(MapNavSurface)).Length;

        public string name = "Character";
        [Min(0)] public float radius = 0.3f;
        [Range(0, 89)] public float maxSlope = 40;
        [Min(0)] public float maxStep = 0.35f;
        [Tooltip("Extra distance kept from obstacles beyond the radius. At least sqrt(radius² + (cell/2)²) - radius keeps straight " +
            "steps between open cells clear of every obstacle; less lets the mover brush corners.")]
        [Min(0)] public float clearanceMargin = 0.1f;
        [Tooltip("Occupant kinds this mover cannot pass. Occupants no taller than Max Step never block (they are stepped over).")]
        public MapNavKind blockedBy = MapNavKind.Tree | MapNavKind.Rock | MapNavKind.Building | MapNavKind.Prop | MapNavKind.Manual;
        [Tooltip("Cost multiplier per surface, in MapNavSurface order (Ground, Road, Mud, Rock, Sand, ShallowWater, DeepWater, Farmland). 0 = cannot enter.")]
        public float[] surfaceCosts = { 1f, 0.8f, 1.6f, 1.2f, 1.2f, 3f, 0f, 1f };
        [Tooltip("Extra cost for dense ground cover (grass, ferns) at full density.")]
        [Min(0)] public float coverCost = 0.3f;
        public bool diagonal = true;

        public static MapNavProfile Character() => new MapNavProfile();

        public static MapNavProfile Vehicle() => new MapNavProfile
        {
            name = "Vehicle",
            radius = 1.6f,
            maxSlope = 25,
            maxStep = 0.25f,
            blockedBy = MapNavKind.All,
            surfaceCosts = new[] { 1f, 0.6f, 2.5f, 1.5f, 1.5f, 0f, 0f, 1.4f },
            coverCost = 0.1f
        };

        public float SurfaceCost(MapNavSurface surface)
        {
            int index = (int)surface;
            return surfaceCosts != null && index < surfaceCosts.Length ? Mathf.Max(0, surfaceCosts[index]) : 1;
        }

        public bool Blocks(in MapNavOccupant occupant) =>
            occupant.blocks && (blockedBy & occupant.kind) != 0 && occupant.height > maxStep;

        /// <summary>Distance from an obstacle outline within which a cell centre is closed to this mover.</summary>
        public float Clearance => radius + clearanceMargin;

        /// <summary>
        /// Smallest margin for which a straight step between two open neighbouring cells never brings the mover's centre
        /// closer than its radius to an obstacle.
        /// </summary>
        public float SafeClearanceMargin(float cellSize) => Mathf.Sqrt(radius * radius + cellSize * cellSize * 0.25f) - radius;

        /// <summary>Lowest cost of any enterable surface; keeps the A* heuristic admissible.</summary>
        public float MinimumCost()
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i < SurfaceCount; i++)
            {
                float cost = SurfaceCost((MapNavSurface)i);
                if (cost > 0) best = Mathf.Min(best, cost);
            }
            return float.IsInfinity(best) ? 1 : best;
        }

        public MapNavProfile Clone()
        {
            var copy = (MapNavProfile)MemberwiseClone();
            copy.surfaceCosts = surfaceCosts != null ? (float[])surfaceCosts.Clone() : null;
            return copy;
        }

        /// <summary>Hash of every setting that changes a view; used to cache views without allocating.</summary>
        internal int SettingsHash()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + radius.GetHashCode();
                hash = hash * 31 + maxSlope.GetHashCode();
                hash = hash * 31 + maxStep.GetHashCode();
                hash = hash * 31 + clearanceMargin.GetHashCode();
                hash = hash * 31 + (int)blockedBy;
                hash = hash * 31 + coverCost.GetHashCode();
                hash = hash * 31 + (diagonal ? 1 : 0);
                for (int i = 0; i < SurfaceCount; i++)
                    hash = hash * 31 + SurfaceCost((MapNavSurface)i).GetHashCode();
                return hash;
            }
        }
    }
}
