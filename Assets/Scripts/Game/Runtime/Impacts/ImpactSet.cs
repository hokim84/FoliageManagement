using System;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// What one kind of hitter (a round, a blast) looks like on each surface. A round names its set
    /// (<see cref="ProjectileDefinition.Impacts"/>) and carries it to what it hits (<see cref="DamageInfo.Impacts"/>); on
    /// the ground it picks from it itself. <see cref="On"/>: this set's entry for the surface, else the surface's own
    /// default, else this set's default. Several rounds may share one set.
    /// </summary>
    [CreateAssetMenu(menuName = "Planting Day/Impact Set", fileName = "Impact Set")]
    public sealed class ImpactSet : ScriptableObject
    {
        [Serializable]
        private struct Entry
        {
            [SerializeField] private SurfaceDefinition surface;
            [SerializeField] private ImpactEffect effect;

            public Entry(SurfaceDefinition surface, ImpactEffect effect)
            {
                this.surface = surface;
                this.effect = effect;
            }

            public SurfaceDefinition Surface => surface;
            public ImpactEffect Effect => effect;
        }

        [SerializeField, Tooltip("This hitter's own look on these surfaces.")] private Entry[] entries = new Entry[0];
        [SerializeField, Tooltip("The look on a surface with no entry and no default of its own (or none known). Empty: nothing.")]
        private ImpactEffect fallback;

        public ImpactEffect Fallback { get => fallback; internal set => fallback = value; }

        /// <summary>The effect on <paramref name="surface"/> (null: unknown): entry, else the surface's default, else <see cref="Fallback"/>.</summary>
        public ImpactEffect On(SurfaceDefinition surface)
        {
            if (surface != null)
            {
                foreach (Entry entry in entries)
                    if (entry.Surface == surface && entry.Effect != null)
                        return entry.Effect;
                if (surface.DefaultImpact != null)
                    return surface.DefaultImpact;
            }
            return fallback;
        }

        /// <summary>Sets this set's look on <paramref name="surface"/> (setup code).</summary>
        internal void Set(SurfaceDefinition surface, ImpactEffect effect)
        {
            for (int i = 0; i < entries.Length; i++)
                if (entries[i].Surface == surface)
                {
                    entries[i] = new Entry(surface, effect);
                    return;
                }
            Array.Resize(ref entries, entries.Length + 1);
            entries[entries.Length - 1] = new Entry(surface, effect);
        }

        /// <summary>
        /// Plays what <paramref name="hitter"/> looks like on <paramref name="surface"/> (a hitter without a set: the
        /// surface's default). False when there is nothing to play.
        /// </summary>
        public static bool Show(ImpactSet hitter, SurfaceDefinition surface, IImpactView view, in Impact impact)
        {
            ImpactEffect effect = hitter != null ? hitter.On(surface) : surface != null ? surface.DefaultImpact : null;
            if (effect == null || view == null)
                return false;
            effect.Play(view, impact);
            return true;
        }

        /// <summary>A runtime set (not saved) whose only look is <paramref name="fallback"/>.</summary>
        public static ImpactSet Create(string name, ImpactEffect fallback = null)
        {
            var set = CreateInstance<ImpactSet>();
            set.name = name;
            set.hideFlags = HideFlags.DontSave;
            set.fallback = fallback;
            return set;
        }
    }
}
