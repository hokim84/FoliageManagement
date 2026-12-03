using System;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A <see cref="GunDefinition"/> in someone's hands: its cooldown and magazine. Call <see cref="Tick"/> every frame and
    /// <see cref="TryFire"/> while the trigger is held; it keeps the rate of fire, hands the round to
    /// <see cref="ProjectileManager"/> (straight along the aim: guns do not scatter) and pushes the holder back. A gun with
    /// a magazine counts its rounds, reloads by itself when it runs dry (or on <see cref="StartReload"/>), and cannot fire
    /// while reloading.
    /// </summary>
    public sealed class Gun
    {
        private float cooldown;
        private float reloadLeft;

        public Gun(GunDefinition definition, IGunHolder holder)
        {
            Definition = definition != null ? definition : GunDefinition.CreateDefault();
            Holder = holder;
            Ammo = Definition.MagazineSize;
        }

        public GunDefinition Definition { get; }
        public IGunHolder Holder { get; }
        public ProjectileDefinition Projectile => Definition.Projectile;
        public int Shots { get; private set; }
        /// <summary>Rounds left in the magazine (0 for a gun without one).</summary>
        public int Ammo { get; private set; }
        public bool Reloading => reloadLeft > 0;
        /// <summary>0 when a reload starts, 1 when it is done (1 while not reloading).</summary>
        public float ReloadProgress => Reloading ? 1 - reloadLeft / Mathf.Max(0.05f, Definition.ReloadSeconds) : 1;
        /// <summary>True when the cooldown since the last shot has passed and the gun is not reloading.</summary>
        public bool Ready => cooldown <= 0 && !Reloading;
        public float MoveSpeedFactor => Definition.MoveSpeedFactor;
        public float TurnSpeedFactor => Definition.TurnSpeedFactor;
        /// <summary>A reload began; its length in seconds (the carrier plays its reload animation to fit).</summary>
        public event Action<float> ReloadStarted;
        /// <summary>The magazine is full again.</summary>
        public event Action ReloadFinished;

        /// <summary>Counts down the cooldown and any reload.</summary>
        public void Tick(float dt)
        {
            // Overshoot of up to one frame carries into the next shot, so held fire keeps the rate between frames; more
            // would bank shots while the trigger is up.
            cooldown = Mathf.Max(cooldown - dt, -dt);
            if (!Reloading)
                return;
            reloadLeft -= dt;
            if (reloadLeft > 0)
                return;
            reloadLeft = 0;
            Ammo = Definition.MagazineSize;
            ReloadFinished?.Invoke();
        }

        /// <summary>
        /// Starts a reload. False for a gun without a magazine, one already reloading, or a full magazine.
        /// </summary>
        public bool StartReload()
        {
            if (!Definition.UsesMagazine || Reloading || Ammo >= Definition.MagazineSize)
                return false;
            float seconds = Mathf.Max(0.05f, Definition.ReloadSeconds);
            reloadLeft = seconds;
            ReloadStarted?.Invoke(seconds);
            return true;
        }

        /// <summary>
        /// Fires one round from <paramref name="muzzle"/> along <paramref name="aim"/> (a direction) when the gun is ready,
        /// and pushes the holder back. False while the gun is cooling down or reloading, or without a world to fly the
        /// round. An empty magazine starts a reload instead.
        /// </summary>
        public bool TryFire(GameWorld world, Vector3 muzzle, Vector3 aim)
        {
            if (world == null || world.IsShutDown || !Ready || aim.sqrMagnitude < 1e-8f)
                return false;
            if (Definition.UsesMagazine && Ammo <= 0)
            {
                StartReload();
                return false;
            }
            Vector3 direction = aim.normalized;
            world.Projectiles.Fire(this, muzzle, direction);
            Shots++;
            cooldown += Definition.Interval;
            if (cooldown <= 0) // a long pause must not bank shots
                cooldown = Definition.Interval;
            var back = new Vector3(-direction.x, 0, -direction.z);
            if (Definition.Kickback > 0 && back.sqrMagnitude > 1e-6f)
                Holder?.ApplyRecoil(back.normalized * Definition.Kickback);
            if (Definition.UsesMagazine && --Ammo == 0)
                StartReload(); // the last round: reload straight away
            return true;
        }
    }
}
