using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Where a shooter on <see cref="Team"/> aims, from a ray (the mouse cursor) or a world point: an enemy's middle when the
    /// ray hits a hostile <see cref="ITarget"/>, the ground hit raised by <see cref="GroundAimHeight"/> (so shots fly level
    /// instead of into the ground), or far along the ray when it hits nothing. There is no aim without a ray, or when the
    /// point is right at the shooter.
    /// </summary>
    public sealed class PlayerAim
    {
        /// <summary>Meters a ground aim point is raised: about a monster's middle.</summary>
        public const float GroundAimHeight = 0.5f;
        // Closer than this (on the ground) to the shooter, a point gives no direction.
        private const float MinDistance = 0.5f;

        public PlayerAim(Team team) => Team = team;

        public Team Team { get; }
        public bool HasAim { get; private set; }
        public Vector3 Point { get; private set; }
        /// <summary>Compass yaw from the shooter to <see cref="Point"/>.</summary>
        public float Yaw { get; private set; }
        /// <summary>The enemy under the ray, or null.</summary>
        public ITarget Target { get; private set; }

        /// <summary>
        /// Aims along <paramref name="ray"/> from a shooter at <paramref name="origin"/>; with nothing under the ray, at
        /// <paramref name="reach"/> meters past the shooter along it. No ray: no aim.
        /// </summary>
        public void Update(Ray? ray, Vector3 origin, float reach)
        {
            HasAim = false;
            Target = null;
            if (!ray.HasValue)
                return;
            Ray cursor = ray.Value;
            Vector3 point;
            if (Physics.Raycast(cursor, out RaycastHit hit, 2000, ~0, QueryTriggerInteraction.Ignore))
            {
                Target = Targets.EnemyAt(hit.collider, Team);
                point = Target != null ? Target.Center : hit.point + Vector3.up * GroundAimHeight;
            }
            else
                point = cursor.GetPoint(Vector3.Distance(cursor.origin, origin) + reach);
            SetPoint(point, origin);
        }

        /// <summary>Aims at <paramref name="world"/> from <paramref name="origin"/> (for tests and automation).</summary>
        public void AimAt(Vector3 world, Vector3 origin)
        {
            Target = null;
            SetPoint(world, origin);
        }

        private void SetPoint(Vector3 point, Vector3 origin)
        {
            Point = point;
            var flat = new Vector3(point.x - origin.x, 0, point.z - origin.z);
            HasAim = flat.sqrMagnitude >= MinDistance * MinDistance;
            if (HasAim)
                Yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        }
    }
}
