using System;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Shakes a player's camera with the shots fired near it: every shot of the world
    /// (<see cref="ProjectileManager.GunFired"/>) adds its gun's <see cref="GunDefinition.RecoilShake"/>, faded by the
    /// distance from the muzzle to the listener, and knocks the view back against the shot. The player's own gun is a
    /// gun like any other: its muzzle is next to the listener, so its shots are felt almost in full.
    /// </summary>
    public sealed class RecoilShakeListener : IDisposable
    {
        private readonly ProjectileManager shots;
        private readonly Transform listener;
        private readonly ICameraShake view;

        /// <param name="projectiles">Whose shots to feel.</param>
        /// <param name="ear">Where the shots are felt from (the player).</param>
        /// <param name="camera">What shakes.</param>
        public RecoilShakeListener(ProjectileManager projectiles, Transform ear, ICameraShake camera)
        {
            shots = projectiles;
            listener = ear;
            view = camera;
            shots.GunFired += Felt;
        }

        private void Felt(Gun gun, Vector3 muzzle, Vector3 direction)
        {
            if (listener == null || view == null)
                return;
            RecoilShakeSettings shake = gun.Definition.RecoilShake;
            if (shake.Trauma <= 0)
                return;
            float share = shake.Falloff(Vector3.Distance(muzzle, listener.position));
            if (share <= 0)
                return;
            Vector3 back = direction.sqrMagnitude > 1e-8f ? -direction.normalized : Vector3.zero;
            view.Shake(shake.Trauma * share, back * (shake.Kick * share));
        }

        public void Dispose() => shots.GunFired -= Felt;
    }
}
