using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    public static class TerrainSurfaceSample
    {
        private const string Folder = "Assets/Maps/TerrainSurfaceTest";
        private const string ScenePath = Folder + "/TerrainSurfaceTest.unity";

        [MenuItem("Playwith/TA/Map Tool/Open Terrain Surface Test")]
        public static void Open()
        {
            var existing = SceneManager.GetSceneByPath(ScenePath);
            if (existing.IsValid() && existing.isLoaded)
            {
                SceneManager.SetActiveScene(existing);
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            Generate();
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        // Use -executeMethod PWTA.MapTool.TerrainSurfaceSample.Generate for batch creation.
        public static void Generate()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
                return;

            TerrainLayer[] layers = GetSurfaceLayers();
            Material material = GetSurfaceMaterial();
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(Folder + "/Terrain.asset");
            if (data == null)
            {
                data = new TerrainData
                {
                    heightmapResolution = 257,
                    alphamapResolution = 256,
                    size = new Vector3(32, 8, 32)
                };
                data.SetHeights(0, 0, MapTerrainAuthoring.Generate(data, 397, 1.2f, 0.45f, 4));
                AssetDatabase.CreateAsset(data, Folder + "/Terrain.asset");
                data.terrainLayers = layers;
                WriteRoadWeights(data);
            }
            Texture2D tread = MakeTread();
            Scene oldScene = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                GameObject ground = Terrain.CreateTerrainGameObject(data);
                ground.name = "Terrain";
                var terrain = ground.GetComponent<Terrain>();
                terrain.materialTemplate = material;
                terrain.drawInstanced = true;
                terrain.basemapDistance = 150;
                var tracks = ground.AddComponent<MapGroundSurface>();
                tracks.SetSurface(layers[2], tread);
                CreateDemo(terrain, tracks);
                AssetDatabase.SaveAssets();
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new IOException("Unable to save " + ScenePath);
                Debug.Log("Terrain surface test saved to " + ScenePath);
            }
            finally
            {
                if (oldScene.IsValid() && oldScene.isLoaded)
                    SceneManager.SetActiveScene(oldScene);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        internal static TerrainLayer[] GetSurfaceLayers()
        {
            EnsureFolder("Assets", "Maps");
            EnsureFolder("Assets/Maps", "TerrainSurfaceTest");
            return new[]
            {
                SurfaceLayer("Grass", new Color(0.28f, 0.38f, 0.18f), 0.18f, 4),
                SurfaceLayer("Dry Soil", new Color(0.46f, 0.34f, 0.23f), 0.22f, 3),
                SurfaceLayer("Mud", new Color(0.29f, 0.20f, 0.14f), 0.43f, 2),
                SurfaceLayer("Gravel", new Color(0.50f, 0.47f, 0.41f), 0.27f, 6)
            };
        }

        internal static Material GetSurfaceMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Terrain.mat");
            if (material != null)
                return material;

            Shader shader = Shader.Find("Planting Day/Map Terrain");
            if (shader == null || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("Planting Day terrain shader could not compile.");
            material = new Material(shader);
            material.EnableKeyword("_TERRAIN_BLEND_HEIGHT");
            material.EnableKeyword("_TERRAIN_INSTANCED_PERPIXEL_NORMAL");
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_MASKMAP");
            AssetDatabase.CreateAsset(material, Folder + "/Terrain.mat");
            return material;
        }

        [MenuItem("Playwith/TA/Map Tool/Restore Test Road Layers")]
        private static void RestoreRoadLayers()
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(Folder + "/Terrain.asset");
            if (data == null || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            float previousMud = GetTestMudWeight(data);
            Undo.RegisterCompleteObjectUndo(data, "Restore test road layers");
            Undo.RegisterCompleteObjectUndo(data.alphamapTextures, "Restore test road layers");
            WriteRoadWeights(data);
            foreach (Terrain terrain in Terrain.activeTerrains)
                if (terrain.terrainData == data)
                    terrain.Flush();
            AssetDatabase.SaveAssetIfDirty(data);
            SceneView.RepaintAll();
            Debug.Log($"Test road restored. Road center mud weight: {previousMud:F2} -> {GetTestMudWeight(data):F2}.");
        }

        private static float GetTestMudWeight(TerrainData data)
        {
            int resolution = data.alphamapResolution;
            return data.GetAlphamaps(resolution * 3 / 4, resolution / 2, 1, 1)[0, 0, 2];
        }

        private static void WriteRoadWeights(TerrainData data)
        {
            data.SetAlphamaps(0, 0, MakeRoadWeights(data.alphamapResolution));
            data.SetBaseMapDirty();
            EditorUtility.SetDirty(data);
            foreach (Texture2D alphamap in data.alphamapTextures)
                EditorUtility.SetDirty(alphamap);
        }

        private static float[,,] MakeRoadWeights(int size)
        {
            var weights = new float[size, size, 4];
            for (int z = 0; z < size; z++)
            {
                for (int x = 0; x < size; x++)
                {
                    float worldX = 32f * x / (size - 1);
                    float worldZ = 32f * z / (size - 1);
                    float shoulder = 1 - Mathf.SmoothStep(0, 1, (Mathf.Abs(worldZ - 16) - 4) / 2);
                    float road = 1 - Mathf.SmoothStep(0, 1, (Mathf.Abs(worldZ - 16) - 3) / 1);
                    float mud = Mathf.SmoothStep(0, 1, (worldX - 12) / 3);
                    weights[z, x, 0] = 1 - shoulder;
                    weights[z, x, 1] = road * (1 - mud);
                    weights[z, x, 2] = road * mud;
                    weights[z, x, 3] = shoulder - road;
                }
            }
            return weights;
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

        private static Texture2D MakeTread()
        {
            return WriteTexture(Folder + "/TireTread.png", 64, (u, v) =>
            {
                float center = Mathf.Abs(u - 0.5f);
                float stripe = Mathf.Repeat(v * 2 + center * 1.6f, 1);
                float tone = stripe < 0.45f || center < 0.10f ? 1 : 0.40f;
                return new Color(tone, tone, tone, 1);
            }, linear: true, readable: true);
        }

        private static Texture2D WriteTexture(string path, int size, Func<float, float, Color> sample,
            bool normalMap = false, bool linear = false, bool readable = false)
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
            importer.isReadable = readable;
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void CreateDemo(Terrain terrain, MapGroundSurface tracks)
        {
            var vehicle = new GameObject("Tire track test vehicle");
            var route = new[] { new Vector2(3, 15), new Vector2(22, 15), new Vector2(25, 17), new Vector2(29, 17) };
            var start = new Vector3(route[0].x, 0, route[0].y);
            start.y = terrain.SampleHeight(start) + terrain.GetPosition().y;
            vehicle.transform.SetPositionAndRotation(start, Quaternion.Euler(0, 90, 0));
            AddPrimitive(vehicle.transform, PrimitiveType.Cube, "Chassis", new Vector3(0, 0.8f, 0),
                new Vector3(1.6f, 0.55f, 2.4f), Quaternion.identity);
            foreach (float x in new[] { -0.78f, 0.78f })
                foreach (float z in new[] { -0.8f, 0.8f })
                    AddPrimitive(vehicle.transform, PrimitiveType.Cylinder, "Wheel", new Vector3(x, 0.38f, z),
                        new Vector3(0.76f, 0.19f, 0.76f), Quaternion.Euler(0, 0, 90));
            vehicle.AddComponent<TireTrackDemo>().Configure(tracks, terrain, route);

            var camera = new GameObject("Road overview", typeof(Camera));
            camera.tag = "MainCamera";
            camera.transform.SetPositionAndRotation(new Vector3(18, 12, 4),
                Quaternion.LookRotation(new Vector3(0, -10, 12)));
            camera.GetComponent<Camera>().fieldOfView = 66;
            var sun = new GameObject("Low sun", typeof(Light));
            sun.transform.rotation = Quaternion.Euler(27, -40, 0);
            var light = sun.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.5f;
            light.shadows = LightShadows.Soft;
            RenderSettings.sun = light;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.39f, 0.40f, 0.44f);
        }

        private static void AddPrimitive(Transform parent, PrimitiveType type, string label,
            Vector3 position, Vector3 scale, Quaternion rotation)
        {
            GameObject primitive = GameObject.CreatePrimitive(type);
            primitive.name = label;
            primitive.transform.SetParent(parent, false);
            primitive.transform.SetLocalPositionAndRotation(position, rotation);
            primitive.transform.localScale = scale;
            UnityEngine.Object.DestroyImmediate(primitive.GetComponent<Collider>());
        }

        internal static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name))
                AssetDatabase.CreateFolder(parent, name);
        }
    }
}
