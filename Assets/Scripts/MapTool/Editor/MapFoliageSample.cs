using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    internal static class MapFoliageSample
    {
        private const string Folder = "Assets/Maps/FoliageSample";

        public static int AddRegions(MapTerrainRoot map)
        {
            TerrainData data = MapWorkspace.GetData(map);
            if (data.terrainLayers.Length == 0)
                throw new InvalidOperationException("Assign at least one Terrain Layer before adding sample rules.");
            if (map.TryGetComponent<MapFoliageLayer>(out var existing) && existing.regions.Count > 0)
                throw new InvalidOperationException("The map already has foliage rules.");
            GameObject prefab = GetPrefab();
            var north = new MapFoliageRegion
            {
                label = "North hillside", normalizedBounds = new Rect(0, 0.5f, 1, 0.5f),
                surface = data.terrainLayers[0], prefab = prefab, density = 0.85f
            };
            var south = new MapFoliageRegion
            {
                label = "South meadow", normalizedBounds = new Rect(0, 0, 1, 0.5f),
                surface = data.terrainLayers[0], prefab = prefab, seed = 481, density = 0.35f
            };
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            try
            {
                MapFoliageAuthoring.AddRegion(map, north);
                MapFoliageAuthoring.AddRegion(map, south);
                Vector3 origin = map.Terrain.GetPosition();
                MapFoliageAuthoring.Exclude(map,
                    new Rect(origin.x + data.size.x * 0.48f, origin.z, data.size.x * 0.04f, data.size.z * 0.47f));
                var layer = map.GetComponent<MapFoliageLayer>();
                int count = MapFoliageAuthoring.Generate(map, layer, north) + MapFoliageAuthoring.Generate(map, layer, south);
                Undo.SetCurrentGroupName("Generate sample foliage");
                Undo.CollapseUndoOperations(group);
                return count;
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
        }

        internal static GameObject GetPrefab()
        {
            const string prefabPath = Folder + "/Meadow Grass.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab != null)
                return prefab;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("The sample grass requires URP Lit.");
            TerrainSurfaceSample.EnsureFolder("Assets", "Maps");
            TerrainSurfaceSample.EnsureFolder(MapWorkspace.MapsFolder, "FoliageSample");
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Meadow Grass.mat");
            if (material == null)
            {
                material = new Material(shader) { color = new Color(0.43f, 0.59f, 0.18f), enableInstancing = true };
                material.SetFloat("_Cull", 0);
                material.SetFloat("_Smoothness", 0);
                AssetDatabase.CreateAsset(material, Folder + "/Meadow Grass.mat");
            }
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(Folder + "/Meadow Grass.asset");
            if (mesh == null)
            {
                var vertices = new List<Vector3>();
                var indices = new List<int>();
                var random = new System.Random(28);
                for (int i = 0; i < 8; i++)
                {
                    float angle = (float)random.NextDouble() * 360;
                    Quaternion heading = Quaternion.Euler(0, angle, 0);
                    Vector3 side = heading * Vector3.right * 0.05f;
                    Vector3 outward = heading * Vector3.forward;
                    Vector3 basePoint = outward * (0.03f + i * 0.012f);
                    Vector3 tip = basePoint + outward * 0.16f + Vector3.up * (0.32f + (float)random.NextDouble() * 0.38f);
                    int index = vertices.Count;
                    vertices.Add(basePoint - side);
                    vertices.Add(basePoint + side);
                    vertices.Add(tip);
                    indices.AddRange(new[] { index, index + 1, index + 2 });
                }
                mesh = new Mesh { name = "Meadow Grass" };
                mesh.SetVertices(vertices);
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, Folder + "/Meadow Grass.asset");
            }
            var root = new GameObject("Meadow Grass", typeof(MeshFilter), typeof(MeshRenderer));
            try
            {
                root.GetComponent<MeshFilter>().sharedMesh = mesh;
                root.GetComponent<MeshRenderer>().sharedMaterial = material;
                prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return prefab != null ? prefab : throw new InvalidOperationException("Could not save the sample grass prefab.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
