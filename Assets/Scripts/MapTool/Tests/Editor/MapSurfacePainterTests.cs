using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    public sealed class MapSurfacePainterTests
    {
        [Test]
        public void PaintedSurfacesGetNaturalEdgesAndRoadsKeepTheirLine()
        {
            string name = $"PaintTest-{Guid.NewGuid():N}";
            Scene original = SceneManager.GetActiveScene();
            try
            {
                MapPipelineCommands.Create(name, 129, 397);
                TerrainData data = MapWorkspace.ActiveMap.Terrain.terrainData;
                Assume.That(data.alphamapLayers, Is.GreaterThanOrEqualTo(3));
                int resolution = data.alphamapResolution;

                // Crisp: a straight left edge, the same column on every row.
                MapPipelineCommands.PaintSurface(0, 0, 0, 1, 1, edge: 0, breakup: 0);
                MapPipelineCommands.PaintSurface(1, 0.25f, 0.25f, 0.5f, 0.5f, edge: 0, breakup: 0);
                float[,,] crisp = data.GetAlphamaps(0, 0, resolution, resolution);
                Assert.That(EdgeColumns(crisp, 1, resolution).Distinct().Count(), Is.EqualTo(1));

                // Default: soft and irregular.
                MapPipelineCommands.PaintSurface(0, 0, 0, 1, 1, edge: 0, breakup: 0);
                MapPipelineCommands.PaintSurface(1, 0.25f, 0.25f, 0.5f, 0.5f);
                float[,,] natural = data.GetAlphamaps(0, 0, resolution, resolution);
                AssertNormalized(natural, resolution);
                float[] columns = EdgeColumns(natural, 1, resolution).Select(c => (float)c).ToArray();
                Assert.That(StandardDeviation(columns), Is.GreaterThan(1.5f), "The painted outline should wander.");
                Assert.That(Enumerable.Range(0, resolution).Any(x => natural[resolution / 2, x, 1] > 0.05f && natural[resolution / 2, x, 1] < 0.95f),
                    Is.True, "The outline should be soft.");

                // Naturalize: the square's border wanders, a protected road keeps its line.
                MapPipelineCommands.PaintSurface(0, 0, 0, 1, 1, edge: 0, breakup: 0);
                MapPipelineCommands.PaintSurface(1, 0.25f, 0.25f, 0.5f, 0.5f, edge: 0, breakup: 0);
                MapPipelineCommands.PaintSurface(2, 0, 0.84f, 1, 0.06f, edge: 0, breakup: 0);
                MapPipelineCommands.NaturalizeSurfaces(protectLayers: "2");
                float[,,] blended = data.GetAlphamaps(0, 0, resolution, resolution);
                AssertNormalized(blended, resolution);
                Assert.That(StandardDeviation(EdgeColumns(blended, 1, resolution).Select(c => (float)c).ToArray()), Is.GreaterThan(1.5f));
                int roadRow = Mathf.RoundToInt(0.87f * resolution);
                Assert.That(Enumerable.Range(0, resolution).Min(x => blended[roadRow, x, 2]), Is.GreaterThan(0.9f),
                    "The protected road should stay continuous along its centre line.");

                Assert.Throws<ArgumentException>(() => MapPipelineCommands.PaintSurface(1, 0, 0, 0.5f, 0.5f, shape: "star"));
                Assert.Throws<ArgumentException>(() => MapPipelineCommands.NaturalizeSurfaces(protectLayers: "9"));
            }
            finally
            {
                string path = $"{MapWorkspace.MapsFolder}/{name}/{name}.unity";
                if (original.IsValid() && original.isLoaded)
                    SceneManager.SetActiveScene(original);
                var scene = SceneManager.GetSceneByPath(path);
                if (scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
                AssetDatabase.DeleteAsset($"{MapWorkspace.MapsFolder}/{name}");
            }
        }

        // For the rows through the middle of the painted square: the first column where the layer passes 0.5.
        private static int[] EdgeColumns(float[,,] weights, int layer, int resolution) =>
            Enumerable.Range(resolution * 3 / 8, resolution / 4)
                .Select(z => Enumerable.Range(0, resolution / 2).FirstOrDefault(x => weights[z, x, layer] >= 0.5f)).ToArray();

        private static void AssertNormalized(float[,,] weights, int resolution)
        {
            int layers = weights.GetLength(2);
            for (int z = 0; z < resolution; z += 7)
                for (int x = 0; x < resolution; x += 7)
                {
                    float sum = 0;
                    for (int l = 0; l < layers; l++)
                        sum += weights[z, x, l];
                    Assert.That(sum, Is.EqualTo(1).Within(0.01f));
                }
        }

        private static float StandardDeviation(float[] values)
        {
            float mean = values.Average();
            return Mathf.Sqrt(values.Average(v => (v - mean) * (v - mean)));
        }
    }
}
