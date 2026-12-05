using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A kind of item killed enemies drop (each one on the ground is an <see cref="Item"/>): how much it counts, how often
    /// it drops among the other kinds, and how it looks. Picking one up only adds its value to the play tester's count for
    /// now. The game only reads it; setup code (editor, tests) may change it through the internal setters.
    /// </summary>
    [CreateAssetMenu(menuName = "Planting Day/Item", fileName = "Item")]
    public sealed class ItemDefinition : ScriptableObject
    {
        [Header("Count")]
        [SerializeField, Min(0), Tooltip("Added to the count of this kind when it is picked up.")]
        private int value = 1;
        [SerializeField, Min(0), Tooltip("Relative chance among the kinds a kill drops (0: never).")]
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
