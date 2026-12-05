using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// The shape of one procedural grass clump and the mesh it builds: <see cref="Blades"/> curved ribbons that narrow to a
    /// point, rooted close together and fanning out (outer blades shorter and leaning further). Built once in the editor
    /// and saved as an asset; nothing builds meshes at run time.
    /// <para>
    /// Vertex data the shader reads ("Planting Day/Procedural Grass"):
    /// UV2 = the blade's root (object space xyz) and the vertex's height along the blade, 0 at the root to 1 at the tip;
    /// UV3 = the blade's length (object space), a random 0..1, its stiffness, 0. Both edges of a blade share its root, so
    /// they move together. UV0 = across the blade (0..1) and the same height.
    /// </para>
    /// </summary>
    public sealed class GrassClumpShape
    {
        /// <summary>The most the shader may bend a blade at its tip (its _MaxBend slider's top), for the bounds.</summary>
        public const float MaxBendRadians = 1.5f;

        public int Blades { get; set; } = 7;
        /// <summary>Segments along each blade (the tip is one point).</summary>
        public int Segments { get; set; } = 6;
        /// <summary>Meters from the clump's center to its outermost root.</summary>
        public float ClumpRadius { get; set; } = 0.11f;
        public float MinLength { get; set; } = 0.30f;
        public float MaxLength { get; set; } = 0.52f;
        public float MinWidth { get; set; } = 0.05f;
        public float MaxWidth { get; set; } = 0.072f;
        /// <summary>Radians the innermost and outermost blades lean at the tip.</summary>
        public float MinLean { get; set; } = 0.15f;
        public float MaxLean { get; set; } = 0.75f;
        public int Seed { get; set; } = 1207;

        /// <summary>
        /// Builds the clump into <paramref name="mesh"/> (a new mesh when null), replacing what it held, and returns it. The
        /// bounds reach as far as the shader can bend the blades, so bent blades are not culled early.
        /// </summary>
        public Mesh Build(Mesh mesh = null)
        {
            mesh ??= new Mesh();
            mesh.Clear();
            mesh.name = "Procedural Grass Clump";

            var random = new System.Random(Seed);
            float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv0 = new List<Vector2>();
            var roots = new List<Vector4>();
            var data = new List<Vector4>();
            var triangles = new List<int>();
            int segments = Mathf.Max(2, Segments);
            float longest = 0;

            for (int i = 0; i < Blades; i++)
            {
                // Roots spread over a disc (golden angle), outer ones a little further apart.
                float out01 = Mathf.Sqrt((i + 0.5f) / Blades);
                float angle = i * 2.39996f + Range(-0.3f, 0.3f);
                var root = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * (ClumpRadius * out01 * Range(0.75f, 1.05f));

                // Leans away from the center, give or take; outer blades lean more and are shorter.
                float leanYaw = angle + Range(-0.45f, 0.45f);
                var leanDir = new Vector3(Mathf.Cos(leanYaw), 0, Mathf.Sin(leanYaw));
                float length = Mathf.Lerp(MaxLength, MinLength, out01) * Range(0.88f, 1.08f);
                float tipLean = Mathf.Lerp(MinLean, MaxLean, out01) + Range(-0.06f, 0.1f);
                float width = Range(MinWidth, MaxWidth);
                float faceYaw = leanYaw + Mathf.PI * 0.5f + Range(-0.6f, 0.6f);
                float twist = Range(-0.35f, 0.35f);
                var blade = new Vector4(length, (float)random.NextDouble(), Range(0.8f, 1.2f), 0);
                longest = Mathf.Max(longest, length);

                // The spine: a curve whose lean grows towards the tip.
                var spine = new Vector3[segments + 1];
                var tangent = new Vector3[segments + 1];
                Vector3 p = root;
                for (int k = 0; k <= segments; k++)
                {
                    float t = (float)k / segments;
                    float theta = tipLean * Mathf.Pow(t, 1.5f);
                    tangent[k] = Vector3.up * Mathf.Cos(theta) + leanDir * Mathf.Sin(theta);
                    spine[k] = p;
                    float mid = tipLean * Mathf.Pow((k + 0.5f) / segments, 1.5f);
                    p += (Vector3.up * Mathf.Cos(mid) + leanDir * Mathf.Sin(mid)) * (length / segments);
                }

                // The face whose normal points up at the tip is the upper face, the whole blade long.
                Vector3 SideAt(int k)
                {
                    float yaw = faceYaw + twist * k / segments;
                    var s = new Vector3(Mathf.Cos(yaw), 0, Mathf.Sin(yaw));
                    return (s - tangent[k] * Vector3.Dot(s, tangent[k])).normalized;
                }
                float sign = Vector3.Cross(SideAt(segments), tangent[segments]).y >= 0 ? 1 : -1;

                int first = positions.Count;
                for (int k = 0; k <= segments; k++)
                {
                    float t = (float)k / segments;
                    Vector3 side = SideAt(k);
                    Vector3 normal = Vector3.Cross(side, tangent[k]).normalized * sign;
                    var rootAndHeight = new Vector4(root.x, root.y, root.z, t);
                    if (k == segments)
                    {
                        Add(spine[k], normal, new Vector2(0.5f, t), rootAndHeight, blade);
                        break;
                    }
                    float half = width * Mathf.Pow(1 - t, 0.75f) * 0.5f;
                    Add(spine[k] - side * half, normal, new Vector2(0, t), rootAndHeight, blade);
                    Add(spine[k] + side * half, normal, new Vector2(1, t), rootAndHeight, blade);
                }
                for (int k = 0; k < segments - 1; k++)
                {
                    int a = first + k * 2;
                    triangles.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
                }
                int last = first + (segments - 1) * 2;
                triangles.AddRange(new[] { last, last + 2, last + 1 });
            }

            void Add(Vector3 position, Vector3 normal, Vector2 uv, Vector4 rootAndHeight, Vector4 blade)
            {
                positions.Add(position);
                normals.Add(normal);
                uv0.Add(uv);
                roots.Add(rootAndHeight);
                data.Add(blade);
            }

            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv0);
            mesh.SetUVs(2, roots);
            mesh.SetUVs(3, data);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            mesh.bounds = BentBounds(mesh.bounds, longest);
            return mesh;
        }

        /// <summary>
        /// <paramref name="upright"/> widened on the ground plane by as far as a blade of <paramref name="longest"/> meters
        /// can bend out (a constant-curvature arc bent <see cref="MaxBendRadians"/> at the tip).
        /// </summary>
        public static Bounds BentBounds(Bounds upright, float longest)
        {
            float reach = longest * (1 - Mathf.Cos(MaxBendRadians)) / MaxBendRadians;
            upright.Expand(new Vector3(reach * 2, 0, reach * 2));
            return upright;
        }
    }
}
