using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>The ground probe on a terrain made in memory: a flat west half, a ramp east, grass west and dirt east.</summary>
    public sealed class GroundProbeTests
    {
        [Test]
        public void ItReadsSlopeAndTheStrongestLayer()
        {
            var data = new TerrainData { heightmapResolution = 33 };
            data.size = new Vector3(100, 50, 100);
            var heights = new float[33, 33];
            for (int z = 0; z < 33; z++)
                for (int x = 17; x < 33; x++)
                    heights[z, x] = (x - 16) / 16f * 0.6f; // 30 m up over the east half
            data.SetHeights(0, 0, heights);

            var grass = new TerrainLayer { name = "Grass" };
            var dirt = new TerrainLayer { name = "Dirt" };
            data.terrainLayers = new[] { grass, dirt };
            data.alphamapResolution = 16;
            var weights = new float[16, 16, 2];
            for (int z = 0; z < 16; z++)
                for (int x = 0; x < 16; x++)
                {
                    float dirtShare = x < 8 ? 0.2f : 0.9f;
                    weights[z, x, 0] = 1 - dirtShare;
                    weights[z, x, 1] = dirtShare;
                }
            data.SetAlphamaps(0, 0, weights);
            GameObject terrainObject = Terrain.CreateTerrainGameObject(data);
            try
            {
                var probe = new GroundProbe(terrainObject.GetComponent<Terrain>());

                GroundSample west = probe.Sample(new Vector3(20, 0, 50));
                Assert.That(west.Slope, Is.LessThan(1));
                Assert.That(west.Surface, Is.EqualTo("Grass"));
                Assert.That(west.SurfaceWeight, Is.EqualTo(0.8f).Within(0.01f));
                Assert.That(west.Road, Is.Null);

                GroundSample east = probe.Sample(new Vector3(80, 0, 50));
                Assert.That(east.Slope, Is.GreaterThan(15), "30 m over 50 m is about 31°");
                Assert.That(east.Surface, Is.EqualTo("Dirt"));
                Assert.That(east.ToString(), Does.StartWith("Ground slope ").And.Contains("Dirt 90%"));

                // Outside the terrain it reads the nearest edge.
                Assert.That(probe.Sample(new Vector3(-50, 0, 50)).Surface, Is.EqualTo("Grass"));
            }
            finally
            {
                Object.DestroyImmediate(terrainObject);
                Object.DestroyImmediate(data);
                Object.DestroyImmediate(grass);
                Object.DestroyImmediate(dirt);
            }
        }

        [Test]
        public void AMapWithoutTerrainHasNoProbe()
        {
            Assert.That(GroundProbe.ForMap(null), Is.Null);
        }
    }
}
