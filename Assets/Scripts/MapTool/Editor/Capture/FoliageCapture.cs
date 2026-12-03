using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>Foliage density averaged over 6 m, with the rule regions and exclusion zones outlined.</summary>
    internal sealed class FoliageCapture : MapCaptureMode
    {
        // Meters per density bin.
        private const float Bin = 2;

        public override string Name => "foliage";

        public override Color32[] Draw(CaptureRequest request, MapCapture.Result result)
        {
            Vector3 size = request.Size;
            Vector3 origin = request.Origin;
            int width = request.Width, height = request.Height;
            var layer = request.Map.GetComponent<MapFoliageLayer>();
            int binsX = Mathf.CeilToInt(size.x / Bin), binsZ = Mathf.CeilToInt(size.z / Bin);
            var bins = new int[binsX * binsZ];
            var regionMetrics = new List<object>();
            int total = 0;

            void Count(IEnumerable<MapFoliageInstance> instances)
            {
                foreach (var instance in instances)
                {
                    int bx = Mathf.FloorToInt((instance.position.x - origin.x) / Bin);
                    int bz = Mathf.FloorToInt((instance.position.z - origin.z) / Bin);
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
                        perHundredSquareMeters = CaptureShading.Round(count * 100 / Mathf.Max(1, area)),
                        prefab = region.prefab != null ? region.prefab.name : null
                    });
                }
            }

            int occupied = bins.Count(value => value > 0);
            float[] smooth = Smooth(bins, binsX, binsZ);
            var nonEmpty = smooth.Where(value => value > 0).OrderBy(value => value).ToArray();
            float maxDensity = nonEmpty.Length > 0 ? Mathf.Max(0.01f, nonEmpty[(int)((nonEmpty.Length - 1) * 0.98f)]) : 1;
            var pixels = new Color32[width * height];
            var dense = new Color(0.08f, 0.42f, 0.12f);
            var sparse = new Color(0.72f, 0.86f, 0.42f);
            for (int z = 0; z < height; z++)
                for (int x = 0; x < width; x++)
                {
                    float shade = request.Shade(x, z);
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
            result.legend = new
            {
                colors = "grey = no foliage; light green = sparse, dark green = dense (averaged over 6 m)",
                outlines = "cyan = foliage rule regions, magenta = exclusion zones",
                densestInstancesPerSquareMeter = CaptureShading.Round(maxDensity)
            };
            result.metrics = new
            {
                totalInstances = total,
                manualInstances = layer != null ? layer.Manual.Count : 0,
                percentOfTerrainCovered = CaptureShading.Round(occupied * 100f / Mathf.Max(1, bins.Length)),
                regions = regionMetrics.ToArray(),
                exclusionZones = layer != null ? layer.exclusionZonesXZ.Count : 0
            };
            return pixels;
        }

        // Average over a 6 m window so clumps and clearings read as a density field rather than noise.
        private static float[] Smooth(int[] bins, int binsX, int binsZ)
        {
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
                    smooth[z * binsX + x] = sum / samples / (Bin * Bin);
                }
            return smooth;
        }

        /// <summary>Outlines the foliage rule regions (cyan) and exclusion zones (magenta).</summary>
        public override void Decorate(CaptureFrame frame, Color32[] pixels, MapTerrainRoot map)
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
    }
}
