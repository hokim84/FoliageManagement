using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Something a body can crouch behind (a low wall). <see cref="CoverManager"/> keeps them.</summary>
    public interface ICover
    {
        /// <summary>
        /// True when <paramref name="feet"/> is within <paramref name="reach"/> meters (on the ground) of this cover's side;
        /// <paramref name="spot"/> is then that side's nearest point.
        /// </summary>
        bool TryCover(Vector3 feet, float reach, out CoverSpot spot);
    }
}
