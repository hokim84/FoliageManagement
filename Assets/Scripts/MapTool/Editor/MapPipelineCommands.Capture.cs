using System;
using Unity.Pipeline.Commands;
using UnityEngine;

namespace PWTA.MapTool
{
    public static partial class MapPipelineCommands
    {
        [CliCommand("map_capture",
            "Return a PNG of the active map so you can check the result. Modes: top (rendered top-down), " +
            "view (rendered perspective from azimuth/elevation), height (hill-shaded heights with contours), " +
            "slope (slope bands), surface (Terrain Layer coverage), foliage (density with rule regions and exclusions), " +
            "navigation (walkable, unreachable and slope-limited cells with routes from the entrance). " +
            "Top-down modes put north (+Z) up with labelled world-meter grid lines. Each result includes a legend and metrics.",
            Effect = CommandEffect.ReadOnly)]
        public static object Capture(
            [CliArg("mode", "top, view, height, slope, surface, foliage or navigation")] string mode = "top",
            [CliArg("size", "Longest image edge in pixels, 128 to 2048")] int size = 768,
            [CliArg("overlay", "Draw prefab footprints, entrances and route landmarks on top-down modes")] bool overlay = true,
            [CliArg("azimuth", "view mode: compass direction the camera looks toward in degrees (0 north, 90 east)")] float azimuth = 30,
            [CliArg("elevation", "view mode: degrees above the horizon, 5 to 89")] float elevation = 35,
            [CliArg("distance", "view mode: camera distance in meters from the target (0 = fit the map)")] float distance = 0,
            [CliArg("target", "view mode: world \"x,z\" in meters to look at (default map centre)")] string target = null,
            [CliArg("output_path", "Optional PNG path (absolute or project-relative). When set the image is saved and not returned inline unless include_image is true.")] string outputPath = null,
            [CliArg("include_image", "Return the image inline even when output_path is set")] bool includeImage = false,
            [CliArg("profile", "navigation mode: navigation profile to show (Character, Vehicle...; default the first)")] string profile = null)
        {
            var map = Active(out _);
            Vector2? focus = null;
            if (!string.IsNullOrWhiteSpace(target))
            {
                string[] parts = target.Split(',');
                if (parts.Length != 2 ||
                    !float.TryParse(parts[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float tx) ||
                    !float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float tz))
                    throw new ArgumentException("Give target as world \"x,z\", for example \"64,50\".");
                focus = new Vector2(tx, tz);
            }
            var view = new MapCapture.ViewSettings
            {
                azimuth = azimuth, elevation = elevation, distance = distance,
                target = focus
            };
            var result = MapCapture.Capture(map, mode, size, overlay, view, profile);
            string saved = string.IsNullOrWhiteSpace(outputPath) ? null : MapCapture.Save(result.png, outputPath);
            bool inline = saved == null || includeImage;
            return new
            {
                mapId = map.MapId,
                result.mode,
                result.width,
                result.height,
                mimeType = "image/png",
                base64 = inline ? Convert.ToBase64String(result.png) : null,
                savedPath = saved,
                result.orientation,
                result.legend,
                result.metrics
            };
        }

        [CliCommand("map_set_atmosphere",
            "Set the map's sun, procedural sky, gradient ambient light, fog, reflection probe and post-processing Volume " +
            "from a preset: clear_day, overcast, golden_hour, wet_overcast, misty or rainy_dusk. Sky and Volume assets are saved in the map folder.",
            Effect = CommandEffect.Idempotent)]
        public static object SetAtmosphere(
            [CliArg("preset", "clear_day, overcast, golden_hour, wet_overcast, misty or rainy_dusk", Required = true)] string preset,
            [CliArg("fog_density", "Optional fog density override from 0 (off) to 1; negative keeps the preset's fog")] float fogDensity = -1)
        {
            var map = Active(out _);
            MapAtmosphere.Apply(map, preset, fogDensity >= 0 ? fogDensity : (float?)null);
            return new { mapId = map.MapId, preset, atmosphere = MapAtmosphere.Describe(map), presets = MapAtmosphere.DescribePresets() };
        }
    }
}
