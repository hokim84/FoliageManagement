using System;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>Colour and number helpers the capture modes share (pure functions).</summary>
    internal static class CaptureShading
    {
        private static readonly Vector3 ShadeLight = new Vector3(-0.5f, 0.75f, 0.45f).normalized;

        /// <summary><paramref name="sample"/> at the centre of every pixel, as normalized terrain coordinates.</summary>
        public static float[] Sample(TerrainData data, int width, int height, Func<float, float, float> sample)
        {
            var values = new float[width * height];
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                    values[z * width + x] = sample((x + 0.5f) / width, (z + 0.5f) / height);
            return values;
        }

        /// <summary>Hill shading of a pixel, lit from the north-west (0..1).</summary>
        public static float Shade(TerrainData data, int x, int z, int width, int height)
        {
            Vector3 normal = data.GetInterpolatedNormal((x + 0.5f) / width, (z + 0.5f) / height);
            return Mathf.Clamp01(0.35f + 0.75f * Vector3.Dot(normal, ShadeLight));
        }

        public static Color HeightRamp(float t)
        {
            var stops = new[]
            {
                new Color(0.2f, 0.38f, 0.22f), new Color(0.45f, 0.55f, 0.3f), new Color(0.72f, 0.66f, 0.45f),
                new Color(0.55f, 0.42f, 0.3f), new Color(0.95f, 0.95f, 0.95f)
            };
            t = Mathf.Clamp01(t) * (stops.Length - 1);
            int i = Mathf.Min((int)t, stops.Length - 2);
            return Color.Lerp(stops[i], stops[i + 1], t - i);
        }

        public static bool IsContour(float[] heights, int x, int z, int width, int height, float interval)
        {
            if (interval <= 0 || x + 1 >= width || z + 1 >= height)
                return false;
            int band = Mathf.FloorToInt(heights[z * width + x] / interval);
            return band != Mathf.FloorToInt(heights[z * width + x + 1] / interval) ||
                band != Mathf.FloorToInt(heights[(z + 1) * width + x] / interval);
        }

        /// <summary>Terrain height (relative to the terrain) under a world point, clamped to the terrain.</summary>
        public static float SampleWorld(MapTerrainRoot map, TerrainData data, Vector3 world)
        {
            Vector3 origin = map.Terrain.GetPosition();
            float u = Mathf.Clamp01((world.x - origin.x) / data.size.x), v = Mathf.Clamp01((world.z - origin.z) / data.size.z);
            return data.GetInterpolatedHeight(u, v);
        }

        /// <summary>The average colour of a terrain layer's texture (grey without one).</summary>
        public static Color LayerColor(TerrainLayer layer)
        {
            Texture2D texture = layer != null ? layer.diffuseTexture : null;
            if (texture == null)
                return new Color(0.5f, 0.5f, 0.5f);
            // Average the texture on the GPU so non-readable textures work too.
            var target = RenderTexture.GetTemporary(8, 8, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            var read = new Texture2D(8, 8, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(texture, target);
                RenderTexture.active = target;
                read.ReadPixels(new Rect(0, 0, 8, 8), 0, 0);
                read.Apply(false);
                Color sum = Color.black;
                foreach (Color pixel in read.GetPixels())
                    sum += pixel;
                Color average = sum / 64f * (Color)layer.diffuseRemapMax;
                average.a = 1;
                return average;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(read);
            }
        }

        /// <summary>1, 2 or 5 times a power of ten, near <paramref name="raw"/>.</summary>
        public static float NiceStep(float raw)
        {
            if (raw <= 0)
                return 1;
            float magnitude = Mathf.Pow(10, Mathf.Floor(Mathf.Log10(raw)));
            float normalized = raw / magnitude;
            float nice = normalized < 1.5f ? 1 : normalized < 3.5f ? 2 : normalized < 7.5f ? 5 : 10;
            return nice * magnitude;
        }

        public static float Round(float value) => Mathf.Round(value * 100) / 100;

        public static string Hex(Color color) => "#" + ColorUtility.ToHtmlStringRGB(color);
    }
}
