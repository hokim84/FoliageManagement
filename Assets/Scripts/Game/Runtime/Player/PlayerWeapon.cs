using System;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The player's weapon: the weapon prefab it carries (<see cref="HeldGun"/>), the runtime <see cref="Gun"/> made from that
    /// prefab's <see cref="GunDefinition"/> and bullet prefab, and the model loaded into the body's hands. The gun works without the model
    /// (a capsule body, before Start, in tests); the model only shows it and marks the muzzle.
    /// </summary>
    public sealed class PlayerWeapon
    {
        private readonly IGunHolder holder;
        private readonly Action<float> reloadStarted;
        private Gun gun;

        /// <param name="reloadStarted">Called with the reload's length when the gun starts reloading.</param>
        public PlayerWeapon(IGunHolder holder, Action<float> reloadStarted = null)
        {
            this.holder = holder;
            this.reloadStarted = reloadStarted;
        }

        /// <summary>The weapon prefab carried (null: a default gun with no model).</summary>
        public HeldGun Prefab { get; private set; }
        /// <summary>The prefab's model in the body's hands (null until <see cref="Show"/>, and for a body that cannot hold it).</summary>
        public HeldGun Held { get; private set; }
        /// <summary>The held model's muzzle (null without one).</summary>
        public Transform Muzzle => Held != null ? Held.Muzzle : null;

        /// <summary>The gun in hand, made from the prefab's specs on first use.</summary>
        public Gun Gun
        {
            get
            {
                if (gun == null)
                {
                    gun = Prefab != null ? new Gun(Prefab.Definition, holder, Prefab.Bullet) : new Gun(null, holder);
                    if (reloadStarted != null)
                        gun.ReloadStarted += reloadStarted;
                }
                return gun;
            }
        }

        /// <summary>Carries <paramref name="prefab"/>: a fresh gun (full magazine) from its specs. Call <see cref="Show"/> to load its model.</summary>
        public void Equip(HeldGun prefab)
        {
            Prefab = prefab;
            gun = null;
            Held = null;
        }

        /// <summary>Loads the carried prefab's model into <paramref name="body"/>'s hands (again, after the body is rebuilt).</summary>
        public void Show(PlayerBody body)
        {
            Held = body != null ? body.Hold(Prefab) : null;
        }

        /// <summary>Counts down the gun's cooldown and reload, and the muzzle light.</summary>
        public void Tick(float dt)
        {
            Gun.Tick(dt);
            if (Held != null)
                Held.TickFlash(dt);
        }

        /// <summary>A shot left the gun: the muzzle lights up.</summary>
        public void Fired()
        {
            if (Held != null)
                Held.Flash();
        }

        /// <summary>Puts the muzzle light out (the player is disabled).</summary>
        public void Stop()
        {
            if (Held != null)
                Held.StopFlash();
        }
    }
}
