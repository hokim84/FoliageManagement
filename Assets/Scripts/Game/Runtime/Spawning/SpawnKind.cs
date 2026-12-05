using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>One kind of monster a spawn point brings, and how often it is picked against the others (its weight).</summary>
    [Serializable]
    public struct SpawnKind
    {
        [SerializeField] private MonsterDefinition kind;
        [SerializeField, Min(0), Tooltip("Picked in proportion to the others' weights (2 comes twice as often as 1).")]
        private float weight;

        public SpawnKind(MonsterDefinition kind, float weight = 1)
        {
            this.kind = kind;
            this.weight = Mathf.Max(0, weight);
        }

        public MonsterDefinition Kind => kind;
        public float Weight => weight;

        /// <summary>
        /// The kind <paramref name="roll"/> (0..1) lands on, by weight. Entries without a kind are skipped; when every
        /// weight is 0 (new entries start at 0) the kinds are equally likely. Null when no entry has a kind.
        /// </summary>
        public static MonsterDefinition Pick(IReadOnlyList<SpawnKind> kinds, float roll)
        {
            if (kinds == null)
                return null;
            float total = 0;
            int valid = 0;
            foreach (var entry in kinds)
                if (entry.kind != null)
                {
                    total += entry.weight;
                    valid++;
                }
            if (valid == 0)
                return null;
            bool even = total <= 0;
            float target = Mathf.Clamp01(roll) * (even ? valid : total);
            MonsterDefinition last = null;
            foreach (var entry in kinds)
            {
                if (entry.kind == null)
                    continue;
                float share = even ? 1 : entry.weight;
                if (share <= 0)
                    continue;
                last = entry.kind;
                if (target < share)
                    return entry.kind;
                target -= share;
            }
            return last; // roll 1 lands on the last kind with a share
        }
    }
}
