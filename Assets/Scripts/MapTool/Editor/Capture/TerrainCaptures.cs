using System;
using System.Linq;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>Heights as a colour ramp with hill shading and contour lines.</summary>
    internal sealed class HeightCapture : MapCaptureMode
    {
        public override string Name => "height";

        public override Color32[] Draw(CaptureRequest request, MapCapture.Result result)
        {
            TerrainData data = request.Data;
            int width = request.Width, height = request.Height;
            var heights = CaptureShading.Sample(data, width, height, (u, v) => data.GetInterpolatedHeight(u, v));
            float min = heights.Min(), max = heights.Max(), mean = heights.Average();
            float range = Mathf.Max(0.01f, max - min);
            float contour = CaptureShading.NiceStep(range / 10);
            var pixels = new Color32[width * height];
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                {
                    int i = z * width + x;
                    float t = (heights[i] - min) / range;
                    Color color = CaptureShading.HeightRamp(t) * request.Shade(x, z);
                    if (CaptureShading.IsContour(heights, x, z, width, height, contour))
                        color = Color.Lerp(color, Color.black, 0.35f);
                    pixels[i] = (Color32)color;
                }
            result.legend = new
            {
                colors = "dark green = lowest, through tan and brown, to white = highest; hill shading lit from the north-west",
                contourInterval = contour, minimum = min, maximum = max
            };
            result.metrics = new
            {
                minimum = CaptureShading.Round(min), maximum = CaptureShading.Round(max), mean = CaptureShading.Round(mean),
                relief = CaptureShading.Round(max - min)
            };
            return pixels;
        }
    }

    /// <summary>Slopes in five bands, with the share too steep for the navigation's default profile.</summary>
    internal sealed class SlopeCapture : MapCaptureMode
    {
        private static readonly (float Max, Color Color, string Label)[] Bands =
        {
            (10, new Color(0.18f, 0.45f, 0.24f), "0–10° flat"),
            (20, new Color(0.45f, 0.68f, 0.3f), "10–20° gentle"),
            (30, new Color(0.93f, 0.82f, 0.32f), "20–30° moderate"),
            (40, new Color(0.93f, 0.52f, 0.22f), "30–40° steep"),
            (90, new Color(0.8f, 0.2f, 0.2f), "40°+ cliff"),
        };

        public override string Name => "slope";

        public override Color32[] Draw(CaptureRequest request, MapCapture.Result result)
        {
            TerrainData data = request.Data;
            int width = request.Width, height = request.Height;
            var slopes = CaptureShading.Sample(data, width, height, (u, v) => data.GetSteepness(u, v));
            var counts = new int[Bands.Length];
            float navigationLimit = request.Map.TryGetComponent<MapNavigation>(out var navigation) ? navigation.GetProfile(null).maxSlope : 40;
            int aboveLimit = 0;
            var pixels = new Color32[width * height];
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                {
                    int i = z * width + x;
                    int band = Array.FindIndex(Bands, b => slopes[i] < b.Max);
                    if (band < 0) band = Bands.Length - 1;
                    counts[band]++;
                    if (slopes[i] > navigationLimit) aboveLimit++;
                    pixels[i] = (Color32)(Bands[band].Color * Mathf.Lerp(0.75f, 1.1f, request.Shade(x, z)));
                }
            float total = width * height;
            result.legend = Bands.Select(b => (object)new { range = b.Label, color = CaptureShading.Hex(b.Color) }).ToArray();
            result.metrics = new
            {
                percentByBand = Bands.Select((b, i) => (object)new { range = b.Label, percent = CaptureShading.Round(counts[i] * 100 / total) }).ToArray(),
                navigationMaximumSlope = navigationLimit,
                percentTooSteepToWalk = CaptureShading.Round(aboveLimit * 100 / total),
                meanSlope = CaptureShading.Round(slopes.Average())
            };
            return pixels;
        }
    }

    /// <summary>Terrain layers blended by their weights, each shown in its texture's average colour.</summary>
    internal sealed class SurfaceCapture : MapCaptureMode
    {
        public override string Name => "surface";

        public override Color32[] Draw(CaptureRequest request, MapCapture.Result result)
        {
            TerrainData data = request.Data;
            int width = request.Width, height = request.Height;
            TerrainLayer[] layers = data.terrainLayers;
            if (layers.Length == 0)
                throw new InvalidOperationException("The terrain has no Terrain Layers to show.");
            var colors = layers.Select(CaptureShading.LayerColor).ToArray();
            float[,,] weights = data.GetAlphamaps(0, 0, data.alphamapWidth, data.alphamapHeight);
            var coverage = new double[layers.Length];
            var pixels = new Color32[width * height];
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                {
                    int ax = Mathf.Min((int)((x + 0.5f) / width * data.alphamapWidth), data.alphamapWidth - 1);
                    int az = Mathf.Min((int)((z + 0.5f) / height * data.alphamapHeight), data.alphamapHeight - 1);
                    Color color = Color.black;
                    for (int l = 0; l < layers.Length; l++)
                    {
                        float w = weights[az, ax, l];
                        color += colors[l] * w;
                        coverage[l] += w;
                    }
                    color *= Mathf.Lerp(0.7f, 1.1f, request.Shade(x, z));
                    color.a = 1;
                    pixels[z * width + x] = (Color32)color;
                }
            double sum = Math.Max(1e-6, coverage.Sum());
            result.legend = layers.Select((layer, i) => (object)new
            {
                index = i, name = layer != null ? layer.name : "(missing)", color = CaptureShading.Hex(colors[i])
            }).ToArray();
            result.metrics = new
            {
                percentByLayer = layers.Select((layer, i) => (object)new
                {
                    index = i, name = layer != null ? layer.name : "(missing)", percent = CaptureShading.Round((float)(coverage[i] * 100 / sum))
                }).ToArray()
            };
            return pixels;
        }
    }
}
