using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Something items picked up from the ground go into (the player's backpack). An <see cref="ItemCollector"/> only pulls what it accepts.</summary>
    public interface IItemReceiver
    {
        bool CanAccept(ItemDefinition item, int count);
        /// <summary>Takes up to <paramref name="count"/> of <paramref name="item"/>; returns how many it took.</summary>
        int Receive(ItemDefinition item, int count);
    }

    /// <summary>Something the player can open and take items from (a monster's wreck). Found under the cursor with <c>GetComponentInParent</c>.</summary>
    public interface ILootable
    {
        /// <summary>Shown over its slots.</summary>
        string Title { get; }
        Inventory Contents { get; }
        /// <summary>Where the player must stand near to open it.</summary>
        Vector3 Center { get; }
        /// <summary>False once it is gone (emptied, expired): an open loot window closes.</summary>
        bool Available { get; }
        /// <summary>Marks it while the cursor is on it.</summary>
        void SetHighlighted(bool on);
    }
}
