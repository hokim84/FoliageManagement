using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace PWTA.MapTool
{
    public sealed class MapNavDebugTests
    {
        private sealed class Baked
        {
            public TestMap f;
            public MapNavigationGrid grid;
            public MapNavView character, vehicle;
            public readonly List<int> scratch = new List<int>();

            public Vector2Int Cell(float x, float z)
            {
                Assert.That(grid.TryGetCell(new Vector3(x, 0, z), out int cx, out int cz), Is.True);
                return new Vector2Int(cx, cz);
            }

            public Color Color(MapNavView view, float x, float z, MapNavDebugMode mode)
            {
                var cell = Cell(x, z);
                return MapNavDebug.CellColor(grid, view, cell.x, cell.y, mode, scratch);
            }
        }

        /// <summary>
        /// Flat map with a pine (capsule collider, radius 0.5) at (40.25, 40.25), a 4 m water strip across z 62..66 and
        /// six colliderless grass plants in the cell at (50.25, 50.25).
        /// </summary>
        private static void WithBakedMap(Action<Baked> test)
        {
            MapTestMaps.WithFlatMap("NavDebug", f =>
            {
                f.SetTerrainTrees(f.Prefab("Test Pine", PrimitiveType.Cylinder), f.Tree(40.25f, 40.25f));
                f.AddWaterStrip();
                f.AddGrassPatch(50.25f, 50.25f);
                var grid = MapNavigationAuthoring.Bake(f.Map);
                test(new Baked { f = f, grid = grid, character = grid.GetView(f.Character), vehicle = grid.GetView(f.Vehicle) });
            });
        }

        [Test]
        public void BlockingModeShowsTheOccupantItsClearanceRingAndOpenGround()
        {
            WithBakedMap(b =>
            {
                Assert.That(b.Color(b.character, 40.25f, 40.25f, MapNavDebugMode.Blocking), Is.EqualTo(MapNavDebug.KindColor(MapNavKind.Tree)));
                // 1 m from the trunk centre (0.5 m from its outline): inside the Vehicle's clearance (1.6 + 0.1 m) but not
                // the trunk's own cell, so it is the paler ring; outside the Character's (0.3 + 0.1 m), so open.
                var ring = b.Color(b.vehicle, 41.25f, 40.25f, MapNavDebugMode.Blocking);
                Assert.That(ring.a, Is.EqualTo(MapNavDebug.RingAlpha).Within(1e-4f));
                Assert.That(b.Color(b.character, 41.25f, 40.25f, MapNavDebugMode.Blocking), Is.EqualTo(MapNavDebug.Open));
                // Water: open for the Character, a closed surface for the Vehicle.
                Assert.That(b.Color(b.character, 30.25f, 64.25f, MapNavDebugMode.Blocking), Is.EqualTo(MapNavDebug.Open));
                Assert.That(b.Color(b.vehicle, 30.25f, 64.25f, MapNavDebugMode.Blocking), Is.EqualTo(MapNavDebug.BlockedSurface));
                StringAssert.Contains("cyan", MapNavDebug.Legend(MapNavDebugMode.Blocking));
            });
        }

        [Test]
        public void SurfaceCostAndCoverModesColourByTheirValues()
        {
            WithBakedMap(b =>
            {
                Assert.That(b.Color(b.character, 30.25f, 64.25f, MapNavDebugMode.Surface), Is.EqualTo(MapNavDebug.SurfaceColor(MapNavSurface.ShallowWater)));
                // The dry cell's surface comes from the new map's Terrain Layers; the colour must follow whatever it is.
                var dry = b.grid.SurfaceAt(new Vector3(30.25f, 0, 30.25f));
                Assert.That(dry, Is.Not.EqualTo(MapNavSurface.ShallowWater));
                Assert.That(b.Color(b.character, 30.25f, 30.25f, MapNavDebugMode.Surface), Is.EqualTo(MapNavDebug.SurfaceColor(dry)));

                // Shallow water costs the Character 3, ground 1: water is redder (less green).
                var waterCost = b.Color(b.character, 30.25f, 64.25f, MapNavDebugMode.Cost);
                var groundCost = b.Color(b.character, 30.25f, 30.25f, MapNavDebugMode.Cost);
                Assert.That(waterCost.g, Is.LessThan(groundCost.g - 0.2f));
                Assert.That(b.Color(b.vehicle, 30.25f, 64.25f, MapNavDebugMode.Cost), Is.EqualTo(MapNavDebug.Closed));

                Assert.That(b.Color(b.character, 50.25f, 50.25f, MapNavDebugMode.Cover).a, Is.GreaterThan(0.5f));
                Assert.That(b.Color(b.character, 52.25f, 50.25f, MapNavDebugMode.Cover).a, Is.EqualTo(0));

                // Flat ground is well under the slope limit.
                var slope = b.Color(b.character, 30.25f, 30.25f, MapNavDebugMode.Slope);
                Assert.That(slope.g, Is.GreaterThan(slope.r));
            });
        }

        [Test]
        public void MeshFollowsTheGroundAndSkipsInvisibleCells()
        {
            WithBakedMap(b =>
            {
                var mesh = new Mesh();
                try
                {
                    var cells = MapNavDebugDrawer.CellRange(b.grid, new Vector3(50.25f, 0, 50.25f), 5);
                    Assert.That(cells.width, Is.EqualTo(21));
                    Assert.That(cells.height, Is.EqualTo(21));
                    int quads = MapNavDebug.BuildMesh(mesh, b.grid, b.character, MapNavDebugMode.Blocking, cells, 0.1f, 1, b.scratch);
                    Assert.That(quads, Is.EqualTo(21 * 21), "every cell is visible in Blocking mode");
                    Assert.That(mesh.vertexCount, Is.EqualTo(quads * 4));
                    foreach (var vertex in mesh.vertices)
                        Assert.That(vertex.y, Is.EqualTo(b.grid.SampleHeight(vertex) + 0.1f).Within(1e-3f));

                    // Cover mode draws only the planted cell in this range.
                    quads = MapNavDebug.BuildMesh(mesh, b.grid, b.character, MapNavDebugMode.Cover, cells, 0.1f, 1, b.scratch);
                    Assert.That(quads, Is.EqualTo(1));

                    var whole = MapNavDebugDrawer.CellRange(b.grid, Vector3.zero, 0);
                    Assert.That(whole, Is.EqualTo(new RectInt(0, 0, b.grid.Width, b.grid.Depth)));
                    quads = MapNavDebug.BuildMesh(mesh, b.grid, b.character, MapNavDebugMode.Blocking, whole, 0.1f, 1, b.scratch);
                    Assert.That(mesh.indexFormat, Is.EqualTo(UnityEngine.Rendering.IndexFormat.UInt32));
                    Assert.That(quads, Is.EqualTo(b.grid.Width * b.grid.Depth));
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(mesh);
                }
            });
        }

        [Test]
        public void DescriptionNamesTheOccupantAndWhetherItBlocks()
        {
            WithBakedMap(b =>
            {
                var trunk = b.Cell(40.25f, 40.25f);
                string text = MapNavDebug.Describe(b.grid, b.character, trunk.x, trunk.y, b.scratch);
                StringAssert.Contains("Character: closed", text);
                StringAssert.Contains("Tree 'Test Pine'", text);
                StringAssert.Contains("blocks", text);

                var water = b.Cell(30.25f, 64.25f);
                text = MapNavDebug.Describe(b.grid, b.character, water.x, water.y, b.scratch);
                StringAssert.Contains("Character: open, cost 3.00", text);
                StringAssert.Contains("Surface ShallowWater", text);
            });
        }
    }
}
