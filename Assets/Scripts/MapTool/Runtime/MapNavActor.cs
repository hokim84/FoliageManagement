using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Keeps a moving object's outline on the map's navigation grid while it is enabled: registers it in OnEnable, calls
    /// <see cref="MapNavigation.UpdatePosition"/> after it has moved a quarter cell or turned 5 degrees, and takes it off the
    /// grid in OnDisable, which also runs when the object is destroyed or its scene unloads. Runtime only: in edit mode the
    /// grid shows the bake alone. For other classes, implement <see cref="INaviActor"/> and call UpdatePosition yourself.
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu("Map Tool/Navigation Actor")]
    public sealed class MapNavActor : MonoBehaviour, INaviActor
    {
        [Tooltip("Map whose grid this actor stands on. Empty finds the scene's MapNavigation.")]
        [SerializeField] private MapNavigation navigation;
        [Tooltip("Decides which profiles it blocks (each profile's Blocked By).")]
        [SerializeField] private MapNavKind kind = MapNavKind.Prop;
        [SerializeField] private MapNavShape shape = MapNavShape.Box;
        [Tooltip("Centre on the ground, local X and Z (scaled with the object).")]
        [SerializeField] private Vector2 center;
        [Tooltip("Box: width (X) and depth (Z). Circle: X is the diameter. Local units, scaled with the object.")]
        [SerializeField] private Vector2 size = Vector2.one;
        [Tooltip("Height above the ground, local units. Profiles step over it when it is no taller than their Max Step.")]
        [SerializeField, Min(0)] private float height = 1.5f;

        private const float MoveFraction = 0.25f;
        private const float TurnDegrees = 5f;
        private Vector3 lastPosition;
        private float lastYaw;
        private bool onGrid;
        // The index this actor is on. When it drops its runtime state (a map's object root enables after this actor did, or
        // the areas are rebaked) the actor goes back on at the next LateUpdate.
        private MapObjectIndex index;

        public MapNavKind NavKind => kind;
        public MapNavShape NavShape => shape;
        public Vector2 NavHalfExtents
        {
            get
            {
                Vector3 scale = transform.lossyScale;
                return shape == MapNavShape.Circle
                    ? new Vector2(size.x * 0.5f * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)), 0)
                    : new Vector2(size.x * 0.5f * Mathf.Abs(scale.x), size.y * 0.5f * Mathf.Abs(scale.z));
            }
        }
        public float NavHeight => height * Mathf.Abs(transform.lossyScale.y);
        public Vector3 NavPosition => transform.TransformPoint(new Vector3(center.x, 0, center.y));
        public float NavYaw => transform.eulerAngles.y;

        public MapNavigation Navigation => navigation;

        public MapNavKind Kind { get => kind; set { kind = value; Push(); } }
        public MapNavShape Shape { get => shape; set { shape = value; Push(); } }
        public Vector2 Size { get => size; set { size = Vector2.Max(value, Vector2.zero); Push(); } }
        public float Height { get => height; set { height = Mathf.Max(0, value); Push(); } }

        private void OnEnable()
        {
            if (Application.isPlaying)
                Push();
        }

        private void OnDisable()
        {
            if (onGrid && navigation != null)
                navigation.RemoveActor(this);
            onGrid = false;
            Watch(null);
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying)
                return;
            float step = navigation != null && navigation.Grid != null ? navigation.Grid.CellSize * MoveFraction : 0.1f;
            Vector3 position = NavPosition;
            float yaw = NavYaw;
            if (!onGrid || (new Vector2(position.x - lastPosition.x, position.z - lastPosition.z)).sqrMagnitude >= step * step ||
                Mathf.Abs(Mathf.DeltaAngle(yaw, lastYaw)) >= TurnDegrees)
                Push();
        }

        /// <summary>Sends the current outline to the grid now, whatever the distance moved.</summary>
        public void Push()
        {
            if (!Application.isPlaying || !isActiveAndEnabled)
                return;
            if (navigation == null)
                navigation = FindAnyObjectByType<MapNavigation>();
            if (navigation == null || navigation.Objects == null)
                return;
            navigation.UpdatePosition(this);
            Watch(navigation.Objects);
            lastPosition = NavPosition;
            lastYaw = NavYaw;
            onGrid = true;
        }

        private void Watch(MapObjectIndex objects)
        {
            if (index == objects)
                return;
            if (index != null)
                index.RuntimeReset -= OnRuntimeReset;
            index = objects;
            if (index != null)
                index.RuntimeReset += OnRuntimeReset;
        }

        private void OnRuntimeReset() => onGrid = false;

        private void OnValidate()
        {
            size = Vector2.Max(size, Vector2.zero);
            if (Application.isPlaying && onGrid)
                Push();
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.75f, 0.1f, 0.9f);
            Vector3 position = NavPosition;
            Vector2 half = NavHalfExtents;
            if (shape == MapNavShape.Circle)
            {
                const int segments = 32;
                for (int i = 0; i < segments; i++)
                {
                    float a = i * Mathf.PI * 2 / segments, b = (i + 1) * Mathf.PI * 2 / segments;
                    Gizmos.DrawLine(position + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * half.x,
                        position + new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b)) * half.x);
                }
                return;
            }
            var rotation = Quaternion.Euler(0, NavYaw, 0);
            Vector3 c0 = position + rotation * new Vector3(-half.x, 0, -half.y), c1 = position + rotation * new Vector3(-half.x, 0, half.y);
            Vector3 c2 = position + rotation * new Vector3(half.x, 0, half.y), c3 = position + rotation * new Vector3(half.x, 0, -half.y);
            Gizmos.DrawLine(c0, c1); Gizmos.DrawLine(c1, c2); Gizmos.DrawLine(c2, c3); Gizmos.DrawLine(c3, c0);
        }
    }
}
