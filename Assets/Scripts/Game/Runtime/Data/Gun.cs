using System;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A <see cref="GunDefinition"/> in someone's hands, firing a bullet prefab (<see cref="BulletModel"/>): its cooldown
    /// and magazine. Call <see cref="Tick"/> every frame and
    /// <see cref="TryFire"/> while the trigger is held; it keeps the rate of fire, hands the round to
    /// <see cref="ProjectileManager"/> (within <see cref="GunDefinition.Spread"/> degrees of the aim). A gun with
    /// a magazine counts its rounds, reloads by itself when it runs dry (or on <see cref="StartReload"/>), and cannot fire
    /// while reloading.
    /// </summary>
    public sealed class Gun
    {
        private float cooldown;
        private float reloadLeft;
        private readonly System.Random random;
        private ProjectileDefinition fallback;

        /// <param name="bullet">The bullet prefab it fires (null: the world's default bullet).</param>
        /// <param name="seed">Seeds the rounds' scatter (tests); none: a different pattern each gun.</param>
        public Gun(GunDefinition definition, IGunHolder holder, BulletModel bullet = null, int? seed = null)
        {
            Definition = definition != null ? definition : GunDefinition.CreateDefault();
            Holder = holder;
            Bullet = bullet;
            Ammo = Definition.MagazineSize;
            random = seed.HasValue ? new System.Random(seed.Value) : new System.Random();
        }

        public GunDefinition Definition { get; }
        public IGunHolder Holder { get; }
        /// <summary>The bullet prefab it fires (null: the world's default bullet).</summary>
        public BulletModel Bullet { get; }
        /// <summary>The specs of the rounds it fires: range, speed, damage (a default round without a bullet prefab).</summary>
        public ProjectileDefinition Projectile => Bullet != null ? Bullet.Definition :
            fallback != null ? fallback : fallback = ProjectileDefinition.CreateDefault();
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
        /// Fires one round from <paramref name="muzzle"/> along <paramref name="aim"/> (a direction, scattered by the gun's
        /// spread) when the gun is ready. False while the gun is cooling down or reloading, or without a world to fly the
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
            Vector3 direction = Scatter(aim.normalized, Definition.Spread, (float)random.NextDouble(), (float)random.NextDouble());
            world.Projectiles.Fire(this, muzzle, direction);
            Shots++;
            cooldown += Definition.Interval;
            if (cooldown <= 0) // a long pause must not bank shots
                cooldown = Definition.Interval;
            if (Definition.UsesMagazine && --Ammo == 0)
                StartReload(); // the last round: reload straight away
            return true;
        }

        /// <summary>
        /// <paramref name="direction"/> (unit) turned off itself by up to <paramref name="spreadDegrees"/>: <paramref name="u"/>
        /// (0..1) sets how far, spread evenly over the cone's disc, and <paramref name="v"/> (0..1) which way round.
        /// </summary>
        internal static Vector3 Scatter(Vector3 direction, float spreadDegrees, float u, float v)
        {
            if (spreadDegrees <= 0)
                return direction;
            Vector3 side = Vector3.Cross(direction, Vector3.up);
            if (side.sqrMagnitude < 1e-6f)
                side = Vector3.Cross(direction, Vector3.right);
            float off = spreadDegrees * Mathf.Sqrt(Mathf.Clamp01(u));
            Quaternion turn = Quaternion.AngleAxis(360 * v, direction) * Quaternion.AngleAxis(off, side.normalized);
            return (turn * direction).normalized;
        }
    }
}
