using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Where a body can take cover against a wall: the nearest point of the wall's side and which way is out.</summary>
    public readonly struct CoverSpot
    {
        public CoverSpot(Vector3 point, Vector3 normal, float distance, float top)
        {
            Point = point;
            Normal = normal;
            Distance = distance;
            Top = top;
        }

        /// <summary>The nearest point of the wall's side, at the wall's foot.</summary>
        public Vector3 Point { get; }
        /// <summary>Unit, on the ground: out of the wall, toward the body.</summary>
        public Vector3 Normal { get; }
        /// <summary>Meters on the ground from the body to <see cref="Point"/>.</summary>
        public float Distance { get; }
        /// <summary>World height of the wall's top.</summary>
        public float Top { get; }
        /// <summary>Unit, on the ground: along the wall's side.</summary>
        public Vector3 Tangent => new Vector3(-Normal.z, 0, Normal.x);
    }

    /// <summary>
    /// A wall's outline on the ground: a rectangle turned by a yaw, with a top height. It finds the side nearest a point
    /// (<see cref="Nearest"/>). Plain math, so tests need no colliders.
    /// </summary>
    public readonly struct CoverBox
    {
        private readonly Vector3 center;
        private readonly Vector2 half;
        private readonly Quaternion rotation;
        private readonly float top;

        /// <param name="center">Middle of the outline on the ground (its height is ignored).</param>
        /// <param name="halfExtents">Half width (local X) and half depth (local Z).</param>
        /// <param name="yaw">Compass yaw of the wall's local Z.</param>
        /// <param name="top">World height of the wall's top.</param>
        public CoverBox(Vector3 center, Vector2 halfExtents, float yaw, float top)
        {
            this.center = center;
            half = new Vector2(Mathf.Abs(halfExtents.x), Mathf.Abs(halfExtents.y));
            rotation = Quaternion.Euler(0, yaw, 0);
            this.top = top;
        }

        public float Top => top;

        /// <summary>
        /// The side of the outline nearest <paramref name="feet"/> on the ground. A point inside the outline is pushed out of
        /// its nearest side.
        /// </summary>
        public CoverSpot Nearest(Vector3 feet)
        {
            Vector3 offset = feet - center;
            offset.y = 0;
            Vector3 local = Quaternion.Inverse(rotation) * offset;
            var clamped = new Vector3(Mathf.Clamp(local.x, -half.x, half.x), 0, Mathf.Clamp(local.z, -half.y, half.y));
            Vector3 normal;
            float distance;
            if (Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.z) <= half.y)
            {
                // Inside: out of the nearest side.
                float toX = half.x - Mathf.Abs(local.x), toZ = half.y - Mathf.Abs(local.z);
                if (toX < toZ)
                {
                    normal = new Vector3(Mathf.Sign(local.x), 0, 0);
                    clamped.x = half.x * normal.x;
                }
                else
                {
                    normal = new Vector3(0, 0, Mathf.Sign(local.z));
                    clamped.z = half.y * normal.z;
                }
                distance = 0;
            }
            else
            {
                Vector3 away = local - clamped;
                distance = away.magnitude;
                // At a corner the side the body is further out from wins, so the normal is always a side's.
                normal = Mathf.Abs(away.x) >= Mathf.Abs(away.z)
                    ? new Vector3(Mathf.Sign(away.x), 0, 0)
                    : new Vector3(0, 0, Mathf.Sign(away.z));
            }
            Vector3 point = center + rotation * clamped;
            point.y = feet.y;
            return new CoverSpot(point, rotation * normal, distance, top);
        }
    }
}
