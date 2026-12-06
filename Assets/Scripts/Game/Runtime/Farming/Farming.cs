using PWTA.MapTool;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>The player's active interaction mode (switched with number keys 1 and 2).</summary>
    public enum PlayerMode
    {
        Combat = 0,
        Farming = 1,
    }

    /// <summary>An action the player can perform on a farm tile.</summary>
    public enum FarmActionKind
    {
        None = 0,
        /// <summary>Plant a seed/sapling on an empty farmable tile (uses Plant Tree animation).</summary>
        Plant = 1,
        /// <summary>Water a planted tile to boost growth (uses Watering animation).</summary>
        Water = 2,
        /// <summary>Harvest a mature crop for item drops (uses Pull Plant animation).</summary>
        Harvest = 3,
        /// <summary>Pull/uproot an immature crop or clear an empty tilled tile (uses Pull Plant animation).</summary>
        Pull = 4,
        /// <summary>Clear wild vegetation and clearable grid objects to create a tilled plot (uses Pull Plant animation).</summary>
        Clear = 5,
    }

    /// <summary>Growth stage of a planted crop.</summary>
    public enum CropStage
    {
        Seed = 0,
        Sprout = 1,
        Growing = 2,
        Mature = 3,
    }

    /// <summary>Whether a tile can be farmed, and why not when it cannot.</summary>
    public enum FarmabilityReason
    {
        Farmable = 0,
        Blocked = 1,
        SteepSlope = 2,
        OnRoad = 3,
        OutOfBounds = 4,
        Occupied = 5,
        OutsideZone = 6,
    }

    /// <summary>Read-only contract for one tilled or planted farm tile in the world.</summary>
    public interface IFarmTile
    {
        Vector2Int Cell { get; }
        Vector3 Center { get; }
        bool HasCrop { get; }
        CropDefinition Crop { get; }
        CropStage Stage { get; }
        /// <summary>0 when planted, 1 when mature.</summary>
        float GrowthProgress { get; }
        /// <summary>Remaining soil moisture, 0 (dry) to 1 (freshly watered).</summary>
        float Moisture { get; }
        bool Watered { get; }
        bool IsMature { get; }
        /// <summary>The context-sensitive left-click action for this tile right now.</summary>
        FarmActionKind DefaultAction { get; }
    }

    /// <summary>Decides whether a tile at <paramref name="center"/> can be farmed.</summary>
    public interface IFarmAreaRule
    {
        FarmabilityReason Evaluate(Vector3 center, float tileSize);
    }

    /// <summary>
    /// Allocation-free snapshot of a farm tile's state for AI agents, HUDs, and spatial queries.
    /// </summary>
    public readonly struct FarmCellInfo
    {
        public FarmCellInfo(
            Vector2Int cell,
            Vector3 center,
            FarmabilityReason farmability,
            bool isCleared,
            bool hasPlot,
            CropDefinition crop,
            CropStage stage,
            float growthProgress,
            float moisture,
            bool watered,
            bool isMature,
            FarmActionKind neededAction,
            int reservedBy)
        {
            Cell = cell;
            Center = center;
            Farmability = farmability;
            IsCleared = isCleared;
            HasPlot = hasPlot;
            Crop = crop;
            Stage = stage;
            GrowthProgress = growthProgress;
            Moisture = moisture;
            Watered = watered;
            IsMature = isMature;
            NeededAction = neededAction;
            ReservedBy = reservedBy;
        }

        public Vector2Int Cell { get; }
        public Vector3 Center { get; }
        public FarmabilityReason Farmability { get; }
        public bool IsCleared { get; }
        public bool HasPlot { get; }
        public bool HasCrop => Crop != null;
        public CropDefinition Crop { get; }
        public CropStage Stage { get; }
        public float GrowthProgress { get; }
        public float Moisture { get; }
        public bool Watered { get; }
        public bool IsMature { get; }
        public bool NeedsWater => HasCrop && !IsMature && !Watered;
        public FarmActionKind NeededAction { get; }
        /// <summary>Agent ID holding a reservation on this tile (0 when unreserved).</summary>
        public int ReservedBy { get; }
        public bool IsReserved => ReservedBy != 0;
    }

    /// <summary>
    /// Lookup and work-finding contract for farming AI agents: O(1) crop/plot state queries by farm cell,
    /// world position, or navigation grid cell; radius and action-filtered task queries; and multi-AI tile reservations.
    /// </summary>
    public interface IFarmLookup
    {
        FarmCellInfo GetCellInfo(Vector2Int cell);
        FarmCellInfo GetCellInfoAtWorld(Vector3 worldPosition);
        bool TryGetCellInfoAtNavCell(int navX, int navZ, out FarmCellInfo info);

        int QueryTilesInRadius(
            Vector3 center,
            float radius,
            System.Collections.Generic.List<FarmCellInfo> results,
            FarmActionKind filter = FarmActionKind.None,
            int forAgentId = 0);

        int QueryPlotsNeedingAction(
            FarmActionKind action,
            System.Collections.Generic.List<FarmCellInfo> results,
            int forAgentId = 0);

        /// <summary>
        /// Finds the nearest tile needing <paramref name="filter"/> (or any needed work in Harvest → Water → Plant → Clear
        /// priority order when <paramref name="filter"/> is <see cref="FarmActionKind.None"/>), skipping tiles reserved by other agents.
        /// </summary>
        bool TryFindNearestWork(Vector3 from, FarmActionKind filter, out FarmCellInfo target, int forAgentId = 0);

        bool TryReserve(Vector2Int cell, int agentId);
        void ReleaseReservation(Vector2Int cell, int agentId);
        void ReleaseAllReservations(int agentId);
    }

    /// <summary>
    /// Default farmability rule: checks scene-authored <see cref="FarmZone"/>s (when any exist),
    /// terrain slope and roads via <see cref="GroundProbe"/>, cover walls, and <see cref="MapObjectIndex"/>
    /// (allowing tiles blocked only by clearable kinds such as <c>Tree | Rock | Bush | Prop</c> to be reclaimed).
    /// On flat/gridless test worlds without zones every tile is farmable.
    /// </summary>
    public sealed class GroundFarmAreaRule : IFarmAreaRule
    {
        private readonly WorldGround ground;
        private readonly GroundProbe probe;
        private readonly CoverManager covers;
        private readonly System.Collections.Generic.IReadOnlyList<FarmZone> zones;
        private readonly System.Collections.Generic.List<int> queryScratch = new System.Collections.Generic.List<int>(16);

        public GroundFarmAreaRule(
            WorldGround ground,
            GroundProbe probe,
            CoverManager covers,
            float maxSlope = 20f,
            System.Collections.Generic.IReadOnlyList<FarmZone> zones = null)
        {
            this.ground = ground;
            this.probe = probe;
            this.covers = covers;
            this.zones = zones;
            MaxSlope = Mathf.Max(0, maxSlope);
        }

        public float MaxSlope { get; }

        public FarmabilityReason Evaluate(Vector3 center, float tileSize)
        {
            MapNavKind clearableKinds = FarmZone.DefaultClearableKinds;
            if (zones != null && zones.Count > 0)
            {
                FarmZone matched = null;
                for (int i = 0; i < zones.Count; i++)
                {
                    FarmZone z = zones[i];
                    if (z != null && z.isActiveAndEnabled && z.Contains(center))
                    {
                        matched = z;
                        break;
                    }
                }
                if (matched == null)
                    return FarmabilityReason.OutsideZone;
                clearableKinds = matched.ClearableKinds;
            }

            if (covers != null && covers.TryFindNearest(center, tileSize * 0.45f, out _))
                return FarmabilityReason.Occupied;

            if (probe != null)
            {
                GroundSample sample = probe.Sample(center);
                if (!string.IsNullOrEmpty(sample.Road))
                    return FarmabilityReason.OnRoad;
                if (sample.Slope > MaxSlope)
                    return FarmabilityReason.SteepSlope;
            }

            if (ground != null && ground.Grid != null)
            {
                if (!ground.Grid.TryGetCell(center, out _, out _))
                    return FarmabilityReason.OutOfBounds;

                float half = tileSize * 0.5f;
                var centerXZ = new Vector2(center.x, center.z);
                var tileRect = new Rect(center.x - half, center.z - half, tileSize, tileSize);
                MapObjectIndex objects = ground.Grid.Objects;
                bool hasClearableObject = false;
                if (objects != null)
                {
                    objects.QueryRect(tileRect, queryScratch, MapNavKind.All);
                    for (int i = 0; i < queryScratch.Count; i++)
                    {
                        int id = queryScratch[i];
                        if (objects.IsActor(id))
                            continue;
                        // QueryRect only checks the coarse record AABB; verify an actual part overlaps this tile.
                        if (objects.Distance(id, centerXZ) > half)
                            continue;
                        MapObjectRecord record = objects.Get(id);
                        if ((record.kind & clearableKinds) != 0)
                            hasClearableObject = true;
                        else
                            return FarmabilityReason.Blocked;
                    }
                }

                float inset = tileSize * 0.35f;
                bool walkable = ground.IsWalkable(center)
                    && ground.IsWalkable(center + new Vector3(inset, 0, inset))
                    && ground.IsWalkable(center + new Vector3(-inset, 0, inset))
                    && ground.IsWalkable(center + new Vector3(inset, 0, -inset))
                    && ground.IsWalkable(center + new Vector3(-inset, 0, -inset));

                if (!walkable && !hasClearableObject)
                    return FarmabilityReason.Blocked;
            }

            return FarmabilityReason.Farmable;
        }
    }
}
