using System;
using UnityEngine;
using PWTA.MapTool;

namespace PWTA.Game
{
    /// <summary>A foliage shock wave's settings (see <see cref="FoliageShockwaves.Trigger"/>). A value: make a new one to change it.</summary>
    [Serializable]
    public struct FoliageShock
    {
        [SerializeField, Min(0), Tooltip("0 turns the wave off.")] private float strength;
        [SerializeField, Min(0.5f), Tooltip("Meters; the wave fades out towards this distance.")] private float radius;
        [SerializeField, Min(0.1f), Tooltip("Meters per second.")] private float speed;
        [SerializeField, Min(0.01f), Tooltip("1/s; higher settles faster.")] private float decay;
        [SerializeField, Tooltip("Meters from the muzzle tip, along the shot: x right, y up, z forward down the barrel.")]
        private Vector3 offset;

        public FoliageShock(float strength, float radius, float speed, float decay = FoliageShockwaves.DefaultDecay, Vector3 offset = default)
        {
            this.strength = strength;
            this.radius = radius;
            this.speed = speed;
            this.decay = decay;
            this.offset = offset;
        }

        /// <summary>0 turns the wave off.</summary>
        public float Strength => strength;
        public float Radius => radius;
        public float Speed => speed;
        public float Decay => decay;
        /// <summary>Meters from the muzzle tip, along the shot: x right, y up, z forward.</summary>
        public Vector3 Offset => offset;

        /// <summary>The same wave started <paramref name="newOffset"/> from the muzzle tip.</summary>
        public FoliageShock WithOffset(Vector3 newOffset) => new FoliageShock(strength, radius, speed, decay, newOffset);

        /// <summary>Where the wave starts for a shot from <paramref name="muzzle"/> along <paramref name="direction"/>.</summary>
        public Vector3 Origin(Vector3 muzzle, Vector3 direction)
        {
            if (offset == Vector3.zero || direction.sqrMagnitude < 1e-8f)
                return muzzle;
            // Straight up or down has no "right": measure the offset against world forward instead.
            Vector3 up = Mathf.Abs(Vector3.Dot(direction.normalized, Vector3.up)) > 0.999f ? Vector3.forward : Vector3.up;
            return muzzle + Quaternion.LookRotation(direction, up) * offset;
        }

        public static FoliageShock Default => new FoliageShock(FoliageShockwaves.DefaultStrength, FoliageShockwaves.DefaultRadius,
            FoliageShockwaves.DefaultSpeed);
    }

    /// <summary>
    /// A gun anyone can carry (the play tester, a turret, later an enemy): what it fires, how fast, how much it shakes the
    /// grass, how it kicks, how heavy it is and how many rounds a magazine holds. Carriers hold a runtime <see cref="Gun"/> made from it.
    /// </summary>
    [CreateAssetMenu(menuName = "Planting Day/Gun", fileName = "Gun")]
    public sealed class GunDefinition : ScriptableObject
    {
        /// <summary>Move speed lost per kilogram (a 4 kg gun leaves 84%).</summary>
        public const float MoveLossPerKg = 0.04f;
        /// <summary>Slowest move speed a heavy gun leaves.</summary>
        public const float MinMoveFactor = 0.4f;
        /// <summary>Turn speed is divided by 1 + weight × this (4 kg: 83%, 15 kg: 57%).</summary>
        public const float TurnLossPerKg = 0.05f;

        [Header("1. Ammunition")]
        [SerializeField, Tooltip("What it fires. Empty: a default 1-damage bullet.")]
        private ProjectileDefinition projectile;

        [Header("2. Rate of fire")]
        [SerializeField, Min(1), Tooltip("Rounds per minute while the trigger is held.")]
        private float roundsPerMinute = 500;

        [Header("3. Foliage shock wave per shot")]
        [SerializeField, Tooltip("Started at the muzzle tip (moved by its offset) on every shot.")]
        private FoliageShock fireShock = FoliageShock.Default;

        [Header("4. Recoil")]
        [SerializeField, Min(0), Tooltip("Meters per second each shot pushes the shooter back (fixed turrets ignore it).")]
        private float kickback = 0.35f;

        [Header("5. Weight")]
        [SerializeField, Min(0), Tooltip("Kilograms. Heavier guns slow the carrier's walking and turning.")]
        private float weight = 4;

        [Header("6. Magazine")]
        [SerializeField, Min(0), Tooltip("Rounds per magazine. 0: never runs dry (no reloading).")]
        private int magazineSize;
        [SerializeField, Min(0.05f), Tooltip("Seconds a reload takes; the reload animation is played to fit.")]
        private float reloadSeconds = 2.2f;

        [NonSerialized] private ProjectileDefinition fallback;

        public float RoundsPerMinute { get => roundsPerMinute; internal set => roundsPerMinute = value; }
        /// <summary>The foliage wave each shot starts at the muzzle tip.</summary>
        public FoliageShock FireShock { get => fireShock; internal set => fireShock = value; }
        /// <summary>Meters per second each shot pushes the shooter back.</summary>
        public float Kickback { get => kickback; internal set => kickback = value; }
        /// <summary>Kilograms.</summary>
        public float Weight { get => weight; internal set => weight = value; }
        /// <summary>Rounds per magazine (0: never runs dry).</summary>
        public int MagazineSize { get => magazineSize; internal set => magazineSize = value; }
        /// <summary>Seconds a reload takes.</summary>
        public float ReloadSeconds { get => reloadSeconds; internal set => reloadSeconds = value; }

        /// <summary>True when the gun has a magazine to reload.</summary>
        public bool UsesMagazine => magazineSize > 0;
        /// <summary>Seconds between shots.</summary>
        public float Interval => 60f / Mathf.Max(1, roundsPerMinute);
        /// <summary>The projectile, or a default one when none is set. Setup code may set it (null: the default).</summary>
        public ProjectileDefinition Projectile
        {
            get => projectile != null ? projectile : fallback != null ? fallback : fallback = ProjectileDefinition.CreateDefault();
            internal set => projectile = value;
        }
        /// <summary>Multiplier on the carrier's walking speed.</summary>
        public float MoveSpeedFactor => Mathf.Clamp(1 - weight * MoveLossPerKg, MinMoveFactor, 1);
        /// <summary>Multiplier on how fast the carrier (or a turret head) turns to aim.</summary>
        public float TurnSpeedFactor => 1 / (1 + weight * TurnLossPerKg);

        /// <summary>A runtime gun with the defaults above, for carriers without an asset (not saved).</summary>
        public static GunDefinition CreateDefault()
        {
            var gun = CreateInstance<GunDefinition>();
            gun.name = "Default Gun";
            gun.hideFlags = HideFlags.DontSave;
            return gun;
        }
    }
}
