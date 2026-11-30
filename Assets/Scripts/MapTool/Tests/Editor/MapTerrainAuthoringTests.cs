using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace PWTA.MapTool
{
    public sealed class MapTerrainAuthoringTests
    {
        [Test]
        public void GeneratedHeightsRepeatAndRespectFlatRegion()
        {
            var terrain = new TerrainData
            {
                heightmapResolution = 33,
                size = new Vector3(32, 8, 32)
            };
            try
            {
                var flat = new TerrainHeightRegion
                {
                    normalizedBounds = new Rect(0.25f, 0.25f, 0.5f, 0.5f),
                    heightMeters = 3,
                    falloff = 0.15f
                };
                float[,] first = MapTerrainAuthoring.Generate(terrain, 397, 2, 1, 4, flat);
                float[,] second = MapTerrainAuthoring.Generate(terrain, 397, 2, 1, 4, flat);
                for (int row = 0; row < 33; row++)
                    for (int column = 0; column < 33; column++)
                        Assert.That(second[row, column], Is.EqualTo(first[row, column]));
                Assert.That(first[16, 16], Is.EqualTo(3f / 8));
            }
            finally
            {
                Object.DestroyImmediate(terrain);
            }
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void RawImportMapsByteOrderRowOrderAndHeight(bool bigEndian, bool flipZ)
        {
            string path = Path.GetTempFileName();
            try
            {
                byte[] bigEndianData = { 0, 0, 255, 255, 128, 0, 0, 1 };
                if (!bigEndian)
                    for (int i = 0; i < bigEndianData.Length; i += 2)
                        (bigEndianData[i], bigEndianData[i + 1]) = (bigEndianData[i + 1], bigEndianData[i]);
                File.WriteAllBytes(path, bigEndianData);

                float[,] heights = MapTerrainAuthoring.ReadRaw16(path, 2, bigEndian, flipZ, 2, 6, 8);
                int firstRow = flipZ ? 1 : 0;
                Assert.That(heights[firstRow, 0], Is.EqualTo(0.25f));
                Assert.That(heights[firstRow, 1], Is.EqualTo(0.75f));
                Assert.That(heights[1 - firstRow, 0], Is.EqualTo(0.5f).Within(0.00001f));
                Assert.That(heights[1 - firstRow, 1], Is.EqualTo(0.25f).Within(0.00001f));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void RawImportRejectsIncorrectByteCount()
        {
            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllBytes(path, new byte[7]);
                Assert.Throws<InvalidDataException>(() =>
                    MapTerrainAuthoring.ReadRaw16(path, 2, false, false, 0, 8, 8));
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
