using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A kind of item: its name and icon in the inventory, how many stack in one slot, how much it counts, how often it is
    /// rolled among the other kinds (loot, drops), and how it looks on the ground (each one there is an <see cref="Item"/>).
    /// The game only reads it; setup code (editor, tests) may change it through the internal setters.
    /// </summary>
    [CreateAssetMenu(menuName = "Planting Day/Item", fileName = "Item")]
    public sealed class ItemDefinition : ScriptableObject
    {
        [Header("Inventory")]
        [SerializeField, Tooltip("Name shown in the inventory. Empty: the asset's name.")]
        private string displayName = "";
        [SerializeField, TextArea(2, 4), Tooltip("Shown in the inventory tooltip.")]
        private string description = "";
        [SerializeField, Tooltip("Inventory icon. Empty: a picture drawn from the shape and colour below.")]
        private Sprite icon;
        [SerializeField, Min(1), Tooltip("Most of this item one inventory slot holds.")]
        private int maxStack = 10;

        [Header("Count")]
        [SerializeField, Min(0), Tooltip("Added to the count of this kind when it is picked up.")]
        private int value = 1;
        [SerializeField, Min(0), Tooltip("Relative chance among the kinds loot and drops pick from (0: never).")]
        private float dropWeight = 1;

        [Header("Look")]
        [SerializeField] private PrimitiveType shape = PrimitiveType.Sphere;
        [SerializeField, Min(0.05f), Tooltip("Meters across.")] private float size = 0.3f;
        [SerializeField] private Color color = new Color(1f, 0.8f, 0.25f);
        [SerializeField, ColorUsage(false, true), Tooltip("HDR emission; values above 1 bloom.")]
        private Color emission = new Color(1f, 0.7f, 0.2f) * 2.5f;

        [Header("Ground")]
        [SerializeField, Min(1), Tooltip("Seconds it stays on the ground before it vanishes (it blinks for the last three).")]
        private float lifetime = 30;

        /// <summary>Name shown in the inventory (the asset's name when none is set).</summary>
        public string DisplayName { get => string.IsNullOrWhiteSpace(displayName) ? name : displayName; internal set => displayName = value; }
        public string Description { get => description; internal set => description = value; }
        /// <summary>Inventory icon; null: the UI draws one from <see cref="Shape"/> and <see cref="Color"/>.</summary>
        public Sprite Icon { get => icon; internal set => icon = value; }
        /// <summary>Most of this item one inventory slot holds (at least 1).</summary>
        public int MaxStack { get => Mathf.Max(1, maxStack); internal set => maxStack = Mathf.Max(1, value); }
        public int Value { get => value; internal set => this.value = value; }
        public float DropWeight { get => dropWeight; internal set => dropWeight = value; }
        public PrimitiveType Shape { get => shape; internal set => shape = value; }
        /// <summary>Meters across.</summary>
        public float Size => size;
        public Color Color { get => color; internal set => color = value; }
        public Color Emission { get => emission; internal set => emission = value; }
        /// <summary>Seconds it stays on the ground.</summary>
        public float Lifetime { get => lifetime; internal set => lifetime = value; }

        /// <summary>A runtime item with the defaults above, for drop tables without an asset (not saved).</summary>
        public static ItemDefinition CreateDefault()
        {
            var item = CreateInstance<ItemDefinition>();
            item.name = "Coin";
            item.hideFlags = HideFlags.DontSave;
            return item;
        }
    }
}
