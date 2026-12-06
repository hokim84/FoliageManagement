using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace PWTA.Game
{
    /// <summary>
    /// The items on the ground: makes and pools them, throws a killed monster's drops (<see cref="DropFrom"/>) and counts
    /// what is picked up. Each <see cref="Item"/> moves itself (thrown, resting, pulled to a collector's magnet once it is
    /// <see cref="ItemSettings.PickupDelay"/> old) and says when it was caught or its <see cref="ItemDefinition.Lifetime"/>
    /// ran out.
    /// </summary>
    public sealed class ItemManager : GameManager
    {
        // The materials of one kind: a lit, emissive body and an additive spark.
        private sealed class KindLook
        {
            public KindLook(Material body, Material spark)
            {
                Body = body;
                Spark = spark;
            }

            public Material Body { get; }
            public Material Spark { get; }
        }

        private readonly List<Item> items = new List<Item>();
        private readonly Dictionary<PrimitiveType, Stack<Item>> pool = new Dictionary<PrimitiveType, Stack<Item>>();
        private readonly Dictionary<ItemDefinition, KindLook> looks = new Dictionary<ItemDefinition, KindLook>();
        private readonly Dictionary<ItemDefinition, int> collected = new Dictionary<ItemDefinition, int>();
        private ItemDefinition fallback;
        private Transform root;

        /// <summary>Items lying, bouncing or flying to a collector.</summary>
        public int ItemsOnGround => items.Count;
        /// <summary>Items picked up, per kind.</summary>
        public IReadOnlyDictionary<ItemDefinition, int> Collected => collected;
        /// <summary>Items picked up, all kinds and collectors.</summary>
        public int PickedUp { get; private set; }
        /// <summary>Sum of the values of everything picked up.</summary>
        public int TotalValue { get; private set; }
        /// <summary>Items flying to a collector right now.</summary>
        public int Pulled { get { int n = 0; foreach (var item in items) if (item.IsPulled) n++; return n; } }
        /// <summary>Holds the items (pooled ones included), named "Item".</summary>
        public Transform Root => root != null ? root : root = World.CreateRoot("Items");
        /// <summary>An item was picked up: its kind, where, and by whom.</summary>
        public event Action<ItemDefinition, Vector3, ItemCollector> ItemCollected;

        /// <summary>The item dropped when a monster's drop list is empty.</summary>
        public ItemDefinition Fallback => fallback != null ? fallback : fallback = ItemDefinition.CreateDefault();

        /// <summary>A random kind of <paramref name="kinds"/> by drop weight (the first when every weight is 0; the fallback when empty).</summary>
        public ItemDefinition PickKind(IReadOnlyList<ItemDefinition> kinds)
        {
            float total = 0;
            ItemDefinition first = null, last = null;
            if (kinds != null)
                foreach (var kind in kinds)
                {
                    if (kind == null)
                        continue;
                    first ??= kind;
                    last = kind;
                    total += Mathf.Max(0, kind.DropWeight);
                }
            if (first == null)
                return Fallback;
            if (total <= 0)
                return first;
            float roll = Random.value * total;
            foreach (var kind in kinds)
            {
                if (kind == null)
                    continue;
                roll -= Mathf.Max(0, kind.DropWeight);
                if (roll < 0)
                    return kind;
            }
            return last;
        }

        /// <summary>A killed monster's loot: its kind's drops, as many as it rolls, around its middle.</summary>
        public void DropFrom(Monster monster)
        {
            MonsterDefinition kind = monster.Definition;
            int count = kind != null ? kind.RollDrops() : 0;
            if (count > 0)
                Drop(monster.Center, monster.transform.position.y, count, kind.Drops);
        }

        /// <summary>
        /// Throws <paramref name="count"/> items of <paramref name="kinds"/> (by weight) out around <paramref name="center"/>,
        /// spread evenly round the circle. <paramref name="floorY"/> is the ground height where the map has no grid or terrain.
        /// </summary>
        public void Drop(Vector3 center, float floorY, int count, IReadOnlyList<ItemDefinition> kinds = null)
        {
            float start = Random.value * 360;
            for (int i = 0; i < count; i++)
            {
                ItemDefinition kind = PickKind(kinds);
                float yaw = (start + (i + Random.Range(-0.3f, 0.3f)) * 360f / count) * Mathf.Deg2Rad;
                Vector3 outward = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw)) * Random.Range(2f, 4f);
                Item item = Take(kind.Shape);
                item.Launch(kind, LookOf(kind).Body, center, outward + Vector3.up * Random.Range(4f, 6f), floorY);
                items.Add(item);
            }
        }

        protected internal override void Tick(float dt)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                switch (items[i].Tick(dt))
                {
                    case Item.Fate.Collected:
                        Collect(i);
                        break;
                    case Item.Fate.Expired:
                        Recycle(i);
                        break;
                }
            }
        }

        private void Collect(int index)
        {
            Item item = items[index];
            ItemDefinition kind = item.Definition;
            ItemCollector by = item.Collector;
            Vector3 at = item.Position;
            if (by == null || !by.Took(kind))
            {
                item.Refuse(); // no room after all: it stays on the ground
                return;
            }
            collected.TryGetValue(kind, out int n);
            collected[kind] = n + 1;
            PickedUp++;
            TotalValue += kind.Value;
            World.Effects.Spark(at, 0.35f, LookOf(kind).Spark);
            Recycle(index);
            ItemCollected?.Invoke(kind, at, by);
        }

        /// <summary>Removes every item on the ground (the counts stay).</summary>
        public void Clear()
        {
            for (int i = items.Count - 1; i >= 0; i--)
                Recycle(i);
        }

        private Item Take(PrimitiveType shape)
        {
            if (pool.TryGetValue(shape, out var stack) && stack.Count > 0)
                return stack.Pop();
            return new Item(World, shape, World.Effects.MakeShape("Item", shape, World.Effects.LitTemplate, Root));
        }

        private void Recycle(int index)
        {
            Item item = items[index];
            items.RemoveAt(index);
            item.Park();
            if (!pool.TryGetValue(item.Shape, out var stack))
                pool[item.Shape] = stack = new Stack<Item>();
            stack.Push(item);
        }

        private KindLook LookOf(ItemDefinition kind)
        {
            if (looks.TryGetValue(kind, out KindLook look))
                return look;
            var effects = World.Effects;
            look = new KindLook(effects.Emissive(kind.name, kind.Color, kind.Emission),
                effects.Keep(EffectManager.Additive(kind.Emission * 1.5f)));
            looks.Add(kind, look);
            return look;
        }

        protected internal override void Shutdown()
        {
            items.Clear();
            pool.Clear();
            looks.Clear();
            if (root != null)
                GameWorld.Remove(root.gameObject);
            GameWorld.Remove(fallback);
        }
    }
}
