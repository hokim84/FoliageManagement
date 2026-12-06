using System;

namespace PWTA.Game
{
    /// <summary>
    /// A fixed number of item slots (a backpack, a wreck's loot). Items stack up to their kind's
    /// <see cref="ItemDefinition.MaxStack"/>. Every change goes through its methods and raises <see cref="Changed"/> once.
    /// Plain C#: tests build one with <c>new Inventory(n)</c>, no scene needed.
    /// </summary>
    public sealed class Inventory
    {
        private readonly ItemStack[] slots;

        public Inventory(int capacity)
        {
            slots = new ItemStack[Math.Max(0, capacity)];
        }

        /// <summary>Raised after any change to the slots.</summary>
        public event Action Changed;

        public int Capacity => slots.Length;
        public ItemStack this[int index] => slots[index];

        /// <summary>Slots holding something.</summary>
        public int UsedSlots
        {
            get
            {
                int used = 0;
                foreach (var slot in slots)
                    if (!slot.IsEmpty)
                        used++;
                return used;
            }
        }

        public bool IsEmpty => UsedSlots == 0;

        /// <summary>How many of <paramref name="item"/> it holds over all slots.</summary>
        public int CountOf(ItemDefinition item)
        {
            int count = 0;
            foreach (var slot in slots)
                if (slot.Holds(item))
                    count += slot.Count;
            return count;
        }

        /// <summary>How many more of <paramref name="item"/> fit: the room on its stacks plus whole empty slots.</summary>
        public int RoomFor(ItemDefinition item)
        {
            if (item == null)
                return 0;
            int room = 0;
            foreach (var slot in slots)
                room += slot.IsEmpty ? item.MaxStack : slot.Holds(item) ? slot.Room : 0;
            return room;
        }

        public bool CanAccept(ItemDefinition item, int count) => item != null && count > 0 && RoomFor(item) >= count;

        /// <summary>
        /// Puts <paramref name="count"/> of <paramref name="item"/> in: first on its stacks that have room, then in empty
        /// slots, first slot first. Returns how many did not fit.
        /// </summary>
        public int Add(ItemDefinition item, int count)
        {
            int left = Fill(item, count);
            if (left != count)
                Changed?.Invoke();
            return left;
        }

        // Add without raising Changed (callers raise it once).
        private int Fill(ItemDefinition item, int count)
        {
            if (item == null || count <= 0)
                return Math.Max(0, count);
            for (int i = 0; i < slots.Length && count > 0; i++)
            {
                if (!slots[i].Holds(item) || slots[i].Room == 0)
                    continue;
                int put = Math.Min(count, slots[i].Room);
                slots[i] = slots[i].With(slots[i].Count + put);
                count -= put;
            }
            for (int i = 0; i < slots.Length && count > 0; i++)
            {
                if (!slots[i].IsEmpty)
                    continue;
                int put = Math.Min(count, item.MaxStack);
                slots[i] = new ItemStack(item, put);
                count -= put;
            }
            return count;
        }

        /// <summary>Takes up to <paramref name="amount"/> out of slot <paramref name="index"/> and returns what was taken.</summary>
        public ItemStack RemoveAt(int index, int amount = int.MaxValue)
        {
            if (!Valid(index) || slots[index].IsEmpty || amount <= 0)
                return ItemStack.Empty;
            ItemStack slot = slots[index];
            int taken = Math.Min(amount, slot.Count);
            slots[index] = slot.With(slot.Count - taken);
            Changed?.Invoke();
            return slot.With(taken);
        }

        /// <summary>Empties every slot.</summary>
        public void Clear()
        {
            if (IsEmpty)
                return;
            Array.Clear(slots, 0, slots.Length);
            Changed?.Invoke();
        }

        /// <summary>
        /// Moves up to <paramref name="amount"/> from slot <paramref name="from"/> to slot <paramref name="to"/> of
        /// <paramref name="target"/> (this inventory or another), as a drag and drop does:
        /// <list type="bullet">
        /// <item>onto an empty slot it moves;</item>
        /// <item>onto the same item it stacks as much as fits and the rest stays;</item>
        /// <item>onto another item the two swap, only when the whole stack moves.</item>
        /// </list>
        /// Returns true when anything changed.
        /// </summary>
        public bool MoveTo(int from, Inventory target, int to, int amount = int.MaxValue)
        {
            if (target == null || !Valid(from) || !target.Valid(to) || slots[from].IsEmpty || amount <= 0)
                return false;
            if (target == this && from == to)
                return false;
            ItemStack source = slots[from];
            ItemStack destination = target.slots[to];
            int moving = Math.Min(amount, source.Count);

            if (destination.IsEmpty || destination.Holds(source.Item))
            {
                int fits = destination.IsEmpty ? source.Item.MaxStack : destination.Room;
                int put = Math.Min(moving, fits);
                if (put <= 0)
                    return false;
                slots[from] = source.With(source.Count - put);
                target.slots[to] = new ItemStack(source.Item, destination.Count + put);
            }
            else
            {
                if (moving < source.Count)
                    return false; // part of a stack cannot swap with another item
                slots[from] = destination;
                target.slots[to] = source;
            }
            Changed?.Invoke();
            if (target != this)
                target.Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Moves up to <paramref name="amount"/> of slot <paramref name="from"/> into <paramref name="target"/> wherever it
        /// fits (see <see cref="Add"/>); what does not fit stays. Returns how many moved.
        /// </summary>
        public int QuickMoveTo(int from, Inventory target, int amount = int.MaxValue)
        {
            if (target == null || target == this || !Valid(from) || slots[from].IsEmpty || amount <= 0)
                return 0;
            ItemStack source = slots[from];
            int moving = Math.Min(amount, source.Count);
            int moved = moving - target.Fill(source.Item, moving);
            if (moved == 0)
                return 0;
            slots[from] = source.With(source.Count - moved);
            Changed?.Invoke();
            target.Changed?.Invoke();
            return moved;
        }

        /// <summary>Moves everything that fits into <paramref name="target"/>, slot by slot. Returns how many moved.</summary>
        public int TakeAllInto(Inventory target)
        {
            if (target == null || target == this)
                return 0;
            int moved = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].IsEmpty)
                    continue;
                int left = target.Fill(slots[i].Item, slots[i].Count);
                moved += slots[i].Count - left;
                slots[i] = slots[i].With(left);
            }
            if (moved > 0)
            {
                Changed?.Invoke();
                target.Changed?.Invoke();
            }
            return moved;
        }

        private bool Valid(int index) => index >= 0 && index < slots.Length;
    }
}
