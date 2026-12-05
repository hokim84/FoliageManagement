using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Images of a map for people and agents: rendered top-down or oblique views, and analysis layers (height, slope,
    /// surface, foliage, navigation). Top-down images put north (+Z) up and east (+X) right, with labelled world-coordinate
    /// grid lines and placement outlines. Each mode is its own <see cref="MapCaptureMode"/> (folder Capture/).
    /// </summary>
    public static class MapCapture
    {
        // The modes hold no state; a new mode is a new class added here.
        private static readonly MapCaptureMode[] All =
        {
            new TopCapture(), new ViewCapture(), new HeightCapture(), new SlopeCapture(), new SurfaceCapture(),
            new FoliageCapture(), new NavigationCapture(),
        };

        public static readonly string[] Modes = All.Select(mode => mode.Name).ToArray();

        /// <summary>One capture, ready to save or send: the PNG, how to read it, and the mode's legend and numbers.</summary>
        public sealed class Result
        {
            public string mode;
            public int width, height;
            public byte[] png;
            public string orientation;
            public object legend;
            public object metrics;
        }

        public struct ViewSettings
        {
            public float azimuth, elevation, distance;
            public Vector2? target;
        }

        public static Result Capture(MapTerrainRoot map, string mode, int size, bool overlay, ViewSettings view, string navigationProfile = null)
        {
            TerrainData data = MapWorkspace.GetData(map);
            string name = (mode ?? "top").Trim().ToLowerInvariant();
            MapCaptureMode kind = All.FirstOrDefault(candidate => candidate.Name == name)
                ?? throw new ArgumentException($"Unknown capture mode '{name}'. Choose one of: {string.Join(", ", Modes)}.");
            if (size < 128 || size > 2048)
                throw new ArgumentException("Choose an image size from 128 to 2048 pixels.");

            Vector2Int pixelsSize = kind.ImageSize(data, size);
            int width = pixelsSize.x, height = pixelsSize.y;
            var request = new CaptureRequest(map, data, width, height, view, navigationProfile);
            var result = new Result { mode = kind.Name, width = width, height = height };
            Color32[] pixels = kind.Draw(request, result);

            float gridStep = 0;
            if (kind.TopDown)
            {
                var frame = new CaptureFrame(map, data, width, height);
                gridStep = CaptureFrame.GridStep(Mathf.Max(data.size.x, data.size.z));
                kind.Decorate(frame, pixels, map);
                if (overlay)
                    frame.DrawPlacements(pixels, map);
                frame.DrawGrid(pixels, gridStep);
            }

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                texture.SetPixels32(pixels);
                texture.Apply(false);
                result.png = texture.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
            result.orientation = kind.Orientation(request, gridStep, overlay);
            return result;
        }

        public static string Save(byte[] png, string path)
        {
            string full = Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), path));
            if (!full.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                full += ".png";
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllBytes(full, png);
            return full;
        }
    }
}
