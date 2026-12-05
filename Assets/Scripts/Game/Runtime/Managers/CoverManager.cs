using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The cover in the world (low walls). Each <see cref="ICover"/> adds itself (a <see cref="CoverWall"/> on Start) and
    /// leaves when it goes. Bodies ask for the nearest one (<see cref="TryFindNearest"/>); the cover state stays with them.
    /// </summary>
    public sealed class CoverManager : GameManager
    {
        private readonly List<ICover> covers = new List<ICover>();

        public IReadOnlyList<ICover> All => covers;

        /// <summary>Adds <paramref name="cover"/> (once).</summary>
        public void Add(ICover cover)
        {
            if (cover != null && !covers.Contains(cover))
                covers.Add(cover);
        }

        public void Remove(ICover cover) => covers.Remove(cover);

        /// <summary>The cover whose side is nearest <paramref name="feet"/>, within <paramref name="reach"/> meters.</summary>
        public bool TryFindNearest(Vector3 feet, float reach, out CoverSpot spot)
        {
            spot = default;
            bool found = false;
            for (int i = covers.Count - 1; i >= 0; i--)
            {
                // A destroyed wall that did not say goodbye.
                if (covers[i] is Object unityObject && unityObject == null)
                {
                    covers.RemoveAt(i);
                    continue;
                }
                if (covers[i].TryCover(feet, reach, out CoverSpot candidate) && (!found || candidate.Distance < spot.Distance))
                {
                    spot = candidate;
                    found = true;
                }
            }
            return found;
        }

        protected internal override void Shutdown() => covers.Clear();
    }
}
