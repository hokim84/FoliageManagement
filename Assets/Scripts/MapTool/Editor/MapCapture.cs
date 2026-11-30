using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PWTA.MapTool
{
    /// <summary>
    /// Images of a map for people and agents: rendered top-down or oblique views, and analysis layers
    /// (height, slope, surface, foliage, navigation). Top-down images put north (+Z) up and east (+X)
    /// right, with labelled world-coordinate grid lines and placement outlines.
    /// </summary>
    public static class MapCapture
    {
        public static readonly string[] Modes = { "top", "view", "height", "slope", "surface", "foliage", "navigation" };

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

        public static Result Capture(MapTerrainRoot map, string mode, int size, bool overlay, ViewSettings view)
        {
            TerrainData data = MapWorkspace.GetData(map);
            mode = (mode ?? "top").Trim().ToLowerInvariant();
            if (!Modes.Contains(mode))
                throw new ArgumentException($"Unknown capture mode '{mode}'. Choose one of: {string.Join(", ", Modes)}.");
            if (size < 128 || size > 2048)
                throw new ArgumentException("Choose an image size from 128 to 2048 pixels.");

            Vector3 terrainSize = data.size;
            int width, height;
            if (mode == "view")
            {
                width = size;
                height = Mathf.RoundToInt(size * 9 / 16f);
            }
            else if (terrainSize.x >= terrainSize.z)
            {
                width = size;
                height = Mathf.Max(1, Mathf.RoundToInt(size * terrainSize.z / terrainSize.x));
            }
            else
            {
                height = size;
                width = Mathf.Max(1, Mathf.RoundToInt(size * terrainSize.x / terrainSize.z));
            }

            var result = new Result { mode = mode, width = width, height = height };
            Color32[] pixels;
            switch (mode)
            {
                case "top":
                    pixels = RenderTop(map, data, width, height);
                    result.metrics = new { atmosphere = MapAtmosphere.Describe(map) };
                    break;
                case "view":
                    pixels = RenderView(map, data, width, height, view, out object camera);
                    result.metrics = new { camera };
                    break;
                case "height":
                    pixels = HeightImage(map, data, width, height, out result.legend, out result.metrics);
                    break;
                case "slope":
                    pixels = SlopeImage(map, data, width, height, out result.legend, out result.metrics);
                    break;
                case "surface":
                    pixels = SurfaceImage(data, width, height, out result.legend, out result.metrics);
                    break;
                case "foliage":
                    pixels = FoliageImage(map, data, width, height, out result.legend, out result.metrics);
                    break;
                default:
                    pixels = NavigationImage(map, data, width, height, out result.legend, out result.metrics);
                    break;
            }

            float gridStep = 0;
            if (mode != "view")
            {
                var frame = new Frame(map, data, width, height);
                gridStep = GridStep(Mathf.Max(terrainSize.x, terrainSize.z));
                if (mode == "foliage")
                    DrawFoliageAreas(frame, pixels, map);
                if (overlay)
                    DrawPlacements(frame, pixels, map);
                DrawGrid(frame, pixels, gridStep);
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

            Vector3 origin = map.Terrain.GetPosition();
            result.orientation = mode == "view"
                ? "Perspective view; see metrics.camera for where it looks from."
                : $"Top-down. North (+Z) is up, east (+X) is right. World X {origin.x:0}–{origin.x + terrainSize.x:0} m, " +
                  $"Z {origin.z:0}–{origin.z + terrainSize.z:0} m. Labelled grid lines every {gridStep:0.#} m." +
                  (overlay ? " White outlines are prefab footprints, yellow dots their entrances, cyan/magenta squares the route entrance/plaza." : "");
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

        // ---------- Rendered views ----------

        private static Color32[] RenderTop(MapTerrainRoot map, TerrainData data, int width, int height)
        {
            Vector3 size = data.size;
            Vector3 origin = map.Terrain.GetPosition();
            return RenderCamera(map, width, height, size.magnitude, camera =>
            {
                camera.orthographic = true;
                camera.orthographicSize = size.z / 2;
                camera.aspect = size.x / size.z;
                camera.transform.SetPositionAndRotation(
                    origin + new Vector3(size.x / 2, size.y + 60, size.z / 2), Quaternion.Euler(90, 0, 0));
                camera.nearClipPlane = 1;
                camera.farClipPlane = size.y + 200;
            }, fog: false);
        }

        private static Color32[] RenderView(MapTerrainRoot map, TerrainData data, int width, int height,
            ViewSettings view, out object description)
        {
            Vector3 size = data.size;
            Vector3 origin = map.Terrain.GetPosition();
            Vector2 target = view.target ?? new Vector2(origin.x + size.x / 2, origin.z + size.z / 2);
            float u = Mathf.Clamp01((target.x - origin.x) / size.x), v = Mathf.Clamp01((target.y - origin.z) / size.z);
            var focus = new Vector3(target.x, origin.y + data.GetInterpolatedHeight(u, v), target.y);
            float distance = view.distance > 0 ? view.distance : new Vector2(size.x, size.z).magnitude * 0.8f;
            if (!(view.elevation >= 5 && view.elevation <= 89))
                throw new ArgumentException("Choose a view elevation from 5 to 89 degrees.");
            // Azimuth is the compass direction the camera looks toward: 0 north, 90 east.
            var rotation = Quaternion.Euler(view.elevation, view.azimuth, 0);
            Vector3 position = focus - rotation * Vector3.forward * distance;
            float minimumY = origin.y + SampleWorld(map, data, position) + 2;
            position.y = Mathf.Max(position.y, minimumY);
            description = new
            {
                position = new { position.x, position.y, position.z },
                lookingAt = new { focus.x, focus.y, focus.z },
                view.azimuth, view.elevation, distance, fieldOfView = 50
            };
            return RenderCamera(map, width, height, distance + size.magnitude, camera =>
            {
                camera.orthographic = false;
                camera.fieldOfView = 50;
                camera.aspect = (float)width / height;
                camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus - position));
                camera.nearClipPlane = 0.3f;
                camera.farClipPlane = distance + size.magnitude * 2;
            });
        }

        private static Color32[] RenderCamera(MapTerrainRoot map, int width, int height, float shadowDistance,
            Action<Camera> setup, bool fog = true)
        {
            var holder = new GameObject("Map Capture Camera") { hideFlags = HideFlags.HideAndDontSave };
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float previousShadowDistance = pipeline != null ? pipeline.shadowDistance : 0;
            float previousLodBias = QualitySettings.lodBias;
            RenderTexture target = null;
            RenderTexture previousActive = RenderTexture.active;
            // Camera.scene does not restrict SRP rendering, so other open scenes (often other maps at the
            // same origin) are hidden for the capture. Lighting comes from the active scene, so the map is made active.
            var hidden = new List<GameObject>();
            var previousScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            bool previousFog = RenderSettings.fog;
            try
            {
                for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                {
                    var scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                    if (!scene.isLoaded || scene == map.gameObject.scene)
                        continue;
                    foreach (GameObject root in scene.GetRootGameObjects())
                        if (root.activeSelf)
                        {
                            root.SetActive(false);
                            hidden.Add(root);
                        }
                }
                UnityEngine.SceneManagement.SceneManager.SetActiveScene(map.gameObject.scene);
                if (!fog)
                    RenderSettings.fog = false;

                var camera = holder.AddComponent<Camera>();
                camera.enabled = false;
                camera.scene = map.gameObject.scene;
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.backgroundColor = new Color(0.2f, 0.22f, 0.24f);
                setup(camera);
                var cameraData = camera.GetUniversalAdditionalCameraData();
                cameraData.renderPostProcessing = true;
                cameraData.renderShadows = true;
                cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

                if (pipeline != null)
                    pipeline.shadowDistance = Mathf.Max(previousShadowDistance, shadowDistance);
                QualitySettings.lodBias = Mathf.Max(previousLodBias, 8);

                target = RenderTexture.GetTemporary(width, height, 24);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                try
                {
                    texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    texture.Apply(false);
                    Color32[] pixels = texture.GetPixels32();
                    for (int i = 0; i < pixels.Length; i++)
                        pixels[i].a = 255;
                    return pixels;
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(texture);
                }
            }
            finally
            {
                RenderSettings.fog = previousFog;
                if (previousScene.IsValid() && previousScene.isLoaded)
                    UnityEngine.SceneManagement.SceneManager.SetActiveScene(previousScene);
                foreach (GameObject root in hidden)
                    if (root != null)
                        root.SetActive(true);
                RenderTexture.active = previousActive;
                if (target != null)
                    RenderTexture.ReleaseTemporary(target);
                if (pipeline != null)
                    pipeline.shadowDistance = previousShadowDistance;
                QualitySettings.lodBias = previousLodBias;
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        // ---------- Analysis layers ----------

        private static Color32[] HeightImage(MapTerrainRoot map, TerrainData data, int width, int height,
            out object legend, out object metrics)
        {
            var heights = Sample(data, width, height, (u, v) => data.GetInterpolatedHeight(u, v));
            float min = heights.Min(), max = heights.Max(), mean = heights.Average();
            float range = Mathf.Max(0.01f, max - min);
            float contour = NiceStep(range / 10);
            var pixels = new Color32[width * height];
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                {
                    int i = z * width + x;
                    float t = (heights[i] - min) / range;
                    Color color = HeightRamp(t) * Shade(data, x, z, width, height);
                    if (IsContour(heights, x, z, width, height, contour))
                        color = Color.Lerp(color, Color.black, 0.35f);
                    pixels[i] = (Color32)color;
                }
            legend = new
            {
                colors = "dark green = lowest, through tan and brown, to white = highest; hill shading lit from the north-west",
                contourInterval = contour, minimum = min, maximum = max
            };
            metrics = new { minimum = Round(min), maximum = Round(max), mean = Round(mean), relief = Round(max - min) };
            return pixels;
        }

        private static readonly (float Max, Color Color, string Label)[] SlopeBands =
        {
            (10, new Color(0.18f, 0.45f, 0.24f), "0–10° flat"),
            (20, new Color(0.45f, 0.68f, 0.3f), "10–20° gentle"),
            (30, new Color(0.93f, 0.82f, 0.32f), "20–30° moderate"),
            (40, new Color(0.93f, 0.52f, 0.22f), "30–40° steep"),
            (90, new Color(0.8f, 0.2f, 0.2f), "40°+ cliff"),
        };

        private static Color32[] SlopeImage(MapTerrainRoot map, TerrainData data, int width, int height,
            out object legend, out object metrics)
        {
            var slopes = Sample(data, width, height, (u, v) => data.GetSteepness(u, v));
            var counts = new int[SlopeBands.Length];
            float navigationLimit = map.TryGetComponent<MapNavigation>(out var navigation) ? navigation.maximumSlope : 40;
            int aboveLimit = 0;
            var pixels = new Color32[width * height];
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                {
                    int i = z * width + x;
                    int band = Array.FindIndex(SlopeBands, b => slopes[i] < b.Max);
                    if (band < 0) band = SlopeBands.Length - 1;
                    counts[band]++;
                    if (slopes[i] > navigationLimit) aboveLimit++;
                    pixels[i] = (Color32)(SlopeBands[band].Color * Mathf.Lerp(0.75f, 1.1f, Shade(data, x, z, width, height)));
                }
            float total = width * height;
            legend = SlopeBands.Select(b => (object)new { range = b.Label, color = Hex(b.Color) }).ToArray();
            metrics = new
            {
                percentByBand = SlopeBands.Select((b, i) => (object)new { range = b.Label, percent = Round(counts[i] * 100 / total) }).ToArray(),
                navigationMaximumSlope = navigationLimit,
                percentTooSteepToWalk = Round(aboveLimit * 100 / total),
                meanSlope = Round(slopes.Average())
            };
            return pixels;
        }

        private static Color32[] SurfaceImage(TerrainData data, int width, int height, out object legend, out object metrics)
        {
            TerrainLayer[] layers = data.terrainLayers;
            if (layers.Length == 0)
                throw new InvalidOperationException("The terrain has no Terrain Layers to show.");
            var colors = layers.Select(LayerColor).ToArray();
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
                    color *= Mathf.Lerp(0.7f, 1.1f, Shade(data, x, z, width, height));
                    color.a = 1;
                    pixels[z * width + x] = (Color32)color;
                }
            double sum = Math.Max(1e-6, coverage.Sum());
            legend = layers.Select((layer, i) => (object)new
            {
                index = i, name = layer != null ? layer.name : "(missing)", color = Hex(colors[i])
            }).ToArray();
            metrics = new
            {
                percentByLayer = layers.Select((layer, i) => (object)new
                {
                    index = i, name = layer != null ? layer.name : "(missing)", percent = Round((float)(coverage[i] * 100 / sum))
                }).ToArray()
            };
            return pixels;
        }

        private static Color32[] FoliageImage(MapTerrainRoot map, TerrainData data, int width, int height,
            out object legend, out object metrics)
        {
            Vector3 size = data.size;
            Vector3 origin = map.Terrain.GetPosition();
            var layer = map.GetComponent<MapFoliageLayer>();
            const float bin = 2;
            int binsX = Mathf.CeilToInt(size.x / bin), binsZ = Mathf.CeilToInt(size.z / bin);
            var bins = new int[binsX * binsZ];
            var regionMetrics = new List<object>();
            int total = 0;

            void Count(IEnumerable<MapFoliageInstance> instances)
            {
                foreach (var instance in instances)
                {
                    int bx = Mathf.FloorToInt((instance.position.x - origin.x) / bin);
                    int bz = Mathf.FloorToInt((instance.position.z - origin.z) / bin);
                    if (bx < 0 || bz < 0 || bx >= binsX || bz >= binsZ)
                        continue;
                    bins[bz * binsX + bx]++;
                    total++;
                }
            }

            if (layer != null)
            {
                Count(layer.Manual);
                foreach (var region in layer.regions.Where(region => region != null))
                {
                    var baked = layer.Baked.FirstOrDefault(batch => batch.regionId == region.Id);
                    int count = baked?.instances.Count ?? 0;
                    if (baked != null)
                        Count(baked.instances);
                    float area = region.normalizedBounds.width * size.x * region.normalizedBounds.height * size.z;
                    regionMetrics.Add(new
                    {
                        id = region.Id, name = region.label, instances = count, baked = baked != null,
                        perHundredSquareMeters = Round(count * 100 / Mathf.Max(1, area)),
                        prefab = region.prefab != null ? region.prefab.name : null
                    });
                }
            }

            int occupied = bins.Count(value => value > 0);
            // Average over a 6 m window so clumps and clearings read as a density field rather than noise.
            var smooth = new float[bins.Length];
            for (int z = 0; z < binsZ; z++)
                for (int x = 0; x < binsX; x++)
                {
                    float sum = 0;
                    int samples = 0;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, nz = z + dz;
                            if (nx < 0 || nz < 0 || nx >= binsX || nz >= binsZ)
                                continue;
                            sum += bins[nz * binsX + nx];
                            samples++;
                        }
                    smooth[z * binsX + x] = sum / samples / (bin * bin);
                }
            var nonEmpty = smooth.Where(value => value > 0).OrderBy(value => value).ToArray();
            float maxDensity = nonEmpty.Length > 0 ? Mathf.Max(0.01f, nonEmpty[(int)((nonEmpty.Length - 1) * 0.98f)]) : 1;
            var pixels = new Color32[width * height];
            var dense = new Color(0.08f, 0.42f, 0.12f);
            var sparse = new Color(0.72f, 0.86f, 0.42f);
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                {
                    float shade = Shade(data, x, z, width, height);
                    Color color = new Color(0.55f, 0.53f, 0.5f) * Mathf.Lerp(0.65f, 1.05f, shade);
                    float fx = Mathf.Clamp((x + 0.5f) / width * binsX - 0.5f, 0, binsX - 1);
                    float fz = Mathf.Clamp((z + 0.5f) / height * binsZ - 0.5f, 0, binsZ - 1);
                    int x0 = (int)fx, z0 = (int)fz, x1 = Mathf.Min(x0 + 1, binsX - 1), z1 = Mathf.Min(z0 + 1, binsZ - 1);
                    float value = Mathf.Lerp(
                        Mathf.Lerp(smooth[z0 * binsX + x0], smooth[z0 * binsX + x1], fx - x0),
                        Mathf.Lerp(smooth[z1 * binsX + x0], smooth[z1 * binsX + x1], fx - x0), fz - z0);
                    float t = Mathf.Clamp01(value / maxDensity);
                    if (t > 0.02f)
                        color = Color.Lerp(color, Color.Lerp(sparse, dense, t) * Mathf.Lerp(0.8f, 1.05f, shade),
                            Mathf.Clamp01(t * 3));
                    color.a = 1;
                    pixels[z * width + x] = (Color32)color;
                }
            legend = new
            {
                colors = "grey = no foliage; light green = sparse, dark green = dense (averaged over 6 m)",
                outlines = "cyan = foliage rule regions, magenta = exclusion zones",
                densestInstancesPerSquareMeter = Round(maxDensity)
            };
            metrics = new
            {
                totalInstances = total,
                manualInstances = layer != null ? layer.Manual.Count : 0,
                percentOfTerrainCovered = Round(occupied * 100f / Mathf.Max(1, bins.Length)),
                regions = regionMetrics.ToArray(),
                exclusionZones = layer != null ? layer.exclusionZonesXZ.Count : 0
            };
            return pixels;
        }

        private static Color32[] NavigationImage(MapTerrainRoot map, TerrainData data, int width, int height,
            out object legend, out object metrics)
        {
            var navigation = map.GetComponent<MapNavigation>();
            var grid = navigation != null ? navigation.Grid : null;
            if (grid == null)
                throw new InvalidOperationException("Bake navigation before capturing the navigation layer.");

            // Flood fill from the entrance so walkable cells that cannot be reached stand out.
            var reachable = new bool[grid.Width * grid.Depth];
            var entrance = new Vector3(navigation.entranceXZ.x, 0, navigation.entranceXZ.y);
            Vector2Int start = CellOf(grid, map, entrance);
            bool entranceOpen = start.x >= 0 && grid.BlockAt(start.x, start.y) == NavigationBlock.None;
            if (entranceOpen)
            {
                var queue = new Queue<Vector2Int>();
                queue.Enqueue(start);
                reachable[start.y * grid.Width + start.x] = true;
                var steps = new[] { Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down };
                while (queue.Count > 0)
                {
                    var cell = queue.Dequeue();
                    for (int d = 0; d < 4; d++)
                    {
                        if (!grid.CanStep(cell.x, cell.y, d))
                            continue;
                        var next = cell + steps[d];
                        int index = next.y * grid.Width + next.x;
                        if (next.x < 0 || next.y < 0 || next.x >= grid.Width || next.y >= grid.Depth || reachable[index] ||
                            grid.BlockAt(next.x, next.y) != NavigationBlock.None)
                            continue;
                        reachable[index] = true;
                        queue.Enqueue(next);
                    }
                }
            }

            int walkable = 0, reached = 0, edgeLimited = 0;
            var cellColors = new Color[grid.Width * grid.Depth];
            for (int z = 0; z < grid.Depth; z++)
                for (int x = 0; x < grid.Width; x++)
                {
                    int i = z * grid.Width + x;
                    NavigationBlock block = grid.BlockAt(x, z);
                    if (block != NavigationBlock.None)
                    {
                        cellColors[i] = (block & NavigationBlock.Manual) != 0 ? new Color(0.84f, 0.25f, 0.79f) :
                            (block & NavigationBlock.Hole) != 0 ? new Color(0.24f, 0.52f, 0.9f) :
                            (block & NavigationBlock.Prefab) != 0 ? new Color(0.87f, 0.28f, 0.27f) : new Color(0.43f, 0.43f, 0.43f);
                        continue;
                    }
                    walkable++;
                    bool limited = false;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + (d == 0 ? 1 : d == 2 ? -1 : 0), nz = z + (d == 1 ? 1 : d == 3 ? -1 : 0);
                        if (nx >= 0 && nz >= 0 && nx < grid.Width && nz < grid.Depth &&
                            grid.BlockAt(nx, nz) == NavigationBlock.None && !grid.CanStep(x, z, d))
                            limited = true;
                    }
                    if (limited) edgeLimited++;
                    if (reachable[i]) reached++;
                    cellColors[i] = limited ? new Color(0.95f, 0.58f, 0.18f) :
                        reachable[i] ? new Color(0.3f, 0.62f, 0.36f) : new Color(0.33f, 0.24f, 0.45f);
                }

            var pixels = new Color32[width * height];
            Vector3 origin = map.Terrain.GetPosition();
            Vector3 size = data.size;
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                {
                    var world = new Vector3(origin.x + (x + 0.5f) / width * size.x, 0, origin.z + (z + 0.5f) / height * size.z);
                    Vector2Int cell = CellOf(grid, map, world);
                    Color color = cell.x < 0 ? new Color(0.2f, 0.2f, 0.2f) : cellColors[cell.y * grid.Width + cell.x];
                    color *= Mathf.Lerp(0.8f, 1.05f, Shade(data, x, z, width, height));
                    color.a = 1;
                    pixels[z * width + x] = (Color32)color;
                }

            // Routes from the entrance to the plaza and each prefab entrance.
            var frame = new Frame(map, data, width, height);
            var destinations = new List<(string Name, Vector3 Point)>
                { ("Plaza", new Vector3(navigation.plazaXZ.x, 0, navigation.plazaXZ.y)) };
            foreach (var placement in map.GetComponentsInChildren<MapPrefabPlacement>())
                if (placement.Settings.hasEntrance)
                    destinations.Add((placement.name, placement.EntrancePosition));
            var routes = new List<object>();
            var path = new List<Vector3>();
            foreach (var destination in destinations)
            {
                bool found = grid.TryFindPath(entrance, destination.Point, path);
                if (found)
                    for (int i = 1; i < path.Count; i++)
                        frame.Line(pixels, path[i - 1], path[i], new Color32(255, 255, 255, 255), 2);
                Vector2Int cell = CellOf(grid, map, destination.Point);
                bool destinationReachable = cell.x >= 0 && reachable[cell.y * grid.Width + cell.x];
                routes.Add(new { name = destination.Name, reachable = found, inReachableArea = destinationReachable });
            }

            legend = new
            {
                green = "walkable and reachable from the entrance",
                orange = "walkable, but slope or step blocks moving to at least one neighbour",
                purple = "walkable but NOT reachable from the entrance (look here for breaks)",
                red = "prefab footprint", blue = "terrain hole", magenta = "manual mask", grey = "map boundary",
                whiteLines = "routes from the entrance"
            };
            metrics = new
            {
                cellSize = grid.CellSize,
                percentWalkable = Round(walkable * 100f / Mathf.Max(1, grid.Width * grid.Depth)),
                percentOfWalkableReachable = Round(reached * 100f / Mathf.Max(1, walkable)),
                slopeOrStepLimitedCells = edgeLimited,
                entranceOpen,
                routes = routes.ToArray()
            };
            return pixels;
        }

        // ---------- Overlays ----------

        private sealed class Frame
        {
            public readonly Vector3 origin, size;
            public readonly int width, height;

            public Frame(MapTerrainRoot map, TerrainData data, int width, int height)
            {
                origin = map.Terrain.GetPosition();
                size = data.size;
                this.width = width;
                this.height = height;
            }

            public Vector2 ToPixel(Vector3 world) => new Vector2(
                (world.x - origin.x) / size.x * width, (world.z - origin.z) / size.z * height);

            public Vector2 ToPixel(float worldX, float worldZ) => ToPixel(new Vector3(worldX, 0, worldZ));

            public void Line(Color32[] pixels, Vector3 a, Vector3 b, Color32 color, int thickness = 1) =>
                Line(pixels, ToPixel(a), ToPixel(b), color, thickness);

            public void Line(Color32[] pixels, Vector2 a, Vector2 b, Color32 color, int thickness = 1)
            {
                int steps = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y))) + 1;
                for (int s = 0; s <= steps; s++)
                {
                    Vector2 p = Vector2.Lerp(a, b, s / (float)steps);
                    Dot(pixels, Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y), thickness, color);
                }
            }

            public void Outline(Color32[] pixels, Rect worldXZ, Color32 color, int thickness = 1)
            {
                Vector2 a = ToPixel(worldXZ.xMin, worldXZ.yMin), b = ToPixel(worldXZ.xMax, worldXZ.yMin);
                Vector2 c = ToPixel(worldXZ.xMax, worldXZ.yMax), d = ToPixel(worldXZ.xMin, worldXZ.yMax);
                Line(pixels, a, b, color, thickness);
                Line(pixels, b, c, color, thickness);
                Line(pixels, c, d, color, thickness);
                Line(pixels, d, a, color, thickness);
            }

            public void Dot(Color32[] pixels, int x, int y, int radius, Color32 color)
            {
                int r = Mathf.Max(0, radius - 1);
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                        Set(pixels, x + dx, y + dy, color);
            }

            public void Set(Color32[] pixels, int x, int y, Color32 color)
            {
                if (x >= 0 && y >= 0 && x < width && y < height)
                    pixels[y * width + x] = color;
            }
        }

        private static void DrawFoliageAreas(Frame frame, Color32[] pixels, MapTerrainRoot map)
        {
            var layer = map.GetComponent<MapFoliageLayer>();
            if (layer == null)
                return;
            TerrainData data = map.Terrain.terrainData;
            Vector3 origin = map.Terrain.GetPosition();
            foreach (var region in layer.regions.Where(region => region != null))
            {
                Rect n = region.normalizedBounds;
                frame.Outline(pixels, new Rect(origin.x + n.xMin * data.size.x, origin.z + n.yMin * data.size.z,
                    n.width * data.size.x, n.height * data.size.z), new Color32(70, 220, 235, 255), 2);
            }
            foreach (Rect zone in layer.exclusionZonesXZ)
                frame.Outline(pixels, zone, new Color32(230, 70, 210, 255), 2);
        }

        private static void DrawPlacements(Frame frame, Color32[] pixels, MapTerrainRoot map)
        {
            int thickness = Mathf.Max(1, frame.width / 512);
            foreach (var placement in map.GetComponentsInChildren<MapPrefabPlacement>())
            {
                Vector3[] corners = placement.FootprintCorners();
                for (int i = 0; i < corners.Length; i++)
                    frame.Line(pixels, corners[i], corners[(i + 1) % corners.Length], new Color32(255, 255, 255, 255), thickness);
                if (placement.Settings.hasEntrance)
                {
                    Vector2 p = frame.ToPixel(placement.EntrancePosition);
                    frame.Dot(pixels, (int)p.x, (int)p.y, thickness + 2, new Color32(255, 215, 40, 255));
                }
            }
            if (map.TryGetComponent<MapNavigation>(out var navigation))
            {
                Vector2 entrance = frame.ToPixel(navigation.entranceXZ.x, navigation.entranceXZ.y);
                Vector2 plaza = frame.ToPixel(navigation.plazaXZ.x, navigation.plazaXZ.y);
                frame.Dot(pixels, (int)entrance.x, (int)entrance.y, thickness + 3, new Color32(40, 230, 255, 255));
                frame.Dot(pixels, (int)plaza.x, (int)plaza.y, thickness + 3, new Color32(255, 60, 200, 255));
            }
        }

        private static void DrawGrid(Frame frame, Color32[] pixels, float step)
        {
            int scale = Mathf.Max(1, frame.width / 384);
            var line = new Color32(255, 255, 255, 70);
            float originX = frame.origin.x, originZ = frame.origin.z;
            float maxX = originX + frame.size.x, maxZ = originZ + frame.size.z;

            for (float x = Mathf.Ceil(originX / step) * step; x <= maxX + 0.01f; x += step)
            {
                int px = Mathf.Clamp(Mathf.RoundToInt(frame.ToPixel(x, 0).x), 0, frame.width - 1);
                for (int y = 0; y < frame.height; y++)
                    Blend(pixels, frame, px, y, line);
                DrawNumber(pixels, frame, Mathf.RoundToInt(x), px + 2 * scale, 2 * scale, scale);
            }
            for (float z = Mathf.Ceil(originZ / step) * step; z <= maxZ + 0.01f; z += step)
            {
                int py = Mathf.Clamp(Mathf.RoundToInt(frame.ToPixel(0, z).y), 0, frame.height - 1);
                for (int x = 0; x < frame.width; x++)
                    Blend(pixels, frame, x, py, line);
                if (z > originZ + 0.01f)
                    DrawNumber(pixels, frame, Mathf.RoundToInt(z), 2 * scale, py + 2 * scale, scale);
            }
        }

        private static void Blend(Color32[] pixels, Frame frame, int x, int y, Color32 color)
        {
            if (x < 0 || y < 0 || x >= frame.width || y >= frame.height)
                return;
            int i = y * frame.width + x;
            pixels[i] = Color32.Lerp(pixels[i], new Color32(color.r, color.g, color.b, 255), color.a / 255f);
        }

        // 3×5 digit glyphs, rows top to bottom.
        private static readonly string[] Glyphs =
        {
            "111101101101111", "010110010010111", "111001111100111", "111001111001111", "101101111001001",
            "111100111001111", "111100111101111", "111001001001001", "111101111101111", "111101111001111"
        };
        private const string Minus = "000000111000000";

        private static void DrawNumber(Color32[] pixels, Frame frame, int value, int x, int y, int scale)
        {
            string text = value.ToString();
            var outline = new Color32(0, 0, 0, 255);
            var fill = new Color32(255, 255, 255, 255);
            for (int pass = 0; pass < 2; pass++)
            {
                int cursor = x;
                foreach (char character in text)
                {
                    string glyph = character == '-' ? Minus : Glyphs[character - '0'];
                    for (int row = 0; row < 5; row++)
                        for (int column = 0; column < 3; column++)
                        {
                            if (glyph[row * 3 + column] != '1')
                                continue;
                            int gx = cursor + column * scale, gy = y + (4 - row) * scale;
                            for (int sy = 0; sy < scale; sy++)
                                for (int sx = 0; sx < scale; sx++)
                                {
                                    if (pass == 0)
                                    {
                                        for (int oy = -1; oy <= 1; oy++)
                                            for (int ox = -1; ox <= 1; ox++)
                                                frame.Set(pixels, gx + sx + ox, gy + sy + oy, outline);
                                    }
                                    else
                                        frame.Set(pixels, gx + sx, gy + sy, fill);
                                }
                        }
                    cursor += 4 * scale;
                }
            }
        }

        // ---------- Helpers ----------

        private static float[] Sample(TerrainData data, int width, int height, Func<float, float, float> sample)
        {
            var values = new float[width * height];
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                    values[z * width + x] = sample((x + 0.5f) / width, (z + 0.5f) / height);
            return values;
        }

        private static readonly Vector3 ShadeLight = new Vector3(-0.5f, 0.75f, 0.45f).normalized;

        private static float Shade(TerrainData data, int x, int z, int width, int height)
        {
            Vector3 normal = data.GetInterpolatedNormal((x + 0.5f) / width, (z + 0.5f) / height);
            return Mathf.Clamp01(0.35f + 0.75f * Vector3.Dot(normal, ShadeLight));
        }

        private static Color HeightRamp(float t)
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

        private static bool IsContour(float[] heights, int x, int z, int width, int height, float interval)
        {
            if (interval <= 0 || x + 1 >= width || z + 1 >= height)
                return false;
            int band = Mathf.FloorToInt(heights[z * width + x] / interval);
            return band != Mathf.FloorToInt(heights[z * width + x + 1] / interval) ||
                band != Mathf.FloorToInt(heights[(z + 1) * width + x] / interval);
        }

        private static float SampleWorld(MapTerrainRoot map, TerrainData data, Vector3 world)
        {
            Vector3 origin = map.Terrain.GetPosition();
            float u = Mathf.Clamp01((world.x - origin.x) / data.size.x), v = Mathf.Clamp01((world.z - origin.z) / data.size.z);
            return data.GetInterpolatedHeight(u, v);
        }

        private static Vector2Int CellOf(MapNavigationGrid grid, MapTerrainRoot map, Vector3 world)
        {
            // Cell centres are laid out from the grid origin; find the nearest cell by probing the centre of (0,0).
            Vector3 first = grid.CellCenter(0, 0);
            int x = Mathf.FloorToInt((world.x - (first.x - grid.CellSize / 2)) / grid.CellSize);
            int z = Mathf.FloorToInt((world.z - (first.z - grid.CellSize / 2)) / grid.CellSize);
            return x >= 0 && z >= 0 && x < grid.Width && z < grid.Depth ? new Vector2Int(x, z) : new Vector2Int(-1, -1);
        }

        private static Color LayerColor(TerrainLayer layer)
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

        private static float GridStep(float extent) => NiceStep(extent / 8);

        private static float NiceStep(float raw)
        {
            if (raw <= 0)
                return 1;
            float magnitude = Mathf.Pow(10, Mathf.Floor(Mathf.Log10(raw)));
            float normalized = raw / magnitude;
            float nice = normalized < 1.5f ? 1 : normalized < 3.5f ? 2 : normalized < 7.5f ? 5 : 10;
            return nice * magnitude;
        }

        private static float Round(float value) => Mathf.Round(value * 100) / 100;

        private static string Hex(Color color) => "#" + ColorUtility.ToHtmlStringRGB(color);
    }
}
