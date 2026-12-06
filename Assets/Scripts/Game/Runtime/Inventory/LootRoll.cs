using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Fills an inventory with random items: a few stacks, each of a kind picked by its drop weight (all alike when every
    /// weight is 0) and a random count. The random source is given, so tests can seed it.
    /// </summary>
    public sealed class LootRoll
    {
        private readonly System.Random random;

        public LootRoll(System.Random random)
        {
            this.random = random ?? new System.Random();
        }

        /// <summary>
        /// Adds <paramref name="stacks"/> (x to y, both included) stacks of kinds from <paramref name="pool"/> to
        /// <paramref name="into"/>, each of 1 to <paramref name="maxPerStack"/> items (no more than the kind stacks). A stack
        /// of a kind already rolled may join it. Returns how many items went in.
        /// </summary>
        public int Fill(Inventory into, IReadOnlyList<ItemDefinition> pool, Vector2Int stacks, int maxPerStack)
        {
            if (into == null || pool == null || pool.Count == 0)
                return 0;
            int least = Math.Max(0, stacks.x);
            int most = Math.Min(into.Capacity, Math.Max(least, stacks.y));
            int count = random.Next(Math.Min(least, most), most + 1);
            int added = 0;
            for (int i = 0; i < count; i++)
            {
                ItemDefinition kind = Pick(pool);
                if (kind == null)
                    break;
                int amount = random.Next(1, Math.Max(1, Math.Min(maxPerStack, kind.MaxStack)) + 1);
                added += amount - into.Add(kind, amount);
            }
            return added;
        }

        /// <summary>A kind from <paramref name="pool"/> by drop weight; null when it lists none.</summary>
        public ItemDefinition Pick(IReadOnlyList<ItemDefinition> pool)
        {
            float total = 0;
            int valid = 0;
            foreach (var kind in pool)
            {
                if (kind == null)
                    continue;
                valid++;
                total += Mathf.Max(0, kind.DropWeight);
            }
            if (valid == 0)
                return null;
            if (total <= 0)
            {
                int index = random.Next(valid);
                foreach (var kind in pool)
                    if (kind != null && index-- == 0)
                        return kind;
            }
            double roll = random.NextDouble() * total;
            ItemDefinition last = null;
            foreach (var kind in pool)
            {
                if (kind == null || kind.DropWeight <= 0)
                    continue;
                last = kind;
                roll -= kind.DropWeight;
                if (roll < 0)
                    return kind;
            }
            return last;
        }
    }
}
