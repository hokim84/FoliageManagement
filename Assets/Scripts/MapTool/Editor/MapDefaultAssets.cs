using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// The Terrain Layers and terrain material every new map starts with, kept in
    /// <see cref="Folder"/> and generated there the first time they are missing.
    /// </summary>
    public static class MapDefaultAssets
    {
        public const string Folder = "Assets/Map Resources/Default Surfaces";

        /// <summary>Grass, Dry Soil, Mud and Gravel, in that order.</summary>
        public static TerrainLayer[] GetSurfaceLayers()
        {
            EnsureFolder(Folder);
            return new[]
            {
                SurfaceLayer("Grass", new Color(0.28f, 0.38f, 0.18f), 0.18f, 4),
                SurfaceLayer("Dry Soil", new Color(0.46f, 0.34f, 0.23f), 0.22f, 3),
                SurfaceLayer("Mud", new Color(0.29f, 0.20f, 0.14f), 0.43f, 2),
                SurfaceLayer("Gravel", new Color(0.50f, 0.47f, 0.41f), 0.27f, 6)
            };
        }

        /// <summary>The Planting Day terrain material new maps copy.</summary>
        public static Material GetSurfaceMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Terrain.mat");
            if (material != null)
                return material;

            Shader shader = Shader.Find("Planting Day/Map Terrain");
            if (shader == null || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("Planting Day terrain shader could not compile.");
            EnsureFolder(Folder);
            material = new Material(shader);
            material.EnableKeyword("_TERRAIN_BLEND_HEIGHT");
            material.EnableKeyword("_TERRAIN_INSTANCED_PERPIXEL_NORMAL");
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_MASKMAP");
            AssetDatabase.CreateAsset(material, Folder + "/Terrain.mat");
            return material;
        }

        /// <summary>Creates every missing folder of a project path such as "Assets/Maps/Sample".</summary>
        public static void EnsureFolder(string path)
        {
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (string.IsNullOrEmpty(parent) || AssetDatabase.IsValidFolder(path))
                return;
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static TerrainLayer SurfaceLayer(string label, Color color, float smoothness, int detail)
        {
            string root = Folder + "/" + label.Replace(" ", "");
            var existing = AssetDatabase.LoadAssetAtPath<TerrainLayer>(root + ".terrainlayer");
            if (existing != null)
                return existing;

            var diffuse = WriteTexture(root + "-Color.png", 128, (u, v) =>
            {
                float height = SurfaceHeight(u, v, detail);
                return new Color(color.r, color.g, color.b, 1) * new Color(0.78f + height * 0.42f,
                    0.78f + height * 0.42f, 0.78f + height * 0.42f, 1);
            });
            var normal = WriteTexture(root + "-Normal.png", 128, (u, v) =>
            {
                const float step = 1f / 128;
                float dx = SurfaceHeight(u + step, v, detail) - SurfaceHeight(u - step, v, detail);
                float dy = SurfaceHeight(u, v + step, detail) - SurfaceHeight(u, v - step, detail);
                Vector3 n = new Vector3(-dx * 3, -dy * 3, 1).normalized;
                return new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1);
            }, normalMap: true);
            var mask = WriteTexture(root + "-Mask.png", 128, (u, v) =>
            {
                float height = SurfaceHeight(u, v, detail);
                return new Color(0, 0.58f + height * 0.42f, height, smoothness);
            }, linear: true);
            var layer = new TerrainLayer
            {
                diffuseTexture = diffuse, normalMapTexture = normal, maskMapTexture = mask,
                tileSize = new Vector2(2.5f, 2.5f), normalScale = 0.7f, smoothness = smoothness
            };
            AssetDatabase.CreateAsset(layer, root + ".terrainlayer");
            return layer;
        }

        private static float SurfaceHeight(float u, float v, int detail)
        {
            float a = (u * detail + 0.28f * Mathf.Sin(v * 2 * Mathf.PI)) * 2 * Mathf.PI;
            float b = (v * (detail + 1) + 0.36f * Mathf.Sin(u * 2 * Mathf.PI)) * 2 * Mathf.PI;
            return Mathf.Clamp01(0.5f + 0.23f * Mathf.Sin(a) * Mathf.Cos(b) +
                0.15f * Mathf.Cos(a * 2 + b * 3) + 0.08f * Mathf.Sin(a * 5 - b * 4));
        }

        private static Texture2D WriteTexture(string path, int size, Func<float, float, Color> sample,
            bool normalMap = false, bool linear = false)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null)
                return existing;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true);
            var colors = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    colors[y * size + x] = sample((x + 0.5f) / size, (y + 0.5f) / size);
            texture.SetPixels(colors);
            texture.Apply(false);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !linear && !normalMap;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
