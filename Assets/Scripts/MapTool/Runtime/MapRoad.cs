using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Splines;

namespace PWTA.MapTool
{
    /// <summary>Cross-section of a road surface.</summary>
    public enum MapRoadProfile
    {
        /// <summary>Level from edge to edge.</summary>
        Flat,
        /// <summary>Gently higher in the middle, as paved roads are built to shed water.</summary>
        Crowned,
        /// <summary>Dirt track: two sunken wheel ruts and a raised hump between them.</summary>
        Rutted,
        /// <summary>Street with raised curbs on both edges.</summary>
        Curbed,
        /// <summary>Causeway raised on a bank with long sloped sides.</summary>
        Embankment
    }

    /// <summary>
    /// A road laid along a spline as its own mesh above the terrain. Only the spline and the settings are saved; the
    /// mesh is rebuilt from them (and the terrain under the road) whenever either changes, so the road stays editable.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    [RequireComponent(typeof(SplineContainer), typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class MapRoad : MonoBehaviour
    {
        [SerializeField] private string id;
        [SerializeField] private Terrain terrain;
        [SerializeField] private MapRoadProfile profile = MapRoadProfile.Crowned;
        [Tooltip("Width of the road surface in meters.")]
        [SerializeField, Range(1, 30)] private float width = 4;
        [Tooltip("Height of the road surface above the highest ground under it, in meters.")]
        [SerializeField, Range(0, 2)] private float lift = 0.06f;
        [Tooltip("Width of the sloped shoulder that runs from each road edge down into the ground, in meters.")]
        [SerializeField, Range(0.2f, 10)] private float shoulder = 1.2f;
        [Tooltip("Distance in meters over which the road height is averaged, so it does not follow every bump.")]
        [SerializeField, Range(0, 40)] private float smoothing = 8;
        [Tooltip("Distance in meters between cross-sections of the mesh.")]
        [SerializeField, Range(0.25f, 4)] private float spacing = 0.75f;
        [SerializeField] private bool addCollider = true;
        [Tooltip("Terrain Layer whose textures the road material uses.")]
        [SerializeField] private TerrainLayer surface;

        private const float BuriedDepth = 0.3f;
        private const float EmbankmentRise = 0.8f;

        private struct Section
        {
            public Vector3 center;   // world XZ; Y is unused
            public Vector3 right;
            public float distance;
            public float leftHeight;  // base surface height at the left and right edges: the road banks with the ground
            public float rightHeight;

            public float Base(float across, float half) => Mathf.Lerp(leftHeight, rightHeight, Mathf.InverseLerp(-half, half, across));
        }

        private Section[] sections = Array.Empty<Section>();
        private Vector2[] shape = Array.Empty<Vector2>();
        private Bounds footprint;
        private Mesh mesh;
        private bool dirty = true;

        public string Id => string.IsNullOrEmpty(id) ? id = Guid.NewGuid().ToString("N") : id;
        public MapRoadProfile Profile => profile;
        public float Width => width;
        public float Lift => lift;
        public float Shoulder => ShoulderWidth;
        public SplineContainer Container => GetComponent<SplineContainer>();
        public float Length => sections.Length > 0 ? sections[sections.Length - 1].distance : 0;
        public Mesh Mesh => mesh;

        public TerrainLayer Surface
        {
            get => surface;
            set => surface = value;
        }

        private float HalfWidth => width * 0.5f;
        private float ShoulderWidth => profile == MapRoadProfile.Embankment ? Mathf.Max(shoulder, EmbankmentRise * 3) : shoulder;

        public void Configure(Terrain ground, MapRoadProfile roadProfile, float roadWidth, float roadLift, float roadShoulder)
        {
            if (!(roadWidth >= 1 && roadWidth <= 30))
                throw new ArgumentException("Road width must be between 1 and 30 meters.");
            if (!(roadLift >= 0 && roadLift <= 2))
                throw new ArgumentException("Road lift must be between 0 and 2 meters.");
            if (!(roadShoulder >= 0.2f && roadShoulder <= 10))
                throw new ArgumentException("Road shoulder must be between 0.2 and 10 meters.");
            terrain = ground;
            profile = roadProfile;
            width = roadWidth;
            lift = roadLift;
            shoulder = roadShoulder;
            _ = Id;
            Rebuild();
        }

        private void OnEnable()
        {
            Spline.Changed += OnSplineChanged;
            Rebuild();
        }

        private void OnDisable()
        {
            Spline.Changed -= OnSplineChanged;
        }

        private void OnDestroy()
        {
            if (mesh != null)
            {
                if (Application.isPlaying) Destroy(mesh);
                else DestroyImmediate(mesh);
            }
        }

        private void OnValidate() => dirty = true;

        private void Update()
        {
            if (transform.hasChanged)
            {
                transform.hasChanged = false;
                dirty = true;
            }
            if (dirty)
                Rebuild();
        }

        private void OnSplineChanged(Spline spline, int knot, SplineModification modification)
        {
            var container = Container;
            if (container == null)
                return;
            foreach (var item in container.Splines)
                if (item == spline)
                {
                    Rebuild();
                    return;
                }
        }

        private Terrain Ground
        {
            get
            {
                if (terrain == null)
                {
                    var root = GetComponentInParent<MapTerrainRoot>();
                    terrain = root != null ? root.Terrain : Terrain.activeTerrain;
                }
                return terrain;
            }
        }

        private float GroundHeight(Vector3 world)
        {
            var ground = Ground;
            return ground != null && ground.terrainData != null ? ground.SampleHeight(world) + ground.GetPosition().y : 0;
        }

        /// <summary>Rebuild the mesh from the spline, the settings and the terrain.</summary>
        public void Rebuild()
        {
            dirty = false;
            var container = Container;
            if (mesh == null)
                mesh = new Mesh { name = $"{name} Road", hideFlags = HideFlags.HideAndDontSave, indexFormat = IndexFormat.UInt32 };
            mesh.Clear();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            sections = Array.Empty<Section>();
            shape = Shape(profile, HalfWidth);
            if (container == null || container.Splines.Count == 0 || container.Spline.Count < 2)
            {
                UpdateCollider();
                return;
            }

            Spline spline = container.Spline;
            bool closed = spline.Closed;
            float length = container.CalculateLength();
            int count = Mathf.Clamp(Mathf.CeilToInt(length / spacing) + 1, 2, 20000);
            var list = new Section[count];
            var rawLeft = new float[count];
            var rawRight = new float[count];
            float distance = 0;
            Vector3 previous = default;
            bool level = profile == MapRoadProfile.Embankment;
            for (int i = 0; i < count; i++)
            {
                float t = closed ? (float)i / count : (float)i / (count - 1);
                container.Evaluate(t, out float3 position, out float3 tangent, out _);
                var forward = new Vector3(tangent.x, 0, tangent.z);
                forward = forward.sqrMagnitude > 1e-8f ? forward.normalized : (i > 0 ? Vector3.Cross(list[i - 1].right, Vector3.up) : Vector3.forward);
                var right = new Vector3(forward.z, 0, -forward.x);
                var center = new Vector3(position.x, 0, position.z);
                if (i > 0)
                    distance += Vector3.Distance(center, previous);
                previous = center;
                // Follow the ground's cross slope from edge to edge, raised just enough that no ground under the road
                // pokes through. A causeway (embankment) stays level across.
                float left = GroundHeight(center - right * HalfWidth), rightEdge = GroundHeight(center + right * HalfWidth);
                if (level)
                    left = rightEdge = Mathf.Max(left, rightEdge);
                float raise = 0;
                for (int k = -4; k <= 4; k++)
                {
                    float across = HalfWidth * k * 0.25f;
                    float plane = Mathf.Lerp(left, rightEdge, (k + 4) / 8f);
                    raise = Mathf.Max(raise, GroundHeight(center + right * across) - plane);
                }
                rawLeft[i] = left + raise;
                rawRight[i] = rightEdge + raise;
                list[i] = new Section { center = center, right = right, distance = distance };
            }
            // Average the edge heights along the road, but never sink below the ground under it.
            int window = Mathf.Max(0, Mathf.RoundToInt(smoothing * 0.5f / Mathf.Max(spacing, 0.01f)));
            float rise = lift + (level ? EmbankmentRise : 0);
            for (int i = 0; i < count; i++)
            {
                float sumLeft = 0, sumRight = 0;
                int n = 0;
                for (int k = -window; k <= window; k++)
                {
                    int j = closed ? (i + k + count) % count : Mathf.Clamp(i + k, 0, count - 1);
                    sumLeft += rawLeft[j];
                    sumRight += rawRight[j];
                    n++;
                }
                float catchUp = Mathf.Max(0, Mathf.Max(rawLeft[i] - sumLeft / n, rawRight[i] - sumRight / n));
                list[i].leftHeight = sumLeft / n + catchUp + rise;
                list[i].rightHeight = sumRight / n + catchUp + rise;
            }
            sections = list;
            BuildMesh(closed);
            UpdateCollider();
        }

        private void BuildMesh(bool closed)
        {
            int count = sections.Length;
            int columns = shape.Length + 2;
            float outer = HalfWidth + ShoulderWidth;
            var vertices = new Vector3[count * columns];
            var uvs = new Vector2[vertices.Length];
            Matrix4x4 toLocal = transform.worldToLocalMatrix;
            var min = new Vector3(float.MaxValue, 0, float.MaxValue);
            var max = new Vector3(float.MinValue, 0, float.MinValue);
            for (int i = 0; i < count; i++)
            {
                Section s = sections[i];
                for (int c = 0; c < columns; c++)
                {
                    float across;
                    float y;
                    if (c == 0 || c == columns - 1)
                    {
                        across = c == 0 ? -outer : outer;
                        y = GroundHeight(s.center + s.right * across) - BuriedDepth;
                    }
                    else
                    {
                        across = shape[c - 1].x;
                        y = s.Base(across, HalfWidth) + shape[c - 1].y;
                    }
                    var world = new Vector3(s.center.x, 0, s.center.z) + s.right * across;
                    world.y = y;
                    vertices[i * columns + c] = toLocal.MultiplyPoint3x4(world);
                    uvs[i * columns + c] = new Vector2(across + outer, s.distance);
                    min = Vector3.Min(min, world);
                    max = Vector3.Max(max, world);
                }
            }
            int strips = closed ? count : count - 1;
            var triangles = new int[strips * (columns - 1) * 6];
            int t = 0;
            for (int i = 0; i < strips; i++)
            {
                int a = i * columns, b = ((i + 1) % count) * columns;
                for (int c = 0; c < columns - 1; c++)
                {
                    triangles[t++] = a + c;
                    triangles[t++] = b + c;
                    triangles[t++] = a + c + 1;
                    triangles[t++] = a + c + 1;
                    triangles[t++] = b + c;
                    triangles[t++] = b + c + 1;
                }
            }
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            footprint = new Bounds((min + max) * 0.5f, max - min);
        }

        private void UpdateCollider()
        {
            var meshCollider = GetComponent<MeshCollider>();
            if (!addCollider)
            {
                if (meshCollider != null)
                    meshCollider.enabled = false;
                return;
            }
            if (meshCollider == null)
                meshCollider = gameObject.AddComponent<MeshCollider>();
            meshCollider.enabled = true;
            meshCollider.sharedMesh = null;
            if (mesh != null && mesh.vertexCount > 0)
                meshCollider.sharedMesh = mesh;
        }

        /// <summary>
        /// Surface points across the road: x = meters right of the centre line, y = height above the base. The lowest
        /// point is at the base, so nothing of the road dips below the ground it is laid on.
        /// </summary>
        public static Vector2[] Shape(MapRoadProfile profile, float half)
        {
            var points = new List<Vector2>();
            void Mirror(params Vector2[] leftHalf)
            {
                // leftHalf runs from the left edge (x = -1) to the centre (x = 0), x as a fraction of the half width.
                foreach (Vector2 p in leftHalf)
                    points.Add(new Vector2(p.x * half, p.y));
                for (int i = leftHalf.Length - 1; i >= 0; i--)
                    if (leftHalf[i].x < 0)
                        points.Add(new Vector2(-leftHalf[i].x * half, leftHalf[i].y));
            }
            switch (profile)
            {
                case MapRoadProfile.Flat:
                    Mirror(new Vector2(-1, 0), new Vector2(-0.5f, 0), new Vector2(0, 0));
                    break;
                case MapRoadProfile.Crowned:
                case MapRoadProfile.Embankment:
                {
                    // A 2% cross fall from the centre line, as paved roads are built to shed water.
                    float crown = Mathf.Min(0.02f * half, 0.08f);
                    Mirror(new Vector2(-1, 0), new Vector2(-0.66f, crown * 0.56f), new Vector2(-0.33f, crown * 0.89f), new Vector2(0, crown));
                    break;
                }
                case MapRoadProfile.Rutted:
                {
                    // Wheel ruts about 0.8 m either side of the centre (a car's track), 0.45 m wide and 0.12 m below
                    // the verges, with a grassy hump between them.
                    float rut = Mathf.Min(0.8f, half * 0.6f) / half;
                    float rutHalf = Mathf.Min(0.22f, half * 0.18f) / half;
                    Mirror(new Vector2(-1, 0.1f), new Vector2(-rut - rutHalf * 2.2f, 0.12f), new Vector2(-rut - rutHalf, 0.06f),
                        new Vector2(-rut, 0), new Vector2(-rut + rutHalf, 0.06f), new Vector2(-rut + rutHalf * 2.2f, 0.13f),
                        new Vector2(0, 0.16f));
                    break;
                }
                case MapRoadProfile.Curbed:
                {
                    float curb = Mathf.Min(0.3f, half * 0.2f) / half;
                    float crown = Mathf.Min(0.02f * half, 0.06f);
                    Mirror(new Vector2(-1, 0.15f), new Vector2(-1 + curb, 0.15f), new Vector2(-1 + curb + 0.001f, 0),
                        new Vector2(-0.5f, crown * 0.75f), new Vector2(0, crown));
                    break;
                }
            }
            return points.ToArray();
        }

        private void EnsureBuilt()
        {
            if (sections.Length == 0 || dirty)
                Rebuild();
        }

        /// <summary>
        /// Height of the road surface at a world XZ point, and how far right of the centre line it is.
        /// False when the point is not on the road surface (shoulders do not count).
        /// </summary>
        public bool TrySampleSurface(Vector2 xz, out float height, out float across)
        {
            height = 0;
            across = 0;
            EnsureBuilt();
            if (!NearestSection(xz, out Section s))
                return false;
            across = Vector2.Dot(xz - new Vector2(s.center.x, s.center.z), new Vector2(s.right.x, s.right.z));
            if (Mathf.Abs(across) > HalfWidth)
                return false;
            height = s.Base(across, HalfWidth) + ShapeHeight(across);
            return true;
        }

        /// <summary>True when a world XZ point is on the road or its shoulders, plus padding meters.</summary>
        public bool Covers(Vector2 xz, float padding = 0)
        {
            EnsureBuilt();
            float reach = HalfWidth + ShoulderWidth + padding;
            if (!NearestSection(xz, out Section s, reach))
                return false;
            var center = new Vector2(s.center.x, s.center.z);
            return (xz - center).sqrMagnitude <= reach * reach;
        }

        private float ShapeHeight(float across)
        {
            if (shape.Length == 0)
                return 0;
            if (across <= shape[0].x)
                return shape[0].y;
            for (int i = 1; i < shape.Length; i++)
                if (across <= shape[i].x)
                {
                    float span = shape[i].x - shape[i - 1].x;
                    return span < 1e-4f ? Mathf.Max(shape[i].y, shape[i - 1].y)
                        : Mathf.Lerp(shape[i - 1].y, shape[i].y, (across - shape[i - 1].x) / span);
                }
            return shape[shape.Length - 1].y;
        }

        // The closest point on the centre line polyline, with interpolated height and right vector.
        private bool NearestSection(Vector2 xz, out Section result, float reach = float.MaxValue)
        {
            result = default;
            if (sections.Length < 2)
                return false;
            if (reach < float.MaxValue)
            {
                Bounds b = footprint;
                b.Expand(new Vector3(reach * 2, 0, reach * 2));
                if (xz.x < b.min.x || xz.x > b.max.x || xz.y < b.min.z || xz.y > b.max.z)
                    return false;
            }
            float best = float.MaxValue;
            bool closed = Container != null && Container.Splines.Count > 0 && Container.Spline.Closed;
            int segments = closed ? sections.Length : sections.Length - 1;
            for (int i = 0; i < segments; i++)
            {
                Section a = sections[i], b = sections[(i + 1) % sections.Length];
                var pa = new Vector2(a.center.x, a.center.z);
                var pb = new Vector2(b.center.x, b.center.z);
                Vector2 ab = pb - pa;
                float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(xz - pa, ab) / ab.sqrMagnitude) : 0;
                float d = (xz - (pa + ab * t)).sqrMagnitude;
                if (d >= best)
                    continue;
                best = d;
                result = new Section
                {
                    center = Vector3.Lerp(a.center, b.center, t),
                    right = Vector3.Lerp(a.right, b.right, t).normalized,
                    distance = Mathf.Lerp(a.distance, b.distance, t),
                    leftHeight = Mathf.Lerp(a.leftHeight, b.leftHeight, t),
                    rightHeight = Mathf.Lerp(a.rightHeight, b.rightHeight, t)
                };
            }
            return true;
        }
    }
}
