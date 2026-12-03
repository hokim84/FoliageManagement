using System;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>Look of the ground on a map terrain: wet mud, standing water, parallax depth and exaggerated reflections.</summary>
    [Serializable]
    public struct MapGroundSettings
    {
        [Tooltip("How wet the mud layer is.")]
        [Range(0, 1)] public float wetness;
        [Tooltip("How wet every other layer is.")]
        [Range(0, 1)] public float otherWetness;
        [Tooltip("Water fills the mud layer height map below this level (0 = no puddles).")]
        [Range(0, 1)] public float puddleLevel;
        [Range(0.01f, 0.5f)] public float puddleSoftness;
        [Tooltip("How much wetness darkens the ground.")]
        [Range(0, 0.9f)] public float darkening;
        [Tooltip("Above 1 adds extra, exaggerated reflection and sun glint on wet surfaces.")]
        [Range(1, 4)] public float specularBoost;
        [Tooltip("Parallax occlusion depth in meters (0 = off).")]
        [Range(0, 0.25f)] public float parallaxDepth;
        [Tooltip("Parallax fades out up to this camera distance in meters.")]
        [Range(2, 60)] public float parallaxDistance;
        [Tooltip("Darkens and occludes the low parts of the layer height maps.")]
        [Range(0, 1)] public float cavity;
        [Tooltip("Animated rain ripples on standing water.")]
        [Range(0, 1)] public float ripple;
        [Tooltip("Colour multiplied onto the mud layer.")]
        public Color mudTint;
        [Tooltip("Strength of the glossy wet film (clear coat).")]
        [Range(0, 1)] public float wetFilm;
        [Tooltip("Hex-tiling: every layer texture is laid in randomly shifted and rotated cells so it does not repeat on a grid (0 = off). Scales the random rotation.")]
        [Range(0, 1)] public float antiTiling;
        [Tooltip("How sharply the hex cells blend; higher keeps more contrast in the overlaps.")]
        [Range(0, 1)] public float tilingContrast;
        [Tooltip("Hex cells per texture tile; lower keeps larger pieces of the texture intact.")]
        [Range(0.25f, 2)] public float tilingCells;
        [Tooltip("Large-scale variation of brightness, colour, wetness and water level across the map.")]
        [Range(0, 1)] public float macroVariation;
        [Tooltip("Size of the large-scale variation in meters.")]
        [Range(5, 150)] public float macroScale;
        [Tooltip("Breaks the borders between layers into irregular, height-driven patches.")]
        [Range(0, 1)] public float boundaryBreakup;

        public static MapGroundSettings Default => Preset("damp");

        public static readonly string[] PresetNames = { "dry_soil", "damp", "black_mud", "flooded" };

        public static string Describe(string preset) => preset switch
        {
            "dry_soil" => "Dry ground, a little relief, no water.",
            "damp" => "Damp mud with a few small puddles.",
            "black_mud" => "Black, wet tidal-flat mud: deep relief, glossy film and puddles in every hollow, exaggerated reflections.",
            "flooded" => "Waterlogged mud: wide standing water with rain ripples.",
            _ => ""
        };

        public static MapGroundSettings Preset(string name) => name switch
        {
            "dry_soil" => new MapGroundSettings
            {
                wetness = 0.1f, otherWetness = 0, puddleLevel = 0, puddleSoftness = 0.08f, darkening = 0.1f,
                specularBoost = 1, parallaxDepth = 0.03f, parallaxDistance = 15, cavity = 0.3f, ripple = 0,
                mudTint = Color.white, wetFilm = 0,
                antiTiling = 1, tilingContrast = 0.5f, tilingCells = 0.7f, macroVariation = 0.35f, macroScale = 28, boundaryBreakup = 0.5f
            },
            "damp" => new MapGroundSettings
            {
                wetness = 0.55f, otherWetness = 0.15f, puddleLevel = 0.15f, puddleSoftness = 0.06f, darkening = 0.3f,
                specularBoost = 1.3f, parallaxDepth = 0.05f, parallaxDistance = 16, cavity = 0.4f, ripple = 0,
                mudTint = new Color(0.85f, 0.82f, 0.8f), wetFilm = 0.4f,
                antiTiling = 1, tilingContrast = 0.5f, tilingCells = 0.7f, macroVariation = 0.5f, macroScale = 28, boundaryBreakup = 0.6f
            },
            "black_mud" => new MapGroundSettings
            {
                wetness = 1, otherWetness = 0.35f, puddleLevel = 0.3f, puddleSoftness = 0.05f, darkening = 0.55f,
                specularBoost = 2.2f, parallaxDepth = 0.09f, parallaxDistance = 18, cavity = 0.6f, ripple = 0,
                mudTint = new Color(0.38f, 0.33f, 0.3f), wetFilm = 0.85f,
                antiTiling = 1, tilingContrast = 0.5f, tilingCells = 0.7f, macroVariation = 0.5f, macroScale = 28, boundaryBreakup = 0.6f
            },
            "flooded" => new MapGroundSettings
            {
                wetness = 1, otherWetness = 0.5f, puddleLevel = 0.6f, puddleSoftness = 0.04f, darkening = 0.6f,
                specularBoost = 2.5f, parallaxDepth = 0.06f, parallaxDistance = 18, cavity = 0.4f, ripple = 0.5f,
                mudTint = new Color(0.4f, 0.36f, 0.32f), wetFilm = 1,
                antiTiling = 1, tilingContrast = 0.5f, tilingCells = 0.7f, macroVariation = 0.5f, macroScale = 28, boundaryBreakup = 0.6f
            },
            _ => throw new ArgumentException($"Unknown ground preset '{name}'. Choose one of: {string.Join(", ", PresetNames)}.")
        };
    }
}
