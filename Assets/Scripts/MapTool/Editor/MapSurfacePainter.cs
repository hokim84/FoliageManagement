using System;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Surface (splat) painting with natural edges: shapes get a soft falloff and a noise-warped outline, and existing
    /// maps can have every layer boundary warped and softened. Weights always stay normalized.
    /// </summary>
    public static class MapSurfacePainter
    {
        public static readonly string[] Shapes = { "rect", "ellipse" };

        /// <summary>
        /// Blend one layer into a normalized XZ shape. edge: width of the soft falloff in meters;
        /// breakup: how far (meters) noise pushes the outline in and out; opacity: 0-1.
        /// Returns the number of alphamap texels changed.
        /// </summary>
        public static int Paint(TerrainData data, int layer, Rect bounds, string shape, float edge, float breakup, float opacity, int seed)
        {
            shape = (shape ?? "rect").Trim().ToLowerInvariant();
            if (Array.IndexOf(Shapes, shape) < 0)
                throw new ArgumentException($"Unknown shape '{shape}'. Choose one of: {string.Join(", ", Shapes)}.");
            if (!(edge >= 0 && edge <= 50) || !(breakup >= 0 && breakup <= 50))
                throw new ArgumentException("edge and breakup must be between 0 and 50 meters.");
            if (!(opacity > 0 && opacity <= 1))
                throw new ArgumentException("opacity must be above 0 and at most 1.");

            Vector3 size = data.size;
            int resolution = data.alphamapResolution;
            float texel = size.x / resolution;
            var min = new Vector2(bounds.xMin * size.x, bounds.yMin * size.z);
            var max = new Vector2(bounds.xMax * size.x, bounds.yMax * size.z);
            float reach = edge * 0.5f + breakup + texel;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((min.x - reach) / size.x * resolution), 0, resolution - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((min.y - reach) / size.z * resolution), 0, resolution - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((max.x + reach) / size.x * resolution), x0 + 1, resolution);
            int z1 = Mathf.Clamp(Mathf.CeilToInt((max.y + reach) / size.z * resolution), z0 + 1, resolution);
            int columns = x1 - x0, rows = z1 - z0;
            float[,,] weights = data.GetAlphamaps(x0, z0, columns, rows);
            int layers = weights.GetLength(2);
            Vector2 center = (min + max) * 0.5f, half = (max - min) * 0.5f;
            int changed = 0;
            for (int row = 0; row < rows; row++)
                for (int col = 0; col < columns; col++)
                {
                    // Alphamap texel centres in terrain-local meters.
                    var p = new Vector2((x0 + col + 0.5f) / resolution * size.x, (z0 + row + 0.5f) / resolution * size.z);
                    float inside = shape == "ellipse" ? EllipseDistance(p - center, half) : RectDistance(p, min, max);
                    if (breakup > 0)
                        inside += breakup * Wobble(p, breakup, seed);
                    float coverage = edge > 0 ? Mathf.SmoothStep(0, 1, inside / edge + 0.5f) : (inside >= 0 ? 1 : 0);
                    float w = coverage * opacity;
                    if (w <= 0.001f)
                        continue;
                    for (int l = 0; l < layers; l++)
                        weights[row, col, l] *= 1 - w;
                    weights[row, col, layer] += w;
                    changed++;
                }
            data.SetAlphamaps(x0, z0, weights);
            return changed;
        }

        /// <summary>
        /// Make every existing layer boundary natural: the splat map is domain-warped by noise (breakup, meters)
        /// and then blurred (edge, meters). Large areas keep their layer; only the transitions change.
        /// Protected layers (roads, built surfaces) keep their line: they get a fifth of the warp and half the blur,
        /// and the other layers fill whatever they leave.
        /// </summary>
        public static void Naturalize(TerrainData data, float edge, float breakup, int seed, int[] protectedLayers = null)
        {
            if (!(edge >= 0 && edge <= 20) || !(breakup >= 0 && breakup <= 30))
                throw new ArgumentException("edge must be 0-20 m and breakup 0-30 m.");
            int resolution = data.alphamapResolution;
            float texel = data.size.x / resolution;
            float[,,] source = data.GetAlphamaps(0, 0, resolution, resolution);
            int layers = source.GetLength(2);
            var isProtected = new bool[layers];
            foreach (int index in protectedLayers ?? Array.Empty<int>())
            {
                if (index < 0 || index >= layers)
                    throw new ArgumentException($"Protected layer {index} is not a layer of this map.");
                isProtected[index] = true;
            }
            var result = new float[resolution, resolution, layers];
            for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++)
                {
                    var p = new Vector2((x + 0.5f) * texel, (z + 0.5f) * texel);
                    var warp = breakup > 0
                        ? new Vector2(Wobble(p, breakup, seed), Wobble(p, breakup, seed + 7919)) * (breakup / texel)
                        : Vector2.zero;
                    for (int l = 0; l < layers; l++)
                    {
                        float amount = isProtected[l] ? 0.2f : 1;
                        result[z, x, l] = Sample(source, l, resolution, x + warp.x * amount, z + warp.y * amount);
                    }
                }
            int radius = Mathf.RoundToInt(edge * 0.5f / texel);
            for (int l = 0; l < layers; l++)
            {
                int r = isProtected[l] ? radius / 2 : radius;
                if (r > 0)
                    BlurLayer(result, l, resolution, r);
            }
            int fill = Array.IndexOf(isProtected, false);
            for (int z = 0; z < resolution; z++)
                for (int x = 0; x < resolution; x++)
                {
                    // Protected layers keep their weight; the other layers are scaled to fill the rest.
                    float kept = 0, others = 0;
                    for (int l = 0; l < layers; l++)
                        if (isProtected[l]) kept += result[z, x, l];
                        else others += result[z, x, l];
                    if (kept > 1)
                    {
                        for (int l = 0; l < layers; l++)
                            result[z, x, l] = isProtected[l] ? result[z, x, l] / kept : 0;
                        continue;
                    }
                    if (kept > 0)
                    {
                        if (others > 1e-5f)
                            for (int l = 0; l < layers; l++)
                            {
                                if (!isProtected[l])
                                    result[z, x, l] *= (1 - kept) / others;
                            }
                        else if (fill >= 0)
                            // A protected layer pulled back where only it was painted: the first unprotected layer fills in.
                            result[z, x, fill] = 1 - kept;
                    }
                    float sum = 0;
                    for (int l = 0; l < layers; l++)
                        sum += result[z, x, l];
                    for (int l = 0; l < layers; l++)
                        result[z, x, l] = sum > 1e-5f ? result[z, x, l] / sum : (l == 0 ? 1 : 0);
                }
            data.SetAlphamaps(0, 0, result);
        }

        private static float Sample(float[,,] source, int layer, int resolution, float x, float z)
        {
            x = Mathf.Clamp(x, 0, resolution - 1);
            z = Mathf.Clamp(z, 0, resolution - 1);
            int ix = Mathf.Min((int)x, resolution - 2), iz = Mathf.Min((int)z, resolution - 2);
            float fx = x - ix, fz = z - iz;
            return Mathf.Lerp(Mathf.Lerp(source[iz, ix, layer], source[iz, ix + 1, layer], fx),
                Mathf.Lerp(source[iz + 1, ix, layer], source[iz + 1, ix + 1, layer], fx), fz);
        }

        private static float RectDistance(Vector2 p, Vector2 min, Vector2 max)
        {
            float dx = Mathf.Min(p.x - min.x, max.x - p.x), dz = Mathf.Min(p.y - min.y, max.y - p.y);
            if (dx >= 0 && dz >= 0)
                return Mathf.Min(dx, dz);
            return -new Vector2(Mathf.Max(-dx, 0), Mathf.Max(-dz, 0)).magnitude;
        }

        // Approximate signed distance to an ellipse (positive inside), in meters.
        private static float EllipseDistance(Vector2 offset, Vector2 radius)
        {
            radius = Vector2.Max(radius, Vector2.one * 0.01f);
            float k = new Vector2(offset.x / radius.x, offset.y / radius.y).magnitude;
            return (1 - k) * Mathf.Min(radius.x, radius.y);
        }

        // Noise in -1..1 that actually reaches the ends: Unity's Perlin noise mostly stays within 0.3-0.7,
        // so it is stretched four times around its middle and clamped.
        private static float Wobble(Vector2 p, float breakup, int seed) => Mathf.Clamp((Fbm(p, breakup, seed) - 0.5f) * 4, -1, 1);

        // Two octaves of Perlin noise in 0-1; features are a few times the breakup distance across.
        private static float Fbm(Vector2 p, float breakup, int seed)
        {
            float scale = Mathf.Max(breakup, 0.5f) * 3;
            var offset = new Vector2(seed * 0.6180339f % 1000, seed * 0.4142135f % 1000) + new Vector2(311.7f, 127.1f);
            float a = Mathf.PerlinNoise(p.x / scale + offset.x, p.y / scale + offset.y);
            float b = Mathf.PerlinNoise(p.x / (scale * 0.35f) + offset.y, p.y / (scale * 0.35f) + offset.x);
            return Mathf.Clamp01(a * 0.7f + b * 0.3f);
        }

        private static void BlurLayer(float[,,] weights, int layer, int resolution, int radius)
        {
            var line = new float[resolution];
            for (int pass = 0; pass < 2; pass++)
                for (int a = 0; a < resolution; a++)
                {
                    float At(int k)
                    {
                        k = Mathf.Clamp(k, 0, resolution - 1);
                        return pass == 0 ? weights[a, k, layer] : weights[k, a, layer];
                    }
                    float sum = 0;
                    for (int k = -radius; k <= radius; k++)
                        sum += At(k);
                    for (int k = 0; k < resolution; k++)
                    {
                        line[k] = sum / (2 * radius + 1);
                        sum += At(k + radius + 1) - At(k - radius);
                    }
                    for (int k = 0; k < resolution; k++)
                        if (pass == 0) weights[a, k, layer] = line[k];
                        else weights[k, a, layer] = line[k];
                }
        }
    }
}
