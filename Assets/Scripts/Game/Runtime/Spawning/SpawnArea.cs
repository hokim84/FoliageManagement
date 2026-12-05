using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A rectangle on the ground where a spawn point puts its monsters: <see cref="Size"/> meters (x across, y along its
    /// forward) round <see cref="Center"/>, turned by <see cref="Yaw"/>. A value: the spawn point and its gizmo both use it.
    /// </summary>
    public readonly struct SpawnArea
    {
        public SpawnArea(Vector3 center, Vector2 size, float yaw)
        {
            Center = center;
            Size = new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y));
            Yaw = yaw;
        }

        public Vector3 Center { get; }
        /// <summary>Meters: x across, y along the area's forward.</summary>
        public Vector2 Size { get; }
        /// <summary>Compass yaw of the area's forward.</summary>
        public float Yaw { get; }
        public Quaternion Rotation => Quaternion.Euler(0, Yaw, 0);

        /// <summary>
        /// The point at (<paramref name="u"/>, <paramref name="v"/>) across the area, each 0..1: (0, 0) the back-left corner,
        /// (1, 1) the front-right. At the centre's height.
        /// </summary>
        public Vector3 Point(float u, float v) =>
            Center + Rotation * new Vector3((u - 0.5f) * Size.x, 0, (v - 0.5f) * Size.y);

        /// <summary>Corner 0..3, going round: back-left, back-right, front-right, front-left.</summary>
        public Vector3 Corner(int index) => Point(index == 1 || index == 2 ? 1 : 0, index >= 2 ? 1 : 0);

        /// <summary>True when <paramref name="world"/> lies over the area (its height is ignored).</summary>
        public bool Contains(Vector3 world, float margin = 1e-3f)
        {
            Vector3 local = Quaternion.Inverse(Rotation) * (world - Center);
            return Mathf.Abs(local.x) <= Size.x * 0.5f + margin && Mathf.Abs(local.z) <= Size.y * 0.5f + margin;
        }
    }
}
