using System;
using System.Linq;
using Unity.Pipeline.Commands;
using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    public static partial class MapPipelineCommands
    {
        [CliCommand("map_set_ground",
            "Set how the ground looks: wetness of the mud layer, standing water in its hollows, parallax depth, cavity darkening " +
            "and exaggerated wet reflections. Presets: dry_soil, damp, black_mud (black wet tidal-flat mud), flooded. " +
            "Values below override the preset; leave them at -1 to keep it. Wetness and puddles apply to the mud layer (see mud_layer). " +
            "Texture repetition: anti_tiling lays every layer in randomly shifted and rotated hex cells, macro_variation adds " +
            "large-scale changes in tone, wetness and water level; directional layers (ruts) are only rotated slightly.",
            Effect = CommandEffect.Idempotent)]
        public static object SetGround(
            [CliArg("preset", "dry_soil, damp, black_mud or flooded")] string preset = "black_mud",
            [CliArg("mud_layer", "Terrain Layer index (0-3) that is the wet mud; -1 keeps the current one")] int mudLayer = -1,
            [CliArg("wetness", "0-1 wetness of the mud layer")] float wetness = -1,
            [CliArg("other_wetness", "0-1 wetness of every other layer")] float otherWetness = -1,
            [CliArg("puddle_level", "0-1: water fills the mud height map below this level")] float puddleLevel = -1,
            [CliArg("parallax_depth", "Parallax depth in meters, 0-0.25")] float parallaxDepth = -1,
            [CliArg("specular_boost", "1-4: extra reflection and sun glint on wet surfaces")] float specularBoost = -1,
            [CliArg("darkening", "0-0.9: how much wetness darkens the ground")] float darkening = -1,
            [CliArg("cavity", "0-1: darken the low parts of the height maps")] float cavity = -1,
            [CliArg("ripple", "0-1: rain ripples on standing water")] float ripple = -1,
            [CliArg("anti_tiling", "0-1: hex-tiling against visible texture repetition (0 = off)")] float antiTiling = -1,
            [CliArg("tiling_contrast", "0-1: how sharply the hex cells blend")] float tilingContrast = -1,
            [CliArg("tiling_cells", "0.25-2: hex cells per texture tile; lower keeps larger pieces intact")] float tilingCells = -1,
            [CliArg("macro_variation", "0-1: large-scale variation of tone, wetness and water level")] float macroVariation = -1,
            [CliArg("macro_scale", "5-150: size of that variation in meters")] float macroScale = -1,
            [CliArg("boundary_breakup", "0-1: break layer borders into irregular, height-driven patches")] float boundaryBreakup = -1,
            [CliArg("directional_layers", "Comma separated layer indices that hex-tiling only rotates slightly (ruts, rows); " +
                "'auto' reads the catalog's 'directional' tag, 'none' clears; empty keeps")] string directionalLayers = "")
        {
            var map = Active(out _);
            var settings = MapGroundSettings.Preset(preset);
            float Pick(float value, float fallback, float min, float max, string name)
            {
                if (value < 0)
                    return fallback;
                if (!(value >= min && value <= max))
                    throw new ArgumentException($"{name} must be between {min} and {max}.");
                return value;
            }
            settings.wetness = Pick(wetness, settings.wetness, 0, 1, "wetness");
            settings.otherWetness = Pick(otherWetness, settings.otherWetness, 0, 1, "other_wetness");
            settings.puddleLevel = Pick(puddleLevel, settings.puddleLevel, 0, 1, "puddle_level");
            settings.parallaxDepth = Pick(parallaxDepth, settings.parallaxDepth, 0, 0.25f, "parallax_depth");
            settings.specularBoost = Pick(specularBoost, settings.specularBoost, 1, 4, "specular_boost");
            settings.darkening = Pick(darkening, settings.darkening, 0, 0.9f, "darkening");
            settings.cavity = Pick(cavity, settings.cavity, 0, 1, "cavity");
            settings.ripple = Pick(ripple, settings.ripple, 0, 1, "ripple");
            settings.antiTiling = Pick(antiTiling, settings.antiTiling, 0, 1, "anti_tiling");
            settings.tilingContrast = Pick(tilingContrast, settings.tilingContrast, 0, 1, "tiling_contrast");
            settings.tilingCells = Pick(tilingCells, settings.tilingCells, 0.25f, 2, "tiling_cells");
            settings.macroVariation = Pick(macroVariation, settings.macroVariation, 0, 1, "macro_variation");
            settings.macroScale = Pick(macroScale, settings.macroScale, 5, 150, "macro_scale");
            settings.boundaryBreakup = Pick(boundaryBreakup, settings.boundaryBreakup, 0, 1, "boundary_breakup");
            if (mudLayer >= 0)
                MapGround.SetMudLayer(map, mudLayer);
            string directional = (directionalLayers ?? "").Trim();
            if (directional.Equals("auto", StringComparison.OrdinalIgnoreCase))
                MapGround.RefreshDirectionalLayers(MapGround.GetOrCreate(map), MapWorkspace.GetData(map));
            else if (directional.Equals("none", StringComparison.OrdinalIgnoreCase))
                MapGround.SetDirectionalLayers(map, Array.Empty<int>());
            else if (directional.Length > 0)
                MapGround.SetDirectionalLayers(map, directional.Split(',').Select(value => int.TryParse(value.Trim(), out int index) ? index
                    : throw new ArgumentException("directional_layers takes layer indices such as 0,2, or auto or none.")).ToArray());
            MapGround.Apply(map, settings);
            return new
            {
                mapId = map.MapId, preset, ground = MapGround.Describe(map),
                presets = MapGroundSettings.PresetNames.Select(name => new { name, description = MapGroundSettings.Describe(name) }).ToArray()
            };
        }

        [CliCommand("map_import_ground_layer",
            "Build a Terrain Layer from a texture set folder (diffuse, GL normal, displacement, roughness, optional AO) with a packed mask " +
            "map (height in blue for height blending and parallax) and register it in the resource catalog as a surface.",
            Effect = CommandEffect.Additive)]
        public static object ImportGroundLayer(
            [CliArg("folder", "Assets folder with the texture set", Required = true)] string folder,
            [CliArg("name", "Layer name", Required = true)] string name,
            [CliArg("tile_size", "Texture tile size in meters")] float tileSize = 2.5f,
            [CliArg("tags", "Comma separated catalog tags")] string tags = "",
            [CliArg("themes", "Comma separated catalog themes")] string themes = "")
        {
            var layer = MapGround.ImportLayer(folder, name, tileSize);
            string path = AssetDatabase.GetAssetPath(layer);
            var record = MapResourceCommands.Register(path, "Surface", tags, themes);
            return new { path, tileSize, catalog = record };
        }

        [CliCommand("map_enable_reflections",
            "Add URP's screen-space reflection renderer feature to the active pipeline's Forward+ and Deferred renderers " +
            "(project setting; Forward/mobile renderers are left alone). Map atmospheres add the matching Volume override.",
            Effect = CommandEffect.Idempotent)]
        public static object EnableReflections()
        {
            string[] changed = MapGround.EnableScreenSpaceReflections();
            return new { changed, alreadyEnabled = changed.Length == 0 };
        }
    }
}
