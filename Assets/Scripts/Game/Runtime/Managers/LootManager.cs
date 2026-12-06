using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Killed monsters' wrecks: when a monster dies its wreck stands where it fell, filled with random loot
    /// (<see cref="LootSettings"/>), until it is emptied or its lifetime runs out, or too many stand and it is the oldest;
    /// then it falls with a soft flash and the monster leaves until its spawn point brings it back. The manager makes, ticks, finds and removes wrecks; each wreck
    /// keeps its own state (<see cref="MonsterWreck"/>).
    /// </summary>
    public sealed class LootManager : GameManager
    {
        private readonly List<MonsterWreck> wrecks = new List<MonsterWreck>();
        private LootRoll roll;

        /// <summary>Wrecks standing now.</summary>
        public IReadOnlyList<MonsterWreck> Wrecks => wrecks;
        /// <summary>Wrecks that went (emptied or expired).</summary>
        public int Cleared { get; private set; }
        /// <summary>A wreck went; the loot window showing it closes.</summary>
        public event Action<ILootable> WreckCleared;

        protected internal override void Initialize() => roll = new LootRoll(new System.Random(Environment.TickCount));

        /// <summary>Rolls loot from a fixed seed from now on (tests).</summary>
        internal void Seed(int seed) => roll = new LootRoll(new System.Random(seed));

        /// <summary>
        /// <paramref name="monster"/> just died: its wreck stands with loot rolled from the settings' pool (the monster
        /// kind's drops when the pool is empty). Null for a monster without a wreck.
        /// </summary>
        public MonsterWreck Wreck(Monster monster)
        {
            MonsterWreck wreck = monster != null ? monster.Wreck : null;
            if (wreck == null)
                return null;
            LootSettings settings = World.LootSettings;
            wreck.Stand(settings.Slots, World.Effects.WreckMarker);
            roll.Fill(wreck.Contents, PoolFor(monster), settings.Stacks, settings.MaxPerStack);
            if (!wrecks.Contains(wreck))
                wrecks.Add(wreck);
            // The list is oldest first.
            while (wrecks.Count > settings.MaxWrecks)
                RemoveAt(0);
            return wreck;
        }

        private IReadOnlyList<ItemDefinition> PoolFor(Monster monster)
        {
            IReadOnlyList<ItemDefinition> pool = World.LootSettings.Pool;
            if (HasAny(pool))
                return pool;
            IReadOnlyList<ItemDefinition> drops = monster.Definition != null ? monster.Definition.Drops : null;
            return HasAny(drops) ? drops : new[] { World.Items.Fallback };
        }

        private static bool HasAny(IReadOnlyList<ItemDefinition> items)
        {
            if (items == null)
                return false;
            foreach (var item in items)
                if (item != null)
                    return true;
            return false;
        }

        /// <summary>The standing wreck nearest <paramref name="point"/> within <paramref name="radius"/> (ground distance), or null.</summary>
        public ILootable Nearest(Vector3 point, float radius)
        {
            MonsterWreck best = null;
            float bestDistance = radius * radius;
            foreach (var wreck in wrecks)
            {
                if (wreck == null || !wreck.Available)
                    continue;
                Vector3 d = wreck.transform.position - point;
                float flat = d.x * d.x + d.z * d.z;
                if (flat <= bestDistance)
                {
                    best = wreck;
                    bestDistance = flat;
                }
            }
            return best;
        }

        /// <summary>Lets <paramref name="wreck"/> fall now: what it holds goes with it and its monster leaves.</summary>
        public void Clear(MonsterWreck wreck)
        {
            int index = wrecks.IndexOf(wreck);
            if (index >= 0)
                RemoveAt(index);
        }

        protected internal override void Tick(float dt)
        {
            float lifetime = World.LootSettings.WreckLifetime;
            for (int i = wrecks.Count - 1; i >= 0; i--)
                if (wrecks[i] == null || wrecks[i].Tick(dt, lifetime))
                    RemoveAt(i);
        }

        private void RemoveAt(int index)
        {
            MonsterWreck wreck = wrecks[index];
            wrecks.RemoveAt(index);
            // A wreck that no longer stands was brought back to life: nothing to clear.
            if (wreck == null || !wreck.Standing)
                return;
            World.Effects.Poof(wreck.Center);
            wreck.Fall();
            wreck.Owner?.Vanish();
            Cleared++;
            WreckCleared?.Invoke(wreck);
        }

        protected internal override void Shutdown() => wrecks.Clear();
    }
}
