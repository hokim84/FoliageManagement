using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    public static class MapTerrainAuthoring
    {
        public static float[,] Generate(TerrainData data, int seed, float baseHeight, float amplitude,
            float frequency, params TerrainHeightRegion[] regions)
        {
            int resolution = data.heightmapResolution;
            var heights = new float[resolution, resolution];
            var random = new System.Random(seed);
            var offset = new Vector2(random.Next(0, 4096), random.Next(0, 4096));
            for (int z = 0; z < resolution; z++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    var uv = new Vector2(x, z) / (resolution - 1);
                    float noise = Mathf.PerlinNoise(offset.x + uv.x * frequency, offset.y + uv.y * frequency);
                    float meters = baseHeight + (noise * 2 - 1) * amplitude;
                    foreach (var region in regions)
                    {
                        Rect bounds = region.normalizedBounds;
                        float distance = Vector2.Distance(uv, new Vector2(
                            Mathf.Clamp(uv.x, bounds.xMin, bounds.xMax),
                            Mathf.Clamp(uv.y, bounds.yMin, bounds.yMax)));
                        float weight = distance == 0 ? 1 : 1 - Mathf.SmoothStep(0, 1, distance / Mathf.Max(0.0001f, region.falloff));
                        meters = Mathf.Lerp(meters, region.heightMeters, weight);
                    }
                    heights[z, x] = Mathf.Clamp01(meters / data.size.y);
                }
            }
            return heights;
        }

        public static float[,] ReadRaw16(string path, int resolution, bool bigEndian, bool flipZ,
            float minimumMeters, float maximumMeters, float terrainHeight)
        {
            if (resolution < 2 || resolution > 4097 || !float.IsFinite(terrainHeight) ||
                !float.IsFinite(minimumMeters) || !float.IsFinite(maximumMeters) || terrainHeight <= 0 ||
                minimumMeters < 0 || maximumMeters < minimumMeters || maximumMeters > terrainHeight)
                throw new ArgumentException("Invalid RAW dimensions or height range.");
            using var stream = File.OpenRead(path);
            if (stream.Length != (long)resolution * resolution * 2)
                throw new InvalidDataException("RAW byte count does not match the heightmap resolution.");
            using var reader = new BinaryReader(stream);
            var heights = new float[resolution, resolution];
            for (int z = 0; z < resolution; z++)
            {
                int row = flipZ ? resolution - 1 - z : z;
                for (int x = 0; x < resolution; x++)
                {
                    int first = reader.ReadByte();
                    int second = reader.ReadByte();
                    int value = bigEndian ? (first << 8) | second : (second << 8) | first;
                    heights[row, x] = Mathf.Lerp(minimumMeters, maximumMeters, value / 65535f) / terrainHeight;
                }
            }
            return heights;
        }

        public static void Apply(TerrainData data, float[,] heights)
        {
            Undo.RegisterCompleteObjectUndo(data, "Edit terrain heights");
            data.SetHeights(0, 0, heights);
            EditorUtility.SetDirty(data);
        }
    }
}
