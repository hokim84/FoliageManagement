using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    public sealed class MapCaptureTests
    {
        // Set MAP_CAPTURE_OUTPUT to a folder to keep the PNGs for a visual check.
        private static readonly string OutputFolder = Environment.GetEnvironmentVariable("MAP_CAPTURE_OUTPUT");

        [Test]
        public void NewMapGetsSkyAmbientAndPostProcessing()
        {
            string name = $"AtmosphereTest-{Guid.NewGuid():N}";
            string folder = $"{MapWorkspace.MapsFolder}/{name}";
            Scene original = SceneManager.GetActiveScene();
            try
            {
                MapPipelineCommands.Create(name, 129, 397);
                var map = MapWorkspace.ActiveMap;
                Assert.That(RenderSettings.ambientMode, Is.EqualTo(AmbientMode.Trilight));
                Assert.That(AssetDatabase.GetAssetPath(RenderSettings.skybox), Is.EqualTo($"{folder}/Sky.mat"));
                var volume = map.GetComponentInChildren<Volume>();
                Assert.That(volume, Is.Not.Null);
                Assert.That(volume.isGlobal, Is.True);
                Assert.That(AssetDatabase.GetAssetPath(volume.sharedProfile), Is.EqualTo($"{folder}/Post Processing.asset"));
                Assert.That(volume.sharedProfile.components.Count, Is.GreaterThanOrEqualTo(4));
                Assert.That(map.GetComponentInChildren<ReflectionProbe>(), Is.Not.Null);
                Assert.That(map.GetComponentsInChildren<Light>().Length, Is.EqualTo(1));

                MapPipelineCommands.SetAtmosphere("golden_hour");
                Assert.That(map.GetComponentsInChildren<Light>().Length, Is.EqualTo(1));
                Assert.That(map.GetComponentsInChildren<Volume>().Length, Is.EqualTo(1));
                Assert.That(RenderSettings.fog, Is.True);
                MapPipelineCommands.SetAtmosphere("clear_day", 0);
                Assert.That(RenderSettings.fog, Is.False);
                Assert.Throws<ArgumentException>(() => MapPipelineCommands.SetAtmosphere("nonexistent"));
            }
            finally
            {
                Cleanup(original, name);
            }
        }

        [Test]
        public void BlackMudGroundIsDarkerAndConfigurable()
        {
            string name = $"GroundTest-{Guid.NewGuid():N}";
            Scene original = SceneManager.GetActiveScene();
            try
            {
                MapPipelineCommands.Create(name, 129, 397);
                var map = MapWorkspace.ActiveMap;
                var surface = map.Terrain.GetComponent<MapGroundSurface>();
                Assert.That(surface, Is.Not.Null, "New maps get a ground surface.");
                Assert.That(map.Terrain.basemapDistance, Is.GreaterThanOrEqualTo(1000));
                Assert.That(Shader.Find("Planting Day/Map Terrain"), Is.Not.Null);
                Assert.That(ShaderUtil.ShaderHasError(Shader.Find("Planting Day/Map Terrain")), Is.False);

                var view = new MapCapture.ViewSettings { azimuth = 30, elevation = 15, distance = 8 };
                MapPipelineCommands.SetGround("dry_soil", mudLayer: 0);
                float dry = MeanLuminance(MapCapture.Capture(map, "view", 256, false, view).png);
                var result = MapPipelineCommands.SetGround("black_mud", parallaxDepth: 0.12f);
                float wet = MeanLuminance(MapCapture.Capture(map, "view", 256, false, view).png);
                Assert.That(wet, Is.LessThan(dry), "Black mud should read darker than dry soil.");
                Assert.That(surface.Ground.parallaxDepth, Is.EqualTo(0.12f).Within(1e-4f));
                Assert.That(surface.Ground.puddleLevel, Is.EqualTo(MapGroundSettings.Preset("black_mud").puddleLevel));
                Assert.That(result, Is.Not.Null);
                Assert.Throws<ArgumentException>(() => MapPipelineCommands.SetGround("swamp"));
                Assert.Throws<ArgumentException>(() => MapPipelineCommands.SetGround("damp", wetness: 2));
            }
            finally
            {
                Cleanup(original, name);
            }
        }

        [Test]
        public void AntiTilingBreaksTilePeriod()
        {
            string name = $"TilingTest-{Guid.NewGuid():N}";
            string folder = $"{MapWorkspace.MapsFolder}/{name}";
            Scene original = SceneManager.GetActiveScene();
            try
            {
                MapPipelineCommands.Create(name, 129, 397);
                var map = MapWorkspace.ActiveMap;
                var source = AssetDatabase.LoadAssetAtPath<TerrainLayer>("Assets/Map Resources/Ground/Black Mud/Black Mud.terrainlayer");
                Assume.That(source, Is.Not.Null, "Needs the Black Mud ground layer.");
                const float tile = 4;
                var layer = UnityEngine.Object.Instantiate(source);
                layer.tileSize = new Vector2(tile, tile);
                layer.tileOffset = Vector2.zero;
                AssetDatabase.CreateAsset(layer, $"{folder}/Tiling Test.terrainlayer");
                TerrainData data = map.Terrain.terrainData;
                data.terrainLayers = new[] { layer };
                var weights = new float[data.alphamapHeight, data.alphamapWidth, 1];
                for (int z = 0; z < data.alphamapHeight; z++)
                    for (int x = 0; x < data.alphamapWidth; x++)
                        weights[z, x, 0] = 1;
                data.SetAlphamaps(0, 0, weights);

                // The top capture is orthographic over the whole terrain, so one texture tile is an exact pixel period.
                const int size = 1024;
                int period = Mathf.RoundToInt(tile / data.size.x * size);
                float Correlation(float antiTiling)
                {
                    MapPipelineCommands.SetGround("dry_soil", antiTiling: antiTiling, macroVariation: 0);
                    var png = MapCapture.Capture(map, "top", size, false, new MapCapture.ViewSettings()).png;
                    if (!string.IsNullOrEmpty(OutputFolder))
                        MapCapture.Save(png, Path.Combine(OutputFolder, $"tiling-{antiTiling}.png"));
                    return PeriodCorrelation(png, period);
                }
                float tiled = Correlation(0);
                float hex = Correlation(1);
                Assert.That(tiled, Is.GreaterThan(0.6f), $"Without anti-tiling the texture should repeat every tile (tiled {tiled:0.00}, hex {hex:0.00}).");
                Assert.That(hex, Is.LessThan(tiled * 0.5f), $"Hex-tiling should break the repeat (tiled {tiled:0.00}, hex {hex:0.00}).");
            }
            finally
            {
                Cleanup(original, name);
            }
        }

        // Normalized cross-correlation of the image with itself shifted by one period along X and along Y.
        // The image is high-passed first (minus a box blur one period wide) so terrain shading and wetness noise do not
        // count as repetition, and the bright grid lines and labels of the top capture are left out.
        private static float PeriodCorrelation(byte[] png, int period)
        {
            var texture = new Texture2D(2, 2);
            try
            {
                texture.LoadImage(png);
                int w = texture.width, h = texture.height;
                float[] l = texture.GetPixels().Select(p => p.r * 0.2126f + p.g * 0.7152f + p.b * 0.0722f).ToArray();
                float[] sorted = l.OrderBy(v => v).ToArray();
                float median = sorted[sorted.Length / 2];
                float[] deviations = l.Select(v => Math.Abs(v - median)).OrderBy(v => v).ToArray();
                float limit = 6 * deviations[deviations.Length / 2] + 0.02f;
                bool[] usable = l.Select(v => Math.Abs(v - median) < limit).ToArray();
                float[] high = Subtract(l, BoxBlur(l, w, h, period));

                float Shifted(int dx, int dy)
                {
                    int margin = period + 16;
                    double sa = 0, sb = 0, saa = 0, sbb = 0, sab = 0;
                    int n = 0;
                    for (int y = margin; y < h - margin - dy; y++)
                        for (int x = margin; x < w - margin - dx; x++)
                        {
                            int i = y * w + x, j = (y + dy) * w + x + dx;
                            if (!usable[i] || !usable[j])
                                continue;
                            double a = high[i], b = high[j];
                            sa += a; sb += b; saa += a * a; sbb += b * b; sab += a * b; n++;
                        }
                    double cov = sab / n - sa / n * (sb / n);
                    double va = saa / n - sa / n * (sa / n), vb = sbb / n - sb / n * (sb / n);
                    return (float)(cov / Math.Sqrt(Math.Max(va * vb, 1e-18)));
                }
                return (Shifted(period, 0) + Shifted(0, period)) * 0.5f;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static float[] Subtract(float[] a, float[] b) => a.Select((value, i) => value - b[i]).ToArray();

        // Separable box blur with the given radius (edges clamped).
        private static float[] BoxBlur(float[] source, int w, int h, int radius)
        {
            float[] Pass(float[] input, bool horizontal)
            {
                var output = new float[input.Length];
                int lines = horizontal ? h : w, length = horizontal ? w : h;
                for (int line = 0; line < lines; line++)
                {
                    float At(int k) => horizontal ? input[line * w + Mathf.Clamp(k, 0, w - 1)] : input[Mathf.Clamp(k, 0, h - 1) * w + line];
                    double sum = 0;
                    for (int k = -radius; k <= radius; k++)
                        sum += At(k);
                    for (int k = 0; k < length; k++)
                    {
                        output[horizontal ? line * w + k : k * w + line] = (float)(sum / (2 * radius + 1));
                        sum += At(k + radius + 1) - At(k - radius);
                    }
                }
                return output;
            }
            return Pass(Pass(source, true), false);
        }

        private static float MeanLuminance(byte[] png)
        {
            var texture = new Texture2D(2, 2);
            try
            {
                texture.LoadImage(png);
                // Lower half of the frame: the ground, not the sky.
                var pixels = texture.GetPixels(0, 0, texture.width, texture.height / 2);
                return pixels.Average(p => p.r * 0.2126f + p.g * 0.7152f + p.b * 0.0722f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void PoissonFoliageKeepsSpacingAndCapturesEveryMode()
        {
            string name = $"CaptureTest-{Guid.NewGuid():N}";
            Scene original = SceneManager.GetActiveScene();
            try
            {
                MapPipelineCommands.Create(name, 257, 397);
                MapPipelineCommands.GenerateHeights(amplitude: 6, flatHeight: 10, z: 0, depth: 0.72f);
                MapPipelineCommands.PaintSurface(3, 0.35f, 0.33f, 0.30f, 0.15f);
                MapPipelineCommands.PaintSurface(3, 0.48f, 0, 0.04f, 0.38f);
                MapPipelineCommands.SetPalette("mining_village");
                var entries = (Array)MapPipelineCommands.SearchPrefabs("worn wooden mining");
                float[] x = { 48, 64, 80 };
                for (int i = 0; i < entries.Length; i++)
                    MapPipelineCommands.PlacePrefab(Read<string>(entries.GetValue(i), "id"), x[i], 62, 180);
                MapPipelineCommands.ExcludeFoliage(39, 0, 50, 60);
                var north = MapPipelineCommands.AddFoliageRegion("North", "meadow_grass", 0, z: 0.5f, depth: 0.5f, spacing: 1.2f);
                var south = MapPipelineCommands.AddFoliageRegion("South", "meadow_grass", 0, depth: 0.5f, spacing: 1.2f,
                    density: 0.4f, clustering: 0.9f);
                MapPipelineCommands.BakeFoliage(Read<string>(north, "id"));
                MapPipelineCommands.BakeFoliage(Read<string>(south, "id"));
                MapPipelineCommands.SetRouteLandmarks(64, 3.2f, 64, 50);
                MapPipelineCommands.BakeNavigation();

                var layer = MapWorkspace.ActiveMap.GetComponent<MapFoliageLayer>();
                var points = layer.Baked.SelectMany(batch => batch.instances)
                    .Select(instance => new Vector2(instance.position.x, instance.position.z)).ToArray();
                Assert.That(points.Length, Is.GreaterThan(500));
                AssertMinimumSpacing(points, 1.2f);

                foreach (string mode in MapCapture.Modes)
                {
                    var result = MapCapture.Capture(MapWorkspace.ActiveMap, mode, 512, true,
                        new MapCapture.ViewSettings { azimuth = 20, elevation = 30 });
                    Assert.That(result.png, Is.Not.Null.And.Not.Empty, mode);
                    var texture = new Texture2D(2, 2);
                    try
                    {
                        Assert.That(texture.LoadImage(result.png), Is.True, mode);
                        Assert.That(texture.width, Is.EqualTo(512), mode);
                        var pixels = texture.GetPixels32();
                        Assert.That(pixels.Select(p => p.r + p.g * 256 + p.b * 65536).Distinct().Count(),
                            Is.GreaterThan(16), $"{mode} image is nearly uniform");
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(texture);
                    }
                    Assert.That(result.metrics, Is.Not.Null, mode);
                    if (!string.IsNullOrEmpty(OutputFolder))
                        MapCapture.Save(result.png, Path.Combine(OutputFolder, $"{mode}.png"));
                }

                var command = MapPipelineCommands.Capture("slope", 256);
                Assert.That(Read<string>(command, "base64"), Is.Not.Empty);
                Assert.Throws<ArgumentException>(() => MapPipelineCommands.Capture("unknown"));
            }
            finally
            {
                Cleanup(original, name);
            }
        }

        private static void AssertMinimumSpacing(Vector2[] points, float spacing)
        {
            var cells = points.GroupBy(p => Vector2Int.FloorToInt(p / spacing)).ToDictionary(g => g.Key, g => g.ToArray());
            float limit = spacing * spacing * 0.999f;
            foreach (var pair in cells)
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (cells.TryGetValue(pair.Key + new Vector2Int(dx, dz), out var neighbours))
                            foreach (Vector2 a in pair.Value)
                                foreach (Vector2 b in neighbours)
                                    if (a != b)
                                        Assert.That((a - b).sqrMagnitude, Is.GreaterThanOrEqualTo(limit));
        }

        private static void Cleanup(Scene original, string name)
        {
            string path = $"{MapWorkspace.MapsFolder}/{name}/{name}.unity";
            if (original.IsValid() && original.isLoaded)
                SceneManager.SetActiveScene(original);
            var scene = SceneManager.GetSceneByPath(path);
            if (scene.isLoaded)
                EditorSceneManager.CloseScene(scene, true);
            AssetDatabase.DeleteAsset($"{MapWorkspace.MapsFolder}/{name}");
        }

        private static T Read<T>(object result, string name) =>
            (T)result.GetType().GetProperty(name).GetValue(result);
    }
}
