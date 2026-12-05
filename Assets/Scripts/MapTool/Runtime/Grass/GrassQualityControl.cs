using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    /// <summary>
    /// Applies a <see cref="GrassQuality"/> to some terrains while the game runs, and puts them back as they were.
    /// <list type="bullet">
    /// <item>Density: each terrain's Detail Density becomes the density it was set to × the quality's share.</item>
    /// <item>Distance: each terrain's Detail Distance becomes the quality's distance, never farther than it was set to.</item>
    /// <item>Shadows: the ShadowCaster pass of the procedural grass materials its detail layers use is turned off or on.</item>
    /// </list>
    /// Values are always worked out from what was there when the control was made, so applying again never compounds.
    /// The grass materials are shared assets: call <see cref="Restore"/> when done (the game world does on shutdown), or the
    /// editor keeps a disabled pass after Play.
    /// </summary>
    public sealed class GrassQualityControl
    {
        public const string ShaderName = "Planting Day/Procedural Grass";
        public const string ShadowPass = "ShadowCaster";

        private readonly struct TerrainSettings
        {
            public readonly Terrain Terrain;
            public readonly float Density, Distance;

            public TerrainSettings(Terrain terrain)
            {
                Terrain = terrain;
                Density = terrain.detailObjectDensity;
                Distance = terrain.detailObjectDistance;
            }
        }

        private readonly List<TerrainSettings> terrains = new List<TerrainSettings>();
        private readonly List<Material> materials = new List<Material>();
        private readonly List<bool> materialShadows = new List<bool>();

        /// <summary>A control for <paramref name="sceneTerrains"/>, remembering how they are set now.</summary>
        public GrassQualityControl(IEnumerable<Terrain> sceneTerrains)
        {
            foreach (Terrain terrain in sceneTerrains)
            {
                if (terrain == null || terrain.terrainData == null)
                    continue;
                terrains.Add(new TerrainSettings(terrain));
                foreach (DetailPrototype prototype in terrain.terrainData.detailPrototypes)
                {
                    if (!prototype.usePrototypeMesh || prototype.prototype == null)
                        continue;
                    foreach (Renderer renderer in prototype.prototype.GetComponentsInChildren<Renderer>(true))
                        foreach (Material material in renderer.sharedMaterials)
                            if (IsGrass(material) && !materials.Contains(material))
                            {
                                materials.Add(material);
                                materialShadows.Add(material.GetShaderPassEnabled(ShadowPass));
                            }
                }
            }
        }

        /// <summary>A control for every terrain in <paramref name="scene"/>.</summary>
        public static GrassQualityControl ForScene(Scene scene)
        {
            var found = new List<Terrain>();
            if (scene.IsValid() && scene.isLoaded)
                foreach (GameObject root in scene.GetRootGameObjects())
                    found.AddRange(root.GetComponentsInChildren<Terrain>(true));
            return new GrassQualityControl(found);
        }

        public static bool IsGrass(Material material) => material != null && material.shader != null && material.shader.name == ShaderName;

        /// <summary>The quality last applied (null before the first <see cref="Apply"/> and after <see cref="Restore"/>).</summary>
        public GrassQuality? Current { get; private set; }
        public int TerrainCount => terrains.Count;
        /// <summary>The procedural grass materials the terrains' detail layers use.</summary>
        public IReadOnlyList<Material> Materials => materials;

        public void Apply(GrassQuality quality)
        {
            foreach (TerrainSettings set in terrains)
            {
                if (set.Terrain == null)
                    continue;
                set.Terrain.detailObjectDensity = set.Density * quality.Density;
                set.Terrain.detailObjectDistance = Mathf.Min(set.Distance, quality.Distance);
            }
            for (int i = 0; i < materials.Count; i++)
                if (materials[i] != null)
                    materials[i].SetShaderPassEnabled(ShadowPass, materialShadows[i] && quality.Shadows);
            Current = quality;
        }

        /// <summary>Every terrain and material back as it was when the control was made.</summary>
        public void Restore()
        {
            foreach (TerrainSettings set in terrains)
            {
                if (set.Terrain == null)
                    continue;
                set.Terrain.detailObjectDensity = set.Density;
                set.Terrain.detailObjectDistance = set.Distance;
            }
            for (int i = 0; i < materials.Count; i++)
                if (materials[i] != null)
                    materials[i].SetShaderPassEnabled(ShadowPass, materialShadows[i]);
            Current = null;
        }
    }
}
