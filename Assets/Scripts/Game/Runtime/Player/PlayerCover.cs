using System;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>How the player takes cover behind low walls (the Player's inspector).</summary>
    [Serializable]
    public sealed class CoverSettings
    {
        [SerializeField, Min(0), Tooltip("Meters from the body's centre to a wall's side within which it takes cover.")]
        private float reach = 1;
        [SerializeField, Range(0, 1), Tooltip("Leaves cover when the move direction · the wall's normal (out of the wall) reaches this: "
            + "0 along the wall, 1 straight away. 0.5 is 30° or more off the wall.")]
        private float leaveDot = 0.5f;
        [SerializeField, Min(0), Tooltip("m/s asked of the crouch walk along the wall. The crouch walks' root motion sets the pace; "
            + "at their own speed (1.97) they play alone, slower mixes in the crouch idle.")]
        private float shuffleSpeed = 1.97f;
        [SerializeField, Range(0, 90), Tooltip("Degrees the left crouch walk travels forward of straight left (Walk Crouching "
            + "Forward Left: 45). Walking left along the wall the body turns that far toward the walk, so its steps run along the wall.")]
        private float leftWalkTravel = 45;
        [SerializeField, Min(0), Tooltip("Seconds from pulling the trigger in cover to the first shot (the body stands up).")]
        private float raiseSeconds = 0.2f;
        [SerializeField, Min(0), Tooltip("Seconds after the trigger is let go before the body crouches again.")]
        private float lowerDelay = 0.6f;
        [SerializeField, Min(0.1f), Tooltip("Height of the body's middle while crouched (where enemies aim).")]
        private float crouchCenterHeight = 0.55f;

        public float Reach { get => reach; internal set => reach = value; }
        public float LeaveDot { get => leaveDot; internal set => leaveDot = value; }
        public float ShuffleSpeed { get => shuffleSpeed; internal set => shuffleSpeed = value; }
        public float LeftWalkTravel { get => leftWalkTravel; internal set => leftWalkTravel = value; }
        public float RaiseSeconds { get => raiseSeconds; internal set => raiseSeconds = value; }
        public float LowerDelay { get => lowerDelay; internal set => lowerDelay = value; }
        public float CrouchCenterHeight => crouchCenterHeight;
    }

    /// <summary>
    /// The player's cover: whether it is crouched behind a wall, standing up to shoot over it, or free. Each frame
    /// <see cref="Tick"/> gets the nearest wall (if any is within reach), the way the player wants to move and the trigger;
    /// <see cref="Steer"/> then turns the wanted velocity into a shuffle along the wall while in cover.
    /// <list type="bullet">
    /// <item>Near a wall it takes cover, unless it is moving away from the wall: the move direction · the wall's normal at
    /// <see cref="CoverSettings.LeaveDot"/> or more. Then it stands and walks off; the same test keeps it from snapping back
    /// while it leaves.</item>
    /// <item>Crouched, it faces the wall (<see cref="FacingYaw"/>), so a walk along it is sideways: right is the right crouch
    /// walk; walking left it turns <see cref="CoverSettings.LeftWalkTravel"/> toward the walk, since the left crouch walk
    /// goes forward-left.</item>
    /// <item>In cover the trigger stands it up; it can shoot once it has been up <see cref="CoverSettings.RaiseSeconds"/>
    /// (its muzzle is then over the wall), and crouches again <see cref="CoverSettings.LowerDelay"/> after the trigger is
    /// let go.</item>
    /// <item>Rolling and walking a route leave cover.</item>
    /// </list>
    /// </summary>
    public sealed class PlayerCover
    {
        private readonly CoverSettings settings;
        private bool inCover, raised;
        private CoverSpot spot;
        private float raisedFor, lowerIn;
        // −1 walking left along the wall (as the body faces it), +1 right, 0 still.
        private int shuffle;

        public PlayerCover(CoverSettings settings) => this.settings = settings ?? new CoverSettings();

        public CoverSettings Settings => settings;
        /// <summary>True while the body keeps to a wall (crouched, or up to shoot).</summary>
        public bool InCover => inCover;
        /// <summary>True while it hides behind the wall (in cover and not up to shoot).</summary>
        public bool Crouched => inCover && !raised;
        /// <summary>True when a shot may leave: out of cover, or up long enough to clear the wall.</summary>
        public bool ReadyToFire => !inCover || (raised && raisedFor >= settings.RaiseSeconds);
        /// <summary>The wall side it keeps to (valid while <see cref="InCover"/>).</summary>
        public CoverSpot Spot => spot;
        /// <summary>
        /// Compass yaw the crouched body faces (valid while <see cref="InCover"/>): the wall, turned toward a walk to the left
        /// by <see cref="CoverSettings.LeftWalkTravel"/>.
        /// </summary>
        public float FacingYaw =>
            Mathf.Atan2(-spot.Normal.x, -spot.Normal.z) * Mathf.Rad2Deg - (shuffle < 0 ? settings.LeftWalkTravel : 0);

        /// <summary>
        /// One frame: <paramref name="near"/> is the nearest wall within reach (null for none), <paramref name="wish"/> the
        /// velocity the body wants, <paramref name="trigger"/> whether the trigger is held, <paramref name="blocked"/> true
        /// while something else moves the body (a roll, a route).
        /// </summary>
        public void Tick(CoverSpot? near, Vector3 wish, bool trigger, bool blocked, float dt)
        {
            if (blocked || !near.HasValue || Leaving(near.Value, wish))
            {
                Leave();
                return;
            }
            inCover = true;
            spot = near.Value;
            // The spot's tangent runs to the right of a body facing the wall.
            float along = Vector3.Dot(new Vector3(wish.x, 0, wish.z), spot.Tangent);
            shuffle = Mathf.Abs(along) < 1e-4f ? 0 : (int)Mathf.Sign(along);
            if (trigger)
            {
                raised = true;
                raisedFor += dt;
                lowerIn = settings.LowerDelay;
            }
            else if (raised)
            {
                lowerIn -= dt;
                if (lowerIn <= 0)
                {
                    raised = false;
                    raisedFor = 0;
                }
            }
        }

        /// <summary>
        /// The velocity to move at: in cover, the wanted velocity's part along the wall at the shuffle speed (pushing into
        /// the wall goes nowhere); out of cover, the wanted velocity.
        /// </summary>
        public Vector3 Steer(Vector3 wish)
        {
            if (!inCover)
                return wish;
            Vector3 tangent = spot.Tangent;
            float along = Vector3.Dot(new Vector3(wish.x, 0, wish.z), tangent);
            if (Mathf.Abs(along) < 1e-4f)
                return Vector3.zero;
            return tangent * (Mathf.Sign(along) * settings.ShuffleSpeed);
        }

        /// <summary>Out of cover at once (for example after a teleport).</summary>
        public void Leave()
        {
            inCover = raised = false;
            raisedFor = lowerIn = 0;
            shuffle = 0;
        }

        // Moving away from the wall: the move direction · the wall's normal (0 along the side, 1 straight out, below 0 into it)
        // reaches the leave threshold.
        private bool Leaving(in CoverSpot wall, Vector3 wish)
        {
            wish.y = 0;
            if (wish.sqrMagnitude < 1e-6f)
                return false;
            return Vector3.Dot(wish.normalized, wall.Normal) >= settings.LeaveDot;
        }
    }
}
