using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// "Walk over there, then act": plans the player's route to a spot within reach of a point and reports when the body
    /// arrived (or gave up). The caller acts on <see cref="Progress.Arrived"/>.
    /// </summary>
    public sealed class ApproachOrder
    {
        public enum Progress { None, Walking, Arrived, Failed }

        private readonly Player owner;
        private Vector3 point;
        private float reach;
        private bool active;

        public ApproachOrder(Player owner)
        {
            this.owner = owner;
        }

        public bool Active => active;

        /// <summary>True when the body stands within <paramref name="distance"/> of <paramref name="target"/> (ground distance).</summary>
        public bool Within(Vector3 target, float distance)
        {
            Vector3 d = target - owner.transform.position;
            return d.x * d.x + d.z * d.z <= distance * distance;
        }

        /// <summary>Starts walking toward <paramref name="target"/>. False when no route gets there.</summary>
        public bool Start(Vector3 target, float distance)
        {
            Cancel();
            Vector3 away = owner.transform.position - target;
            away.y = 0;
            Vector3 side = away.sqrMagnitude > 1e-4f ? away.normalized : -owner.transform.forward;
            if (owner.Motor == null || !owner.Motor.HasGrid || !owner.SetDestination(target + side * Mathf.Max(0.5f, distance * 0.7f)))
                return false;
            point = target;
            reach = distance;
            active = true;
            return true;
        }

        /// <summary>Called each frame while active: arrived (the route stops), still walking, or failed (the route ended short).</summary>
        public Progress Tick()
        {
            if (!active)
                return Progress.None;
            if (Within(point, reach))
            {
                active = false;
                owner.ClearRoute();
                return Progress.Arrived;
            }
            if (owner.Route == null || !owner.Route.Active)
            {
                active = false;
                return Progress.Failed;
            }
            return Progress.Walking;
        }

        /// <summary>Stops waiting (the route the player is on stays: moving by hand clears it).</summary>
        public void Cancel() => active = false;
    }
}
