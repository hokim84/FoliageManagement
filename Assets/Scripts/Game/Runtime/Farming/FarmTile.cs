using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Runtime state of a single tilled/planted farm tile. Managed by <see cref="FarmManager"/>;
    /// visual presentation is handled separately by <see cref="FarmTileView"/>.
    /// </summary>
    public sealed class FarmTile : IFarmTile
    {
        private CropDefinition crop;
        private float growth;
        private float moisture;

        public FarmTile(Vector2Int cell, Vector3 center)
        {
            Cell = cell;
            Center = center;
        }

        public Vector2Int Cell { get; }
        public Vector3 Center { get; internal set; }
        public bool HasCrop => crop != null;
        public CropDefinition Crop => crop;
        public float GrowthProgress => crop != null ? Mathf.Clamp01(growth) : 0f;
        public float Moisture => Mathf.Clamp01(moisture);
        public bool Watered => moisture > 0.001f;
        public bool IsMature => crop != null && growth >= 1f;

        public CropStage Stage
        {
            get
            {
                if (crop == null || growth < 0.25f)
                    return CropStage.Seed;
                if (growth < 0.6f)
                    return CropStage.Sprout;
                if (growth < 1f)
                    return CropStage.Growing;
                return CropStage.Mature;
            }
        }

        public FarmActionKind DefaultAction
        {
            get
            {
                if (!HasCrop)
                    return FarmActionKind.Plant;
                if (IsMature)
                    return FarmActionKind.Harvest;
                return Watered ? FarmActionKind.None : FarmActionKind.Water;
            }
        }

        internal bool Plant(CropDefinition definition)
        {
            if (definition == null || HasCrop)
                return false;
            crop = definition;
            growth = 0f;
            return true;
        }

        internal bool Water()
        {
            moisture = 1f;
            return true;
        }

        internal void RestoreState(CropDefinition definition, float growthProgress, float moistureLevel)
        {
            crop = definition;
            growth = definition != null ? Mathf.Clamp01(growthProgress) : 0f;
            moisture = Mathf.Clamp01(moistureLevel);
        }

        internal CropDefinition Harvest()
        {
            if (!IsMature)
                return null;
            CropDefinition harvested = crop;
            crop = null;
            growth = 0f;
            return harvested;
        }

        internal CropDefinition Pull()
        {
            CropDefinition pulled = crop;
            crop = null;
            growth = 0f;
            moisture = 0f;
            return pulled;
        }

        /// <summary>
        /// Advances moisture decay and crop growth by <paramref name="dt"/> seconds.
        /// Returns true when the visual state (stage or wet/dry status) changed.
        /// </summary>
        internal bool Tick(float dt)
        {
            if (dt <= 0f)
                return false;

            bool wasWatered = Watered;
            CropStage previousStage = Stage;

            if (crop != null && growth < 1f)
            {
                float rate = Watered ? 1f : crop.DryGrowthRate;
                growth = Mathf.Min(1f, growth + (dt * rate) / Mathf.Max(0.1f, crop.GrowSeconds));
            }

            if (moisture > 0f)
            {
                float duration = crop != null ? crop.MoistureDuration : 25f;
                moisture = Mathf.Max(0f, moisture - dt / Mathf.Max(0.5f, duration));
            }

            return wasWatered != Watered || previousStage != Stage;
        }
    }
}
