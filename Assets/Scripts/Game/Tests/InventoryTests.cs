using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>The inventory's slots and stacks, and the loot roll: plain objects, no scene.</summary>
    public sealed class InventoryTests
    {
        private readonly List<ItemDefinition> made = new List<ItemDefinition>();

        private ItemDefinition Item(string name, int maxStack, float weight = 1)
        {
            ItemDefinition item = ItemTests.Kind(name, 1, weight);
            item.MaxStack = maxStack;
            made.Add(item);
            return item;
        }

        [TearDown]
        public void DestroyItems()
        {
            foreach (var item in made)
                Object.DestroyImmediate(item);
            made.Clear();
        }

        [Test]
        public void AddFillsItsStacksFirstThenEmptySlotsAndReturnsWhatDidNotFit()
        {
            var bolt = Item("Bolt", 5);
            var gem = Item("Gem", 1);
            var bag = new Inventory(3);
            Assert.That(bag.Add(bolt, 3), Is.Zero);
            Assert.That(bag.Add(gem, 1), Is.Zero);
            Assert.That(bag.Add(bolt, 4), Is.Zero, "2 on the first stack, 2 in the last slot");
            Assert.That(bag[0].Count, Is.EqualTo(5));
            Assert.That(bag[1].Item, Is.SameAs(gem));
            Assert.That(bag[2].Count, Is.EqualTo(2));
            Assert.That(bag.RoomFor(bolt), Is.EqualTo(3));
            Assert.That(bag.RoomFor(gem), Is.Zero);
            Assert.That(bag.CanAccept(bolt, 3), Is.True);
            Assert.That(bag.CanAccept(bolt, 4), Is.False);
            Assert.That(bag.Add(bolt, 10), Is.EqualTo(7), "full: 3 went in");
            Assert.That(bag.CountOf(bolt), Is.EqualTo(10));
            Assert.That(bag.UsedSlots, Is.EqualTo(3));
        }

        [Test]
        public void MovingOntoAnEmptySlotMovesOntoTheSameItemStacksAndOntoAnotherSwaps()
        {
            var bolt = Item("Bolt", 10);
            var gem = Item("Gem", 3);
            var bag = new Inventory(4);
            bag.Add(bolt, 8);
            bag.Add(gem, 2);
            var loot = new Inventory(2);
            loot.Add(bolt, 6);

            Assert.That(bag.MoveTo(0, bag, 3), Is.True);
            Assert.That(bag[0].IsEmpty && bag[3].Count == 8, Is.True, "moved within the bag");

            Assert.That(loot.MoveTo(0, bag, 3), Is.True);
            Assert.That(bag[3].Count, Is.EqualTo(10), "stacked up to the most a slot holds");
            Assert.That(loot[0].Count, Is.EqualTo(4), "the rest stayed");
            Assert.That(loot.MoveTo(0, bag, 3), Is.False, "the stack is full");

            Assert.That(loot.MoveTo(0, bag, 1), Is.True, "bolts onto gems: they swap");
            Assert.That(bag[1].Item, Is.SameAs(bolt));
            Assert.That(loot[0].Item, Is.SameAs(gem));
            Assert.That(loot[0].Count, Is.EqualTo(2));
        }

        [Test]
        public void HalfAStackMovesButCannotSwap()
        {
            var bolt = Item("Bolt", 10);
            var gem = Item("Gem", 3);
            var bag = new Inventory(3);
            bag.Add(bolt, 7);
            bag.Add(gem, 1);
            Assert.That(bag.MoveTo(0, bag, 2, 4), Is.True);
            Assert.That(bag[0].Count, Is.EqualTo(3));
            Assert.That(bag[2].Count, Is.EqualTo(4));
            Assert.That(bag.MoveTo(0, bag, 1, 2), Is.False, "part of a stack onto another item");
            Assert.That(bag[0].Count, Is.EqualTo(3));
        }

        [Test]
        public void QuickMoveAndTakeAllMoveWhatFitsAndLeaveTheRest()
        {
            var bolt = Item("Bolt", 5);
            var gem = Item("Gem", 1);
            var loot = new Inventory(3);
            loot.Add(bolt, 4);
            loot.Add(gem, 1);
            loot.Add(gem, 1);
            var bag = new Inventory(2);
            bag.Add(bolt, 3);

            Assert.That(loot.QuickMoveTo(0, bag), Is.EqualTo(4), "2 on the stack, 2 in the free slot");
            Assert.That(loot[0].IsEmpty, Is.True);
            Assert.That(loot.TakeAllInto(bag), Is.Zero, "no room left for gems");
            Assert.That(loot.UsedSlots, Is.EqualTo(2));

            bag.RemoveAt(1);
            Assert.That(loot.TakeAllInto(bag), Is.EqualTo(1));
            Assert.That(loot.UsedSlots, Is.EqualTo(1), "one gem stays");
        }

        [Test]
        public void EveryChangeIsAnnouncedOnceAndNothingForNoChange()
        {
            var bolt = Item("Bolt", 5);
            var bag = new Inventory(2);
            var other = new Inventory(2);
            int bagChanges = 0, otherChanges = 0;
            bag.Changed += () => bagChanges++;
            other.Changed += () => otherChanges++;
            bag.Add(bolt, 7);
            Assert.That(bagChanges, Is.EqualTo(1));
            bag.MoveTo(0, other, 0);
            Assert.That((bagChanges, otherChanges), Is.EqualTo((2, 1)));
            bag.MoveTo(0, bag, 0);
            bag.Add(bolt, 0);
            other.RemoveAt(1);
            Assert.That((bagChanges, otherChanges), Is.EqualTo((2, 1)), "nothing changed");
            bag.TakeAllInto(other);
            Assert.That((bagChanges, otherChanges), Is.EqualTo((3, 2)));
        }

        [Test]
        public void TheLootRollFillsAFewStacksByWeightWithinItsLimits()
        {
            var common = Item("Common", 20, weight: 1);
            var never = Item("Never", 20, weight: 0);
            var roll = new LootRoll(new System.Random(7));
            for (int n = 0; n < 30; n++)
            {
                var loot = new Inventory(8);
                int added = roll.Fill(loot, new[] { common, never }, new Vector2Int(2, 6), maxPerStack: 4);
                Assert.That(loot.CountOf(never), Is.Zero);
                Assert.That(added, Is.InRange(2, 24));
                Assert.That(loot.CountOf(common), Is.EqualTo(added));
            }

            var single = Item("Single", 1);
            var few = new Inventory(3);
            roll.Fill(few, new[] { single }, new Vector2Int(5, 5), maxPerStack: 4);
            Assert.That(few.UsedSlots, Is.EqualTo(3), "no more stacks than slots, one per slot for an item that does not stack");
            Assert.That(roll.Pick(new ItemDefinition[] { null }), Is.Null);
            Assert.That(roll.Pick(new[] { never }), Is.SameAs(never), "every weight 0: picked alike");
        }
    }
}
