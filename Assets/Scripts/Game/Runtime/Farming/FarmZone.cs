using PWTA.MapTool;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A scene-authored farmable area on the ground. Place via GameObject → Planting Day → Farm Zone and resize with the
    /// Scene view handle. When one or more <see cref="FarmZone"/>s exist in a scene, only tiles inside a zone are farmable.
    /// Objects matching <see cref="ClearableKinds"/> inside the zone can be cleared during land reclamation.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FarmZone : MonoBehaviour
    {
        public const MapNavKind DefaultClearableKinds = MapNavKind.Tree | MapNavKind.Rock | MapNavKind.Bush | MapNavKind.Prop;

        [SerializeField, Tooltip("Width (X) and depth (Z) of the farmable rectangle in meters.")]
        private Vector2 size = new Vector2(12f, 12f);
        [SerializeField, Tooltip("Grid-indexed object kinds that can be cleared when reclaiming tiles inside this zone.")]
        private MapNavKind clearableKinds = DefaultClearableKinds;

        public Vector2 Size
        {
            get => new Vector2(Mathf.Max(1f, Mathf.Abs(size.x)), Mathf.Max(1f, Mathf.Abs(size.y)));
            internal set => size = new Vector2(Mathf.Max(1f, Mathf.Abs(value.x)), Mathf.Max(1f, Mathf.Abs(value.y)));
        }

        public MapNavKind ClearableKinds
        {
            get => clearableKinds;
            internal set => clearableKinds = value;
        }

        /// <summary>The rotated rectangle on the ground (reusing <see cref="SpawnArea"/> geometry).</summary>
        public SpawnArea Area => new SpawnArea(transform.position, Size, transform.eulerAngles.y);

        public bool Contains(Vector3 world, float margin = 1e-3f) => Area.Contains(world, margin);

        private void OnEnable()
        {
            if (Application.isPlaying)
                GameWorld.Find()?.Farm?.RegisterZone(this);
        }

        private void OnDisable()
        {
            if (Application.isPlaying)
                GameWorld.Find()?.Farm?.UnregisterZone(this);
        }
    }
}
