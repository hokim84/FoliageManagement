using System.Collections.Generic;
using UnityEngine;
using PWTA.MapTool;

namespace PWTA.Game
{
    /// <summary>
    /// A planned walk over the navigation grid: asks the grid's A* for a route to a destination, smooths it into straight
    /// segments, moves a body along it, and plans again when something moves into the way. A blocked or unreachable
    /// destination falls back to the nearest open cell within 4 m of the body's own area; when there is none the request is
    /// refused and the refused point is kept for a moment (the debug tools ring it). Results go to the
    /// <see cref="StatusLine"/>.
    /// </summary>
    public sealed class RouteFollower
    {
        private const float FallbackRadius = 4;
        private const float RejectedShownSeconds = 1.5f;

        private readonly GridMotor motor;
        private readonly StatusLine status;
        private readonly List<Vector3> points = new List<Vector3>();
        // Object index version the route was last checked against (actors and object state change the grid).
        private int checkedVersion;
        private Vector3 rejectedPoint;
        private float rejectedUntil;

        public RouteFollower(GridMotor motor, StatusLine status)
        {
            this.motor = motor;
            this.status = status;
        }

        /// <summary>The route's corner points, the last one being the destination.</summary>
        public IReadOnlyList<Vector3> Points => points;
        /// <summary>The point the body is heading for.</summary>
        public int Index { get; private set; }
        public bool Active { get; private set; }
        public Vector3 Destination { get; private set; }

        /// <summary>Plans a route from <paramref name="from"/> to <paramref name="target"/>. False (and a status) when there is none.</summary>
        public bool PlanTo(Vector3 from, Vector3 target)
        {
            MapNavigationGrid grid = motor.Grid;
            if (grid == null)
                return false;
            MapNavProfile profile = motor.Profile;
            NavigationBlock block = grid.BlockAt(profile, target);
            Vector3 goal = target;
            string note = "";
            if (block != NavigationBlock.None || !grid.AreConnected(profile, from, target))
            {
                if (!grid.TryFindOpenCell(profile, target, FallbackRadius, out goal, from))
                {
                    Reject(target, block != NavigationBlock.None ? $"Destination blocked ({block})."
                        : "Destination is in an area the character cannot reach.");
                    return false;
                }
                note = block != NavigationBlock.None ? $" (clicked cell blocked: {block}; using nearest reachable cell)"
                    : " (clicked cell is in an unreachable area; using nearest reachable cell)";
            }
            if (!grid.TryFindPath(profile, from, goal, points))
            {
                Clear();
                Reject(target, "No route: the destination is not connected on the grid.");
                return false;
            }
            points[points.Count - 1] = new Vector3(goal.x, grid.SampleHeight(goal), goal.z);
            grid.Smooth(profile, from, points);
            Index = 0;
            Destination = goal;
            Active = true;
            checkedVersion = grid.ObjectsVersion;
            status.Show($"Route {Remaining(from):0.0} m, {points.Count} segments{note}", 4);
            return true;
        }

        public void Clear()
        {
            points.Clear();
            Index = 0;
            Active = false;
        }

        /// <summary>Route length left from <paramref name="from"/>, on the ground.</summary>
        public float Remaining(Vector3 from)
        {
            float total = 0;
            Vector3 previous = from;
            for (int i = Index; i < points.Count; i++)
            {
                total += Vector2.Distance(new Vector2(previous.x, previous.z), new Vector2(points[i].x, points[i].z));
                previous = points[i];
            }
            return total;
        }

        /// <summary>Where a refused destination landed, while it is still shown.</summary>
        public bool TryGetRejectedPoint(out Vector3 point)
        {
            point = rejectedPoint;
            return Time.time < rejectedUntil;
        }

        /// <summary>
        /// After a moving actor or an object change altered the grid, plans again to the same destination if the rest of the
        /// route from <paramref name="from"/> is now closed.
        /// </summary>
        public void ReplanIfBlocked(Vector3 from)
        {
            MapNavigationGrid grid = motor.Grid;
            if (grid == null || !Active || checkedVersion == grid.ObjectsVersion)
                return;
            checkedVersion = grid.ObjectsVersion;
            for (int i = Index; i < points.Count; i++)
            {
                if (!grid.CanTraverse(motor.Profile, from, points[i]))
                {
                    if (PlanTo(from, Destination))
                        status.Show("Route changed: something moved into the way.", 2);
                    return;
                }
                from = points[i];
            }
        }

        /// <summary>
        /// The ground direction (unit length) from <paramref name="from"/> to the point the body is heading for; zero when
        /// there is no route or the body is on that point.
        /// </summary>
        public Vector3 DirectionFrom(Vector3 from)
        {
            if (!Active || Index >= points.Count)
                return Vector3.zero;
            var flat = new Vector3(points[Index].x - from.x, 0, points[Index].z - from.z);
            float distance = flat.magnitude;
            return distance > 1e-4f ? flat / distance : Vector3.zero;
        }

        /// <summary>
        /// Walks <paramref name="body"/> <paramref name="distance"/> meters along the route, turning at its corners. The
        /// route ends (and the status says so) when the body arrives.
        /// </summary>
        public void Advance(Transform body, float distance)
        {
            float remaining = distance;
            while (remaining > 0 && Index < points.Count)
            {
                Vector3 position = body.position, target = points[Index];
                var flat = new Vector3(target.x - position.x, 0, target.z - position.z);
                float toTarget = flat.magnitude;
                if (toTarget <= remaining)
                {
                    body.position = new Vector3(target.x, position.y, target.z);
                    remaining -= toTarget;
                    Index++;
                }
                else
                {
                    body.position = position + flat / toTarget * remaining;
                    remaining = 0;
                }
            }
            if (Index >= points.Count)
            {
                Clear();
                status.Show("Arrived.", 2);
            }
        }

        private void Reject(Vector3 point, string message)
        {
            rejectedPoint = point;
            rejectedUntil = Time.time + RejectedShownSeconds;
            status.Show(message, 3);
        }
    }
}
