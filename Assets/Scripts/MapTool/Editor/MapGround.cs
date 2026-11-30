using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PWTA.MapTool
{
    /// <summary>Ground look (wet mud, puddles, parallax), ground texture import and screen-space reflections.</summary>
    public static class MapGround
    {
        public const string DefaultPreset = "damp";
        public const string GroundFolder = "Assets/Map Resources/Ground";
        /// <summary>Catalog tag for surfaces with a direction (ruts, rows) that hex-tiling should barely rotate.</summary>
        public const string DirectionalTag = "directional";

        public static MapGroundSurface GetOrCreate(MapTerrainRoot map)
        {
            TerrainData data = MapWorkspace.GetData(map);
            var surface = map.Terrain.GetComponent<MapGroundSurface>();
            if (surface == null)
            {
                surface = Undo.AddComponent<MapGroundSurface>(map.Terrain.gameObject);
                TerrainLayer mud = data.terrainLayers.FirstOrDefault(layer => layer != null &&
                    layer.name.IndexOf("mud", StringComparison.OrdinalIgnoreCase) >= 0);
                surface.SetMudLayer(mud);
                RefreshDirectionalLayers(surface, data);
            }
            return surface;
        }

        /// <summary>Mark the terrain's layers that carry the catalog's "directional" tag.</summary>
        public static void RefreshDirectionalLayers(MapGroundSurface surface, TerrainData data)
        {
            var catalog = MapResourceLibrary.Load();
            TerrainLayer[] directional = data.terrainLayers.Where(layer => layer != null && catalog != null &&
                catalog.resources.Any(record => record.asset == layer && MapResourceLibrary.Contains(record.tags, DirectionalTag))).ToArray();
            surface.SetDirectionalLayers(directional);
        }

        public static void SetDirectionalLayers(MapTerrainRoot map, int[] indices)
        {
            TerrainData data = MapWorkspace.GetData(map);
            if (indices.Any(index => index < 0 || index >= data.terrainLayers.Length || index > 3))
                throw new ArgumentException("Directional layers must be indices of the first four Terrain Layers.");
            var surface = GetOrCreate(map);
            Undo.RecordObject(surface, "Set directional layers");
            surface.SetDirectionalLayers(indices.Distinct().Select(index => data.terrainLayers[index]).ToArray());
            EditorUtility.SetDirty(surface);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        public static MapGroundSurface Apply(MapTerrainRoot map, MapGroundSettings settings)
        {
            var surface = GetOrCreate(map);
            Undo.RecordObject(surface, "Set map ground");
            surface.SetGround(settings);
            MapRoadAuthoring.RefreshMaterials(map);
            EditorUtility.SetDirty(surface);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            SceneView.RepaintAll();
            return surface;
        }

        public static void SetMudLayer(MapTerrainRoot map, int index)
        {
            TerrainData data = MapWorkspace.GetData(map);
            if (index < 0 || index >= data.terrainLayers.Length || index > 3)
                throw new ArgumentException("Choose one of the first four Terrain Layers as the mud layer.");
            var surface = GetOrCreate(map);
            Undo.RecordObject(surface, "Set mud layer");
            surface.SetMudLayer(data.terrainLayers[index]);
            EditorUtility.SetDirty(surface);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
        }

        public static object Describe(MapTerrainRoot map)
        {
            var surface = map.Terrain != null ? map.Terrain.GetComponent<MapGroundSurface>() : null;
            if (surface == null)
                return null;
            MapGroundSettings g = surface.Ground;
            return new
            {
                mudLayer = surface.MudLayer != null ? surface.MudLayer.name : null,
                g.wetness, g.otherWetness, g.puddleLevel, g.puddleSoftness, g.darkening, g.specularBoost,
                g.parallaxDepth, g.parallaxDistance, g.cavity, g.ripple,
                mudTint = new { g.mudTint.r, g.mudTint.g, g.mudTint.b }, g.wetFilm,
                g.antiTiling, g.tilingContrast, g.tilingCells, g.macroVariation, g.macroScale, g.boundaryBreakup,
                directionalLayers = surface.DirectionalLayers.Where(layer => layer != null).Select(layer => layer.name).ToArray()
            };
        }

        /// <summary>
        /// Build a Terrain Layer from a texture set folder (diffuse, normal (GL), displacement, roughness, optional AO).
        /// The mask map packs R = metallic 0, G = AO, B = displacement (height blend and parallax), A = 1 - roughness.
        /// </summary>
        public static TerrainLayer ImportLayer(string sourceFolder, string name, float tileSize)
        {
            if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new ArgumentException("Enter a valid layer name.");
            if (!(tileSize > 0.1f && tileSize < 100))
                throw new ArgumentException("Tile size must be between 0.1 and 100 meters.");
            if (!AssetDatabase.IsValidFolder(sourceFolder))
                throw new ArgumentException($"'{sourceFolder}' is not an Assets folder.");
            string[] files = Directory.GetFiles(sourceFolder).Where(file => !file.EndsWith(".meta")).Select(file => file.Replace('\\', '/')).ToArray();
            string Find(params string[] keys) => files.FirstOrDefault(file =>
                keys.Any(key => Path.GetFileNameWithoutExtension(file).ToLowerInvariant().Contains(key)));
            string diffuse = Find("_diff", "albedo", "basecolor", "color") ?? throw new ArgumentException("No diffuse texture (diff/albedo/basecolor) in the folder.");
            string normal = Find("nor_gl", "normal_gl", "_nor", "normal");
            string height = Find("_disp", "height", "displacement");
            string rough = Find("_rough", "roughness");
            string ao = Find("_ao", "ambientocclusion", "occlusion");

            string folder = $"{GroundFolder}/{name}";
            if (!AssetDatabase.IsValidFolder(GroundFolder))
                AssetDatabase.CreateFolder(Path.GetDirectoryName(GroundFolder).Replace('\\', '/'), Path.GetFileName(GroundFolder));
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(GroundFolder, name);

            var diffuseTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(diffuse);
            Texture2D normalTexture = null;
            if (normal != null)
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(normal);
                if (importer.textureType != TextureImporterType.NormalMap)
                {
                    importer.textureType = TextureImporterType.NormalMap;
                    importer.SaveAndReimport();
                }
                normalTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(normal);
            }

            string maskPath = $"{folder}/{name} Mask.png";
            PackMask(height, rough, ao, maskPath);
            var maskTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(maskPath);

            string layerPath = $"{folder}/{name}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
            if (layer == null)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, layerPath);
            }
            layer.diffuseTexture = diffuseTexture;
            layer.normalMapTexture = normalTexture;
            layer.maskMapTexture = maskTexture;
            layer.normalScale = 1;
            layer.tileSize = new Vector2(tileSize, tileSize);
            layer.metallic = 0;
            layer.smoothness = 0.3f;
            layer.maskMapRemapMin = Vector4.zero;
            // Scanned roughness reads as near-mirror on some sets; dry ground stays matte and the ground shader adds wetness.
            layer.maskMapRemapMax = new Vector4(1, 1, 1, 0.55f);
            EditorUtility.SetDirty(layer);
            AssetDatabase.SaveAssets();
            return layer;
        }

        private static void PackMask(string height, string rough, string ao, string output)
        {
            Texture2D Load(string path)
            {
                if (path == null)
                    return null;
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                texture.LoadImage(File.ReadAllBytes(path));
                return texture;
            }
            Texture2D h = Load(height), r = Load(rough), o = Load(ao);
            Texture2D reference = h ?? r ?? o;
            int width = reference != null ? reference.width : 1024, size = reference != null ? reference.height : 1024;
            var pixels = new Color32[width * size];
            Color32[] Channel(Texture2D texture)
            {
                if (texture == null)
                    return null;
                if (texture.width == width && texture.height == size)
                    return texture.GetPixels32();
                var resampled = new Color32[width * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < width; x++)
                        resampled[y * width + x] = texture.GetPixelBilinear((x + 0.5f) / width, (y + 0.5f) / size);
                return resampled;
            }
            try
            {
                Color32[] hp = Channel(h), rp = Channel(r), op = Channel(o);
                // Stretch heights to the 2nd-98th percentile so every layer uses the full 0-1 range:
                // puddle levels, height blending and parallax depth then mean the same on every texture set.
                int low = 0, high = 255;
                if (hp != null)
                {
                    var histogram = new int[256];
                    foreach (Color32 pixel in hp)
                        histogram[pixel.r]++;
                    int count = 0;
                    for (low = 0; low < 255 && (count += histogram[low]) < hp.Length * 0.02f; low++) { }
                    count = 0;
                    for (high = 255; high > low && (count += histogram[high]) < hp.Length * 0.02f; high--) { }
                }
                float range = Mathf.Max(1, high - low);
                for (int i = 0; i < pixels.Length; i++)
                {
                    byte heightValue = hp != null ? (byte)Mathf.Clamp(Mathf.RoundToInt((hp[i].r - low) * 255 / range), 0, 255) : (byte)128;
                    byte roughValue = rp != null ? rp[i].r : (byte)180;
                    byte aoValue = op != null ? op[i].r : (byte)255;
                    pixels[i] = new Color32(0, aoValue, heightValue, (byte)(255 - roughValue));
                }
                var packed = new Texture2D(width, size, TextureFormat.RGBA32, false, true);
                packed.SetPixels32(pixels);
                packed.Apply(false);
                File.WriteAllBytes(output, packed.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(packed);
            }
            finally
            {
                if (h != null) UnityEngine.Object.DestroyImmediate(h);
                if (r != null) UnityEngine.Object.DestroyImmediate(r);
                if (o != null) UnityEngine.Object.DestroyImmediate(o);
            }
            AssetDatabase.ImportAsset(output, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(output);
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }

        private static Type ReflectionFeatureType =>
            Type.GetType("UnityEngine.Rendering.Universal.ScreenSpaceReflectionRendererFeature, Unity.RenderPipelines.Universal.Runtime");

        internal static Type ReflectionVolumeType =>
            Type.GetType("UnityEngine.Rendering.Universal.ScreenSpaceReflectionVolumeSettings, Unity.RenderPipelines.Universal.Runtime");

        /// <summary>
        /// Add URP's screen-space reflection renderer feature to the renderers of the active pipeline asset
        /// that use Forward+ or Deferred. Returns the renderer assets that were changed.
        /// </summary>
        public static string[] EnableScreenSpaceReflections()
        {
            Type featureType = ReflectionFeatureType ?? throw new InvalidOperationException(
                "This URP version has no screen-space reflection renderer feature.");
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset
                ?? throw new InvalidOperationException("The active render pipeline is not URP.");
            var changed = new System.Collections.Generic.List<string>();
            var serializedPipeline = new SerializedObject(pipeline);
            var list = serializedPipeline.FindProperty("m_RendererDataList");
            for (int i = 0; i < list.arraySize; i++)
            {
                if (!(list.GetArrayElementAtIndex(i).objectReferenceValue is UniversalRendererData data))
                    continue;
                if (data.renderingMode == RenderingMode.Forward || data.rendererFeatures.Any(feature => feature != null && feature.GetType() == featureType))
                    continue;
                var feature = (ScriptableRendererFeature)ScriptableObject.CreateInstance(featureType);
                feature.name = "Screen Space Reflection";
                AssetDatabase.AddObjectToAsset(feature, data);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);
                var serialized = new SerializedObject(data);
                var features = serialized.FindProperty("m_RendererFeatures");
                var map = serialized.FindProperty("m_RendererFeatureMap");
                features.InsertArrayElementAtIndex(features.arraySize);
                features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
                map.InsertArrayElementAtIndex(map.arraySize);
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
                serialized.ApplyModifiedProperties();
                data.SetDirty();
                EditorUtility.SetDirty(data);
                changed.Add(AssetDatabase.GetAssetPath(data));
            }
            AssetDatabase.SaveAssets();
            return changed.ToArray();
        }

        /// <summary>Add or update the SSR override on a Volume profile, tuned for glossy wet ground.</summary>
        internal static void ConfigureReflections(VolumeProfile profile, bool wet)
        {
            Type type = ReflectionVolumeType;
            if (type == null)
                return;
            VolumeComponent component = profile.components.FirstOrDefault(item => item != null && item.GetType() == type);
            if (component == null)
            {
                component = profile.Add(type);
                component.name = type.Name;
                component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(component, profile);
            }
            Override(component, "reflectSky", true);
            Override(component, "minimumSmoothness", wet ? 0.25f : 0.5f);
            Override(component, "smoothnessFadeStart", wet ? 0.4f : 0.65f);
            Override(component, "screenEdgeFadeDistance", 0.15f);
            Override(component, "marchingMethod", "Hierarchical");
            Override(component, "roughnessFilter", "GaussianBlur");
            EditorUtility.SetDirty(component);
        }

        private static void Override(VolumeComponent component, string field, object value)
        {
            var parameter = component.GetType().GetField(field)?.GetValue(component) as VolumeParameter;
            if (parameter == null)
                return;
            Type valueType = parameter.GetType();
            while (valueType != null && !(valueType.IsGenericType && valueType.GetGenericTypeDefinition() == typeof(VolumeParameter<>)))
                valueType = valueType.BaseType;
            if (valueType == null)
                return;
            Type argument = valueType.GetGenericArguments()[0];
            object converted = argument.IsEnum ? Enum.Parse(argument, (string)value) : Convert.ChangeType(value, argument);
            parameter.GetType().GetMethod("Override", new[] { argument })?.Invoke(parameter, new[] { converted });
        }
    }
}
