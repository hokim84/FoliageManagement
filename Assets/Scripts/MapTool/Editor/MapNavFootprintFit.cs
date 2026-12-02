using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Fits a navigation outline to a prefab: the part of its colliders (or, without colliders, its coarsest LOD mesh)
    /// between two heights, projected on the ground, wrapped in the smaller of a rotated box and a circle.
    /// </summary>
    public static class MapNavFootprintFit
    {
        /// <summary>Above this height (meters, at scale 1) nothing matters to a mover on the ground.</summary>
        public const float DefaultTop = 2.5f;
        private const float MinimumHalf = 0.05f;

        /// <summary>Triangles of a prefab in its root's local space.</summary>
        public sealed class Geometry
        {
            public readonly List<Vector3> vertices = new List<Vector3>();
            public readonly List<int> triangles = new List<int>();
            public bool fromColliders;
            /// <summary>Highest point, local Y.</summary>
            public float top = float.NegativeInfinity;
            /// <summary>Axis-aligned box around every vertex, local space.</summary>
            public Bounds bounds;
            public bool IsEmpty => triangles.Count == 0;

            public void Add(Vector3[] points, int[] indices, Matrix4x4 matrix)
            {
                int start = vertices.Count;
                foreach (var point in points)
                {
                    var local = matrix.MultiplyPoint3x4(point);
                    if (vertices.Count == 0)
                        bounds = new Bounds(local, Vector3.zero);
                    else
                        bounds.Encapsulate(local);
                    vertices.Add(local);
                    top = Mathf.Max(top, local.y);
                }
                foreach (int index in indices)
                    triangles.Add(start + index);
            }
        }

        /// <summary>Colliders that stop movement: not triggers, not terrain.</summary>
        public static Collider[] SolidColliders(GameObject prefab) =>
            Array.FindAll(prefab.GetComponentsInChildren<Collider>(true), collider => !collider.isTrigger && !(collider is TerrainCollider));

        /// <summary>The prefab's colliders as triangles in its root's local space, or its coarsest LOD mesh without colliders.</summary>
        public static Geometry Collect(GameObject prefab)
        {
            var geometry = new Geometry();
            Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix;
            foreach (var collider in SolidColliders(prefab))
            {
                Matrix4x4 matrix = toRoot * collider.transform.localToWorldMatrix;
                switch (collider)
                {
                    case MeshCollider mesh when mesh.sharedMesh != null:
                        geometry.Add(mesh.sharedMesh.vertices, mesh.sharedMesh.triangles, matrix);
                        break;
                    case BoxCollider box:
                        AddBox(geometry, box.center, box.size, matrix);
                        break;
                    case SphereCollider sphere:
                        AddCapsule(geometry, sphere.center, sphere.radius, 0, 1, matrix);
                        break;
                    case CapsuleCollider capsule:
                        AddCapsule(geometry, capsule.center, capsule.radius,
                            Mathf.Max(0, capsule.height * 0.5f - capsule.radius), capsule.direction, matrix);
                        break;
                }
            }
            geometry.fromColliders = !geometry.IsEmpty;
            if (geometry.fromColliders)
                return geometry;

            foreach (var filter in CoarsestMeshes(prefab))
                if (filter.sharedMesh != null)
                    geometry.Add(filter.sharedMesh.vertices, filter.sharedMesh.triangles, toRoot * filter.transform.localToWorldMatrix);
            return geometry;
        }

        /// <summary>Mesh filters of the last LOD that has any, or all of them without a LOD Group.</summary>
        private static IEnumerable<MeshFilter> CoarsestMeshes(GameObject prefab)
        {
            var group = prefab.GetComponentInChildren<LODGroup>(true);
            if (group != null)
            {
                var lods = group.GetLODs();
                for (int i = lods.Length - 1; i >= 0; i--)
                {
                    var filters = new List<MeshFilter>();
                    foreach (var renderer in lods[i].renderers)
                        if (renderer != null && renderer.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null)
                            filters.Add(filter);
                    if (filters.Count > 0)
                        return filters;
                }
            }
            return prefab.GetComponentsInChildren<MeshFilter>(true);
        }

        private static void AddBox(Geometry geometry, Vector3 center, Vector3 size, Matrix4x4 matrix)
        {
            var points = new Vector3[8];
            for (int i = 0; i < 8; i++)
                points[i] = center + Vector3.Scale(size * 0.5f, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            int[] indices =
            {
                0, 1, 3, 0, 3, 2, 4, 6, 7, 4, 7, 5, // z- and z+
                0, 4, 5, 0, 5, 1, 2, 3, 7, 2, 7, 6, // y- and y+
                0, 2, 6, 0, 6, 4, 1, 5, 7, 1, 7, 3  // x- and x+
            };
            geometry.Add(points, indices, matrix);
        }

        /// <summary>A capsule (a sphere when <paramref name="halfLength"/> is 0) as a latitude-longitude mesh.</summary>
        private static void AddCapsule(Geometry geometry, Vector3 center, float radius, float halfLength, int direction, Matrix4x4 matrix)
        {
            const int Rings = 8, Segments = 16;
            var points = new List<Vector3>();
            // Rings 0..Rings/2 are the upper half (shifted up), Rings/2..Rings the lower half: the equator appears twice
            // and the band between the two copies is the cylinder.
            for (int ring = 0; ring <= Rings + 1; ring++)
            {
                int latitude = ring <= Rings / 2 ? ring : ring - 1;
                float theta = Mathf.PI * latitude / Rings;
                float axis = Mathf.Cos(theta) * radius + (ring <= Rings / 2 ? halfLength : -halfLength);
                float spread = Mathf.Sin(theta) * radius;
                for (int segment = 0; segment < Segments; segment++)
                {
                    float phi = 2 * Mathf.PI * segment / Segments;
                    float a = Mathf.Cos(phi) * spread, b = Mathf.Sin(phi) * spread;
                    Vector3 local = direction == 0 ? new Vector3(axis, a, b) : direction == 1 ? new Vector3(a, axis, b) : new Vector3(a, b, axis);
                    points.Add(center + local);
                }
            }
            var indices = new List<int>();
            for (int ring = 0; ring <= Rings; ring++)
                for (int segment = 0; segment < Segments; segment++)
                {
                    int next = (segment + 1) % Segments;
                    int a = ring * Segments + segment, b = ring * Segments + next;
                    int c = (ring + 1) * Segments + segment, d = (ring + 1) * Segments + next;
                    indices.AddRange(new[] { a, c, d, a, d, b });
                }
            geometry.Add(points.ToArray(), indices.ToArray(), matrix);
        }

        /// <summary>
        /// Outline of the geometry between local heights <paramref name="from"/> and <paramref name="to"/>. False when
        /// nothing reaches above <paramref name="from"/>: a mover steps over all of it.
        /// </summary>
        public static bool TryFit(Geometry geometry, float from, float to, out MapNavFootprintShape shape)
        {
            shape = default;
            var points = Slice(geometry, from, Mathf.Max(to, from + 0.01f));
            if (points.Count == 0)
                return false;
            var hull = ConvexHull(points);
            float height = Mathf.Max(geometry.top, from);
            var box = MinimumBox(hull, height);
            var circle = MinimumCircle(hull, height);
            float boxArea = box.size.x * box.size.y, circleArea = Mathf.PI * circle.size.x * circle.size.x * 0.25f;
            shape = circleArea < boxArea ? circle : box;
            return true;
        }

        /// <summary>Ground-plane (X, Z) points of every triangle clipped to the height band.</summary>
        public static List<Vector2> Slice(Geometry geometry, float from, float to)
        {
            var result = new List<Vector2>();
            var polygon = new List<Vector3>(8);
            var clipped = new List<Vector3>(8);
            var tri = geometry.triangles;
            var vertices = geometry.vertices;
            for (int t = 0; t + 2 < tri.Count; t += 3)
            {
                Vector3 a = vertices[tri[t]], b = vertices[tri[t + 1]], c = vertices[tri[t + 2]];
                float low = Mathf.Min(a.y, Mathf.Min(b.y, c.y)), high = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                if (high < from || low > to)
                    continue;
                polygon.Clear();
                polygon.Add(a);
                polygon.Add(b);
                polygon.Add(c);
                Clip(polygon, clipped, from, true);
                Clip(clipped, polygon, to, false);
                foreach (var point in polygon)
                    result.Add(new Vector2(point.x, point.z));
            }
            return result;
        }

        /// <summary>Sutherland-Hodgman against the plane y = level, keeping y ≥ level (or ≤ when <paramref name="above"/> is false).</summary>
        private static void Clip(List<Vector3> input, List<Vector3> output, float level, bool above)
        {
            output.Clear();
            for (int i = 0; i < input.Count; i++)
            {
                Vector3 current = input[i], next = input[(i + 1) % input.Count];
                bool currentIn = above ? current.y >= level : current.y <= level;
                bool nextIn = above ? next.y >= level : next.y <= level;
                if (currentIn)
                    output.Add(current);
                if (currentIn != nextIn)
                    output.Add(Vector3.Lerp(current, next, (level - current.y) / (next.y - current.y)));
            }
        }

        /// <summary>Andrew's monotone chain; counter-clockwise, no repeated points.</summary>
        public static List<Vector2> ConvexHull(List<Vector2> points)
        {
            var sorted = new List<Vector2>(points);
            sorted.Sort((p, q) => p.x != q.x ? p.x.CompareTo(q.x) : p.y.CompareTo(q.y));
            var hull = new List<Vector2>();
            for (int pass = 0; pass < 2; pass++)
            {
                int start = hull.Count;
                for (int i = 0; i < sorted.Count; i++)
                {
                    var p = sorted[pass == 0 ? i : sorted.Count - 1 - i];
                    while (hull.Count >= start + 2 && Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 1e-9f)
                        hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }
                hull.RemoveAt(hull.Count - 1);
            }
            if (hull.Count == 0 && sorted.Count > 0)
                hull.Add(sorted[0]);
            return hull;
        }

        private static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);

        /// <summary>Smallest-area rectangle around the hull; one of its sides lies on a hull edge (rotating calipers).</summary>
        public static MapNavFootprintShape MinimumBox(List<Vector2> hull, float height)
        {
            float bestArea = float.PositiveInfinity;
            var best = MapNavFootprintShape.Box(hull[0], Vector2.one * MinimumHalf * 2, 0, height);
            int edges = hull.Count == 1 ? 1 : hull.Count;
            for (int i = 0; i < edges; i++)
            {
                Vector2 edge = hull.Count == 1 ? Vector2.right : hull[(i + 1) % hull.Count] - hull[i];
                if (edge.sqrMagnitude < 1e-12f)
                    continue;
                Vector2 axisX = edge.normalized, axisZ = new Vector2(-axisX.y, axisX.x);
                float minX = float.PositiveInfinity, maxX = float.NegativeInfinity, minZ = float.PositiveInfinity, maxZ = float.NegativeInfinity;
                foreach (var p in hull)
                {
                    float x = Vector2.Dot(p, axisX), z = Vector2.Dot(p, axisZ);
                    minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                    minZ = Mathf.Min(minZ, z); maxZ = Mathf.Max(maxZ, z);
                }
                float sizeX = Mathf.Max(maxX - minX, MinimumHalf * 2), sizeZ = Mathf.Max(maxZ - minZ, MinimumHalf * 2);
                if (sizeX * sizeZ >= bestArea)
                    continue;
                bestArea = sizeX * sizeZ;
                Vector2 center = axisX * ((minX + maxX) * 0.5f) + axisZ * ((minZ + maxZ) * 0.5f);
                // The box's local X axis is (cos yaw, -sin yaw) in world X/Z (Unity yaw turns +Z toward +X).
                float yaw = Mathf.Atan2(-axisX.y, axisX.x) * Mathf.Rad2Deg;
                best = MapNavFootprintShape.Box(center, new Vector2(sizeX, sizeZ), yaw, height);
            }
            return best;
        }

        /// <summary>Smallest enclosing circle (Welzl, incremental form; the hull is small).</summary>
        public static MapNavFootprintShape MinimumCircle(List<Vector2> hull, float height)
        {
            Vector2 center = hull[0];
            float radius = 0;
            for (int i = 1; i < hull.Count; i++)
            {
                if ((hull[i] - center).magnitude <= radius + 1e-5f)
                    continue;
                center = hull[i];
                radius = 0;
                for (int j = 0; j < i; j++)
                {
                    if ((hull[j] - center).magnitude <= radius + 1e-5f)
                        continue;
                    center = (hull[i] + hull[j]) * 0.5f;
                    radius = (hull[i] - hull[j]).magnitude * 0.5f;
                    for (int k = 0; k < j; k++)
                    {
                        if ((hull[k] - center).magnitude <= radius + 1e-5f)
                            continue;
                        if (Circumcircle(hull[i], hull[j], hull[k], out center, out radius))
                            continue;
                        // Collinear: the two farthest points span the circle.
                        center = (hull[i] + hull[k]) * 0.5f;
                        radius = (hull[i] - hull[k]).magnitude * 0.5f;
                    }
                }
            }
            return MapNavFootprintShape.Circle(center, Mathf.Max(radius, MinimumHalf), height);
        }

        private static bool Circumcircle(Vector2 a, Vector2 b, Vector2 c, out Vector2 center, out float radius)
        {
            float d = 2 * (a.x * (b.y - c.y) + b.x * (c.y - a.y) + c.x * (a.y - b.y));
            if (Mathf.Abs(d) < 1e-9f)
            {
                center = default;
                radius = 0;
                return false;
            }
            float a2 = a.sqrMagnitude, b2 = b.sqrMagnitude, c2 = c.sqrMagnitude;
            center = new Vector2((a2 * (b.y - c.y) + b2 * (c.y - a.y) + c2 * (a.y - b.y)) / d,
                (a2 * (c.x - b.x) + b2 * (a.x - c.x) + c2 * (b.x - a.x)) / d);
            radius = (a - center).magnitude;
            return true;
        }

        /// <summary>Area of the axis-aligned box around the whole geometry, for comparison in the inspector.</summary>
        public static float BoundsArea(Geometry geometry) =>
            geometry.IsEmpty ? 0 : geometry.bounds.size.x * geometry.bounds.size.z;

        public static float Area(in MapNavFootprintShape shape) =>
            shape.shape == MapNavShape.Circle ? Mathf.PI * shape.size.x * shape.size.x * 0.25f : shape.size.x * shape.size.y;
    }
}
