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
        [SerializeField, Min(0), Tooltip("Seconds plants stay leaning after a shot. Set it longer than the time between shots and "
            + "the grass stays down while the gun keeps firing, then springs back once it stops. 0: every shot sways it on its own.")]
        private float hold;

        public FoliageShock(float strength, float radius, float speed, float decay = FoliageShockwaves.DefaultDecay,
            Vector3 offset = default, float hold = 0)
        {
            this.strength = strength;
            this.radius = radius;
            this.speed = speed;
            this.decay = decay;
            this.offset = offset;
            this.hold = hold;
        }

        /// <summary>0 turns the wave off.</summary>
        public float Strength => strength;
        public float Radius => radius;
        public float Speed => speed;
        public float Decay => decay;
        /// <summary>Meters from the muzzle tip, along the shot: x right, y up, z forward.</summary>
        public Vector3 Offset => offset;
        /// <summary>Seconds plants stay leaning after a shot; shots closer together keep them down (0: no hold).</summary>
        public float Hold => hold;

        /// <summary>The same wave started <paramref name="newOffset"/> from the muzzle tip.</summary>
        public FoliageShock WithOffset(Vector3 newOffset) => new FoliageShock(strength, radius, speed, decay, newOffset, hold);
        /// <summary>The same wave holding plants <paramref name="seconds"/> after each shot.</summary>
        public FoliageShock WithHold(float seconds) => new FoliageShock(strength, radius, speed, decay, offset, seconds);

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
    /// A gun anyone can carry (the player, a turret, an enemy): how fast it fires, how much it shakes the grass, how it kicks
    /// the player's aim, how far its rounds scatter, how heavy it is and how many rounds a magazine holds. What it fires is
    /// the carrier's choice of bullet prefab (<see cref="BulletModel"/>). Carriers hold a runtime <see cref="Gun"/> made from it.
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

        [Header("1. Rate of fire")]
        [SerializeField, Min(1), Tooltip("Rounds per minute while the trigger is held.")]
        private float roundsPerMinute = 500;

        [Header("2. Foliage shock wave per shot")]
        [SerializeField, Tooltip("Started at the muzzle tip (moved by its offset) on every shot.")]
        private FoliageShock fireShock = FoliageShock.Default;
        [SerializeField, Tooltip("The procedural grass wave each shot starts at the same spot. Its hold keeps the grass down while the "
            + "gun keeps firing (set it longer than the time between shots); strength 0 turns it off.")]
        private GrassShockSettings fireGrassShock = new GrassShockSettings(0.7f, 24, 0.8f, 3, 0.15f);
        [SerializeField, Tooltip("The ring of bent air each shot pushes out of the muzzle (screen distortion). Strength 0 turns it off.")]
        private MuzzleDistortionSettings fireDistortion = MuzzleDistortionSettings.Default;

        [Header("3. Recoil and spread")]
        [SerializeField, Min(0), Tooltip("Screen heights each shot kicks the player's aim sideways across the line of fire (0.015 "
            + "is about 16 px at 1080p), to a random side; it settles back. Turrets and enemies do not use it.")]
        private float aimKick = 0.015f;
        [SerializeField, Range(0, 30), Tooltip("Degrees: each round leaves up to this far off the aim, anywhere round it (a cone). "
            + "0: straight along the aim.")]
        private float spread;
        [SerializeField, Tooltip("How hard each shot shakes the camera of a player at the gun (the shooter) or near it, fading "
            + "with distance. Trauma 0 turns it off.")]
        private RecoilShakeSettings recoilShake = RecoilShakeSettings.Default;

        [Header("4. Weight")]
        [SerializeField, Min(0), Tooltip("Kilograms. Heavier guns slow the carrier's walking and turning.")]
        private float weight = 4;

        [Header("5. Magazine")]
        [SerializeField, Min(0), Tooltip("Rounds per magazine. 0: never runs dry (no reloading).")]
        private int magazineSize;
        [SerializeField, Min(0.05f), Tooltip("Seconds a reload takes; the reload animation is played to fit.")]
        private float reloadSeconds = 1f;

        public float RoundsPerMinute { get => roundsPerMinute; internal set => roundsPerMinute = value; }
        /// <summary>The foliage wave each shot starts at the muzzle tip.</summary>
        public FoliageShock FireShock { get => fireShock; internal set => fireShock = value; }
        /// <summary>The procedural grass wave each shot starts where <see cref="FireShock"/> starts.</summary>
        public GrassShockSettings FireGrassShock { get => fireGrassShock; internal set => fireGrassShock = value; }
        /// <summary>The muzzle shock each shot shows (<see cref="EffectManager.MuzzleShock"/>).</summary>
        public MuzzleDistortionSettings FireDistortion { get => fireDistortion; internal set => fireDistortion = value; }
        /// <summary>Screen heights each shot kicks the player's aim across the line of fire (see <see cref="AimSway.Kick"/>).</summary>
        public float AimKick { get => aimKick; internal set => aimKick = value; }
        /// <summary>Degrees each round may leave off the aim (the cone's half angle; 0: straight).</summary>
        public float Spread { get => spread; internal set => spread = Mathf.Clamp(value, 0, 30); }
        /// <summary>How each shot shakes nearby players' cameras (<see cref="RecoilShakeListener"/>).</summary>
        public RecoilShakeSettings RecoilShake { get => recoilShake; internal set => recoilShake = value; }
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
