namespace PWTA.Game
{
    /// <summary>Some of one kind of item in one inventory slot. Empty when it has no item or no count.</summary>
    public readonly struct ItemStack
    {
        public static readonly ItemStack Empty = default;

        public ItemStack(ItemDefinition item, int count)
        {
            Item = count > 0 ? item : null;
            Count = item != null && count > 0 ? count : 0;
        }

        public ItemDefinition Item { get; }
        public int Count { get; }
        public bool IsEmpty => Item == null || Count <= 0;
        /// <summary>How many more of its item fit on it (its item's <see cref="ItemDefinition.MaxStack"/> less the count).</summary>
        public int Room => IsEmpty ? 0 : System.Math.Max(0, Item.MaxStack - Count);

        /// <summary>The same item with <paramref name="count"/> (empty at 0 or less).</summary>
        public ItemStack With(int count) => new ItemStack(Item, count);

        public bool Holds(ItemDefinition item) => !IsEmpty && Item == item;

        public override string ToString() => IsEmpty ? "(empty)" : $"{Item.DisplayName} x{Count}";
    }
}
