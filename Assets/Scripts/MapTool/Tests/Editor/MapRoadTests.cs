using System;
using System.Linq;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    public sealed class MapRoadTests
    {
        [Test]
        public void RoadMeshFollowsGroundWithProfileAndFeedsNavigationAndFoliage()
        {
            string name = $"RoadTest-{Guid.NewGuid():N}";
            Scene original = SceneManager.GetActiveScene();
            try
            {
                MapPipelineCommands.Create(name, 129, 397);
                var map = MapWorkspace.ActiveMap;
                Terrain terrain = map.Terrain;
                var added = MapPipelineCommands.AddRoad("10,20; 60,64; 110,100", width: 5, profile: "rutted");
                string id = Read<string>(Read<object>(added, "road"), "id");
                var road = MapRoadAuthoring.Find(map, id);
                Assert.That(road.Mesh, Is.Not.Null);
                Assert.That(road.Mesh.vertexCount, Is.GreaterThan(100));
                Assert.That(road.GetComponent<MeshRenderer>().sharedMaterial, Is.Not.Null);
                Assert.That(road.GetComponent<MeshCollider>().sharedMesh, Is.SameAs(road.Mesh));

                // Along the road: the surface is above the ground, the ruts are below the hump, and off the road is off.
                float RoadHeight(Vector3 p) => road.TrySampleSurface(new Vector2(p.x, p.z), out float h, out _) ? h : float.NaN;
                for (int i = 1; i < 10; i++)
                {
                    road.Container.Evaluate(i / 10f, out float3 position, out float3 tangent, out _);
                    var center = new Vector3(position.x, 0, position.z);
                    var right = new Vector3(tangent.z, 0, -tangent.x).normalized;
                    float hump = RoadHeight(center);
                    Assert.That(hump, Is.GreaterThanOrEqualTo(terrain.SampleHeight(center) - 0.01f), $"Road sinks below the ground at {center}.");
                    // The road banks with the ground's cross slope, so compare the hump with the mean of both ruts.
                    float ruts = (RoadHeight(center + right * 0.8f) + RoadHeight(center - right * 0.8f)) * 0.5f;
                    Assert.That(ruts, Is.LessThan(hump - 0.1f), "The rutted profile should have wheel ruts.");
                    Assert.That(road.TrySampleSurface(new Vector2(center.x, center.z) + new Vector2(right.x, right.z) * 10, out _, out _), Is.False);
                }

                // Editing keeps the spline and rebuilds the mesh.
                road.Container.Evaluate(0.5f, out float3 middle, out _, out _);
                var mid = new Vector3(middle.x, 0, middle.z);
                float before = RoadHeight(mid);
                float widthBefore = road.Mesh.bounds.size.magnitude;
                MapPipelineCommands.EditRoad(id, profile: "embankment", width: 8);
                Assert.That(road.Profile, Is.EqualTo(MapRoadProfile.Embankment));
                Assert.That(RoadHeight(mid), Is.GreaterThan(before + 0.5f), "An embankment is raised.");
                Assert.That(road.Mesh.bounds.size.magnitude, Is.GreaterThan(widthBefore));
                Assert.That(road.Container.Spline.Count, Is.EqualTo(3));

                // Foliage stays off the road; navigation walks on its surface.
                var region = MapPipelineCommands.AddFoliageRegion("Meadow", "meadow_grass", 0, spacing: 1.5f, seed: 7);
                MapPipelineCommands.BakeFoliage(Read<string>(region, "id"));
                var instances = map.GetComponent<MapFoliageLayer>().Baked.SelectMany(batch => batch.instances).ToArray();
                Assert.That(instances.Length, Is.GreaterThan(100));
                Assert.That(instances.Any(instance => road.Covers(new Vector2(instance.position.x, instance.position.z))), Is.False);

                MapPipelineCommands.BakeNavigation();
                var grid = map.GetComponent<MapNavigation>().Grid;
                int cellX = Mathf.FloorToInt((mid.x - terrain.GetPosition().x) / grid.CellSize);
                int cellZ = Mathf.FloorToInt((mid.z - terrain.GetPosition().z) / grid.CellSize);
                Vector3 cell = grid.CellCenter(cellX, cellZ);
                Assert.That(cell.y, Is.EqualTo(RoadHeight(cell)).Within(0.15f), "Navigation should stand on the road surface.");

                Assert.Throws<ArgumentException>(() => MapPipelineCommands.AddRoad("10,20"));
                Assert.Throws<ArgumentException>(() => MapPipelineCommands.AddRoad("10,20; 30,30", profile: "zigzag"));
                Assert.Throws<ArgumentException>(() => MapPipelineCommands.AddRoad("10,20; 300,30"));
                Assert.That(MapRoadAuthoring.Roads(map).Length, Is.EqualTo(1), "Rejected roads leave nothing behind.");
                MapPipelineCommands.RemoveRoad(id);
                Assert.That(MapRoadAuthoring.Roads(map), Is.Empty);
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

        private static T Read<T>(object result, string name)
        {
            var type = result.GetType();
            object value = type.GetProperty(name)?.GetValue(result) ?? type.GetField(name)?.GetValue(result);
            return (T)value;
        }
    }
}
