using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A kind of crop that can be planted on a farm tile: growth duration, watering behaviour, harvest yield,
    /// and dummy visual appearance. Game code only reads it; setup/tests may adjust values via internal setters.
    /// </summary>
    [CreateAssetMenu(menuName = "Planting Day/Crop", fileName = "Crop")]
    public sealed class CropDefinition : ScriptableObject
    {
        [Header("Info")]
        [SerializeField] private string displayName = "Turnip";

        [Header("Growth")]
        [SerializeField, Min(1f), Tooltip("Seconds to reach maturity while watered.")]
        private float growSeconds = 12f;
        [SerializeField, Range(0f, 1f), Tooltip("Growth speed multiplier while soil is dry (0 = requires water).")]
        private float dryGrowthRate = 0.2f;
        [SerializeField, Min(1f), Tooltip("Seconds a single watering lasts before soil dries out.")]
        private float moistureDuration = 25f;

        [Header("Harvest")]
        [SerializeField, Min(1), Tooltip("Number of items dropped when harvested.")]
        private int harvestCount = 2;
        [SerializeField, Tooltip("Item dropped on harvest. Empty: a runtime default item matching this crop.")]
        private ItemDefinition harvestItem;
        [SerializeField, Min(1), Tooltip("Value of the runtime default harvest item when Harvest Item is empty.")]
        private int defaultItemValue = 5;

        [Header("Dummy Look")]
        [SerializeField] private Color seedColor = new Color(0.55f, 0.38f, 0.22f);
        [SerializeField] private Color sproutColor = new Color(0.35f, 0.78f, 0.28f);
        [SerializeField] private Color matureColor = new Color(0.85f, 0.35f, 0.55f);
        [SerializeField, ColorUsage(false, true), Tooltip("HDR emission when mature so ready crops stand out.")]
        private Color matureEmission = new Color(0.9f, 0.35f, 0.55f) * 1.4f;
        [SerializeField] private PrimitiveType matureShape = PrimitiveType.Sphere;
        [SerializeField, Min(0.1f)] private float matureScale = 0.55f;

        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
        public float GrowSeconds { get => growSeconds; internal set => growSeconds = Mathf.Max(0.1f, value); }
        public float DryGrowthRate { get => dryGrowthRate; internal set => dryGrowthRate = Mathf.Clamp01(value); }
        public float MoistureDuration { get => moistureDuration; internal set => moistureDuration = Mathf.Max(0.5f, value); }
        public int HarvestCount { get => harvestCount; internal set => harvestCount = Mathf.Max(1, value); }
        public ItemDefinition HarvestItem { get => harvestItem; internal set => harvestItem = value; }
        public int DefaultItemValue { get => defaultItemValue; internal set => defaultItemValue = Mathf.Max(0, value); }
        public Color SeedColor => seedColor;
        public Color SproutColor => sproutColor;
        public Color MatureColor => matureColor;
        public Color MatureEmission => matureEmission;
        public PrimitiveType MatureShape => matureShape;
        public float MatureScale => matureScale;

        /// <summary>Creates a runtime crop definition (not saved to disk) for defaults and tests.</summary>
        public static CropDefinition CreateRuntime(
            string name,
            float growSeconds,
            int harvestCount,
            int itemValue,
            Color matureColor,
            Color matureEmission,
            PrimitiveType matureShape = PrimitiveType.Sphere,
            float matureScale = 0.55f,
            float dryGrowthRate = 0.2f,
            float moistureDuration = 25f)
        {
            var crop = CreateInstance<CropDefinition>();
            crop.name = name;
            crop.displayName = name;
            crop.growSeconds = Mathf.Max(0.1f, growSeconds);
            crop.dryGrowthRate = Mathf.Clamp01(dryGrowthRate);
            crop.moistureDuration = Mathf.Max(0.5f, moistureDuration);
            crop.harvestCount = Mathf.Max(1, harvestCount);
            crop.defaultItemValue = Mathf.Max(0, itemValue);
            crop.matureColor = matureColor;
            crop.matureEmission = matureEmission;
            crop.matureShape = matureShape;
            crop.matureScale = Mathf.Max(0.1f, matureScale);
            crop.hideFlags = HideFlags.DontSave;
            return crop;
        }

        /// <summary>Three built-in MVP dummy crops used when a world has no crop assets assigned.</summary>
        public static CropDefinition[] CreateDefaultSet() => new[]
        {
            CreateRuntime("Turnip", 12f, 2, 5,
                new Color(0.86f, 0.36f, 0.62f), new Color(0.85f, 0.3f, 0.55f) * 1.4f,
                PrimitiveType.Sphere, 0.5f),
            CreateRuntime("Corn", 20f, 3, 10,
                new Color(0.96f, 0.78f, 0.18f), new Color(0.95f, 0.72f, 0.12f) * 1.6f,
                PrimitiveType.Cylinder, 0.7f),
            CreateRuntime("Berry Tree", 30f, 4, 18,
                new Color(0.92f, 0.22f, 0.28f), new Color(0.95f, 0.2f, 0.25f) * 1.8f,
                PrimitiveType.Cube, 0.8f),
        };
    }
}
