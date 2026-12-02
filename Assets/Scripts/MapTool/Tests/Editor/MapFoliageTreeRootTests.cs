using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    public sealed class MapFoliageTreeRootTests
    {
        private sealed class Fixture
        {
            public MapTerrainRoot map;
            public TerrainData data;
            public MapFoliageLayer layer;
            public GameObject cube;      // usable as a terrain tree (mesh on the root)
            public GameObject nested;    // not usable (mesh only on a child, no LODGroup)
            public TerrainLayer grass;
        }

        private static void WithMap(Action<Fixture> test)
        {
            MapTestMaps.WithFlatMap("TreeRootTest", f =>
            {
                test(new Fixture
                {
                    map = f.Map, data = f.Data, grass = f.Data.terrainLayers[0],
                    cube = f.Prefab("Cube"),
                    nested = f.EmptyPrefab("Nested", go => GameObject.CreatePrimitive(PrimitiveType.Cube).transform.SetParent(go.transform)),
                    layer = MapFoliageAuthoring.GetOrCreate(f.Map)
                });
            });
        }

        private static MapFoliageRegion AddRegion(Fixture f, string label, GameObject prefab, MapFoliageOutput output,
            float spacing = 6, float clearance = 0.8f)
        {
            var region = new MapFoliageRegion
            {
                label = label, prefab = prefab, surface = f.grass, output = output, objectClearance = clearance,
                normalizedBounds = new Rect(0.25f, 0.25f, 0.5f, 0.5f), minimumSpacing = spacing, density = 1, clustering = 0, edgeFalloff = 0
            };
            MapFoliageAuthoring.AddRegion(f.map, region);
            return region;
        }

        private static List<MapFoliageInstance> LayerInstances(MapFoliageLayer layer)
        {
            var all = new List<MapFoliageInstance>(layer.Manual);
            foreach (var batch in layer.Baked)
                all.AddRange(batch.instances);
            return all;
        }

        private static Vector2 Normalized(Fixture f, Vector3 world)
        {
            Vector3 origin = f.map.Terrain.GetPosition();
            return new Vector2((world.x - origin.x) / f.data.size.x, (world.z - origin.z) / f.data.size.z);
        }

        [Test]
        public void PrefabObjectRegionSpawnsMarkedObjectsUnderTheRoot()
        {
            WithMap(f =>
            {
                var region = AddRegion(f, "Trees", f.cube, MapFoliageOutput.PrefabObjects);
                int count = MapFoliageAuthoring.Generate(f.map, f.layer, region);
                var root = MapFoliageAuthoring.FindTreeRoot(f.map);

                Assert.That(count, Is.GreaterThan(0));
                Assert.That(root, Is.Not.Null);
                Assert.That(root.transform.parent, Is.SameAs(f.map.transform));
                var objects = root.GetComponentsInChildren<MapFoliageTreeObject>(true);
                Assert.That(objects.Length, Is.EqualTo(count));
                Assert.That(LayerInstances(f.layer), Is.Empty, "A prefab-object region leaves nothing in the layer.");
                Rect area = new Rect(0.25f, 0.25f, 0.5f, 0.5f);
                foreach (var tree in objects)
                {
                    Assert.That(tree.RegionId, Is.EqualTo(region.Id));
                    Assert.That(tree.Edited, Is.False);
                    Assert.That(area.Contains(Normalized(f, tree.transform.position)), Is.True);
                    Assert.That(tree.transform.position.y, Is.EqualTo(f.map.Terrain.SampleHeight(tree.transform.position) + f.map.Terrain.GetPosition().y).Within(0.01f));
                    Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(tree.gameObject), Is.SameAs(f.cube));
                }
            });
        }

        [Test]
        public void RegenerationKeepsMovedAndPinnedObjects()
        {
            WithMap(f =>
            {
                var region = AddRegion(f, "Trees", f.cube, MapFoliageOutput.PrefabObjects, 5);
                MapFoliageAuthoring.Generate(f.map, f.layer, region);
                var root = MapFoliageAuthoring.FindTreeRoot(f.map);
                var objects = root.GetComponentsInChildren<MapFoliageTreeObject>(true);
                Assert.That(objects.Length, Is.GreaterThan(3));
                var moved = objects[0];
                var pinned = objects[1];
                var untouched = objects[2];
                moved.transform.position += new Vector3(0.3f, 0, 0);
                pinned.SetPinned(true);
                Assert.That(moved.Edited, Is.True);

                MapFoliageAuthoring.Generate(f.map, f.layer, region);

                Assert.That(moved != null && pinned != null, Is.True, "Edited and pinned objects survive regeneration.");
                Assert.That(untouched == null, Is.True, "Untouched objects are replaced.");
                Assert.That(root.GetComponentsInChildren<MapFoliageTreeObject>(true).Length, Is.GreaterThanOrEqualTo(2));
            });
        }

        [Test]
        public void GeneratedGrassStaysClearOfPrefabObjects()
        {
            WithMap(f =>
            {
                var trees = AddRegion(f, "Trees", f.cube, MapFoliageOutput.PrefabObjects, 8, 2f);
                MapFoliageAuthoring.Generate(f.map, f.layer, trees);
                var grass = AddRegion(f, "Grass", f.cube, MapFoliageOutput.Instanced, 1);
                MapFoliageAuthoring.Generate(f.map, f.layer, grass);

                var centers = MapFoliageAuthoring.FindTreeRoot(f.map).GetComponentsInChildren<MapFoliageTreeObject>(true)
                    .Select(tree => new Vector2(tree.transform.position.x, tree.transform.position.z)).ToArray();
                var instances = f.layer.Baked.Single(batch => batch.regionId == grass.Id).instances;
                Assert.That(centers.Length, Is.GreaterThan(0));
                Assert.That(instances.Count, Is.GreaterThan(0));
                foreach (var instance in instances)
                    foreach (var center in centers)
                        Assert.That(Vector2.Distance(center, new Vector2(instance.position.x, instance.position.z)), Is.GreaterThanOrEqualTo(2f - 0.001f));
            });
        }

        [Test]
        public void BakeKeepsPositionYawAndScaleIsRepeatableAndUndoable()
        {
            WithMap(f =>
            {
                var region = AddRegion(f, "Grass", f.cube, MapFoliageOutput.Instanced, 4);
                MapFoliageAuthoring.Generate(f.map, f.layer, region);
                var expected = LayerInstances(f.layer);
                Assert.That(expected.Count, Is.GreaterThan(5));
                var root = MapFoliageAuthoring.GetOrCreateTreeRoot(f.map);

                var preview = MapFoliageTerrainBake.Bake(root, true);
                Assert.That(preview.bakedLayerInstances, Is.EqualTo(expected.Count));
                Assert.That(f.data.treeInstanceCount, Is.EqualTo(0), "A dry run changes nothing.");
                Assert.That(f.layer.TerrainBaked, Is.False);

                var report = MapFoliageTerrainBake.Bake(root);
                Assert.That(report.bakedLayerInstances, Is.EqualTo(expected.Count));
                Assert.That(f.data.treeInstanceCount, Is.EqualTo(expected.Count));
                Assert.That(f.layer.TerrainBaked, Is.True);
                var trees = f.data.treeInstances;
                Assert.That(trees.All(MapFoliageTerrainBake.IsBaked), Is.True);
                foreach (var instance in expected)
                {
                    Vector2 uv = Normalized(f, instance.position);
                    var match = trees.FirstOrDefault(tree => Mathf.Abs(tree.position.x - uv.x) < 1e-4f && Mathf.Abs(tree.position.z - uv.y) < 1e-4f);
                    Assert.That(match.widthScale, Is.EqualTo(instance.scale).Within(1e-4f), $"No tree at {uv}.");
                    Assert.That(match.heightScale, Is.EqualTo(instance.scale).Within(1e-4f));
                    Assert.That(match.rotation, Is.EqualTo(instance.yaw * Mathf.Deg2Rad).Within(1e-4f));
                    Assert.That(f.data.treePrototypes[match.prototypeIndex].prefab, Is.SameAs(f.cube));
                }

                MapFoliageTerrainBake.Bake(root);
                Assert.That(f.data.treeInstanceCount, Is.EqualTo(expected.Count), "Baking twice replaces the first bake.");
                Assert.That(f.data.treePrototypes.Length, Is.EqualTo(1));

                var undone = MapFoliageTerrainBake.Unbake(root);
                Assert.That(undone.removedPrevious, Is.EqualTo(expected.Count));
                Assert.That(f.data.treeInstanceCount, Is.EqualTo(0));
                Assert.That(f.layer.TerrainBaked, Is.False);
                Assert.That(LayerInstances(f.layer), Is.EqualTo(expected), "Unbake leaves the layer's instances as they were.");
            });
        }

        [Test]
        public void BakeAndUnbakeLeaveHandPaintedTreesAlone()
        {
            WithMap(f =>
            {
                f.data.treePrototypes = new[] { new TreePrototype { prefab = f.cube } };
                f.data.SetTreeInstances(new[]
                {
                    new TreeInstance { prototypeIndex = 0, position = new Vector3(0.1f, 0, 0.1f), widthScale = 1, heightScale = 1,
                        color = new Color32(255, 255, 255, 255), lightmapColor = new Color32(255, 255, 255, 255) }
                }, true);
                var region = AddRegion(f, "Grass", f.cube, MapFoliageOutput.Instanced, 6);
                MapFoliageAuthoring.Generate(f.map, f.layer, region);
                int generated = LayerInstances(f.layer).Count;
                var root = MapFoliageAuthoring.GetOrCreateTreeRoot(f.map);

                MapFoliageTerrainBake.Bake(root);
                Assert.That(f.data.treeInstanceCount, Is.EqualTo(generated + 1));
                MapFoliageTerrainBake.Bake(root);
                Assert.That(f.data.treeInstanceCount, Is.EqualTo(generated + 1));
                MapFoliageTerrainBake.Unbake(root);

                Assert.That(f.data.treeInstanceCount, Is.EqualTo(1));
                Assert.That(MapFoliageTerrainBake.IsBaked(f.data.treeInstances[0]), Is.False);
            });
        }

        [Test]
        public void PrefabsThatCannotBeTerrainTreesAreSkippedAndReported()
        {
            WithMap(f =>
            {
                Assert.That(MapFoliageTerrainBake.TerrainTreeProblem(f.cube), Is.Null);
                Assert.That(MapFoliageTerrainBake.TerrainTreeProblem(f.nested), Is.Not.Null);
                var good = new MapFoliageInstance { prefab = f.cube, position = f.map.Terrain.GetPosition() + new Vector3(40, 8, 40), scale = 1 };
                var bad = new MapFoliageInstance { prefab = f.nested, position = f.map.Terrain.GetPosition() + new Vector3(50, 8, 50), scale = 1 };
                MapFoliageAuthoring.AddManual(f.map, new[] { good, bad });
                var root = MapFoliageAuthoring.GetOrCreateTreeRoot(f.map);

                var report = MapFoliageTerrainBake.Bake(root);

                Assert.That(f.data.treeInstanceCount, Is.EqualTo(1));
                Assert.That(report.skipped.Single().count, Is.EqualTo(1));
                StringAssert.Contains("Nested", report.skipped.Single().label);
            });
        }

        [Test]
        public void PrefabTreesBakeHideSourcesAndComeBackOnUnbake()
        {
            WithMap(f =>
            {
                var region = AddRegion(f, "Trees", f.cube, MapFoliageOutput.PrefabObjects, 6);
                int count = MapFoliageAuthoring.Generate(f.map, f.layer, region);
                var root = MapFoliageAuthoring.FindTreeRoot(f.map);
                root.includeLayerFoliage = false;
                root.includePrefabTrees = true;

                var report = MapFoliageTerrainBake.Bake(root);
                Assert.That(report.bakedObjects, Is.EqualTo(count));
                Assert.That(f.data.treeInstanceCount, Is.EqualTo(count));
                var objects = root.GetComponentsInChildren<MapFoliageTreeObject>(true);
                Assert.That(objects.All(tree => !tree.gameObject.activeSelf), Is.True);
                Assert.That(f.layer.TerrainBaked, Is.False, "Layer foliage was not part of this bake.");

                MapFoliageTerrainBake.Unbake(root);
                Assert.That(f.data.treeInstanceCount, Is.EqualTo(0));
                Assert.That(objects.All(tree => tree.gameObject.activeSelf), Is.True);
            });
        }

        [Test]
        public void ImportingTerrainTreesAsObjectsKeepsTheirPlace()
        {
            WithMap(f =>
            {
                f.data.treePrototypes = new[] { new TreePrototype { prefab = f.cube } };
                var painted = new[]
                {
                    new TreeInstance { prototypeIndex = 0, position = new Vector3(0.30f, 0, 0.40f), rotation = 1.2f, widthScale = 1.4f, heightScale = 1.4f,
                        color = new Color32(255, 255, 255, 255), lightmapColor = new Color32(255, 255, 255, 255) },
                    new TreeInstance { prototypeIndex = 0, position = new Vector3(0.60f, 0, 0.55f), rotation = 3.0f, widthScale = 0.8f, heightScale = 0.8f,
                        color = new Color32(255, 255, 255, 255), lightmapColor = new Color32(255, 255, 255, 255) }
                };
                f.data.SetTreeInstances(painted, true);
                var root = MapFoliageAuthoring.GetOrCreateTreeRoot(f.map);

                int imported = MapFoliageTerrainBake.ImportTerrainTrees(root, new[] { 0 });

                Assert.That(imported, Is.EqualTo(2));
                Assert.That(f.data.treeInstanceCount, Is.EqualTo(0));
                var objects = root.GetComponentsInChildren<MapFoliageTreeObject>(true);
                Assert.That(objects.Length, Is.EqualTo(2));
                foreach (var source in painted)
                {
                    var uv = new Vector2(source.position.x, source.position.z);
                    var match = objects.Single(tree => (Normalized(f, tree.transform.position) - uv).sqrMagnitude < 1e-8f);
                    Assert.That(Mathf.DeltaAngle(match.transform.eulerAngles.y, source.rotation * Mathf.Rad2Deg), Is.EqualTo(0).Within(0.01f));
                    Assert.That(match.transform.lossyScale.x, Is.EqualTo(source.widthScale).Within(1e-4f));
                }

                // And back again: the objects bake to the same coordinates.
                root.includeLayerFoliage = false;
                root.includePrefabTrees = true;
                MapFoliageTerrainBake.Bake(root);
                Assert.That(f.data.treeInstanceCount, Is.EqualTo(2));
            });
        }
    }
}
