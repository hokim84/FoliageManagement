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
    /// <summary>
    /// Scene lighting and post-processing for a map: sun, procedural sky, gradient ambient light,
    /// fog, a reflection probe and a global Volume. Sky and Volume assets live in the map folder.
    /// </summary>
    public static class MapAtmosphere
    {
        public const string DefaultPreset = "clear_day";
        private const string SunName = "Sun";
        private const string VolumeName = "Post Processing";
        private const string ProbeName = "Reflection Probe";

        private struct Preset
        {
            public Vector2 sunAngles;           // elevation, azimuth in degrees
            public Color sunColor;
            public float sunIntensity, shadowStrength;
            public Color skyTint, ground;
            public float atmosphere, skyExposure, sunDisk;
            public bool cloudCover;             // grey panoramic cloud sky instead of the procedural sky
            public bool wet;                    // tune screen-space reflections for glossy wet ground
            public float bloomThreshold;
            public Color ambientSky, ambientEquator, ambientGround;
            public Color fogColor;
            public float fogDensity;
            public float postExposure, contrast, saturation, temperature, bloom, vignette;
            public Color colorFilter;
        }

        private static readonly (string Name, string Description, Preset Value)[] Presets =
        {
            ("clear_day", "Bright midday sun, blue sky, light haze.", new Preset
            {
                sunAngles = new Vector2(48, -35), sunColor = new Color(1f, 0.95f, 0.86f), sunIntensity = 1.35f, shadowStrength = 0.85f,
                skyTint = new Color(0.52f, 0.6f, 0.72f), ground = new Color(0.42f, 0.4f, 0.37f), atmosphere = 1.0f, skyExposure = 1.25f, sunDisk = 2,
                ambientSky = new Color(0.6f, 0.68f, 0.82f), ambientEquator = new Color(0.52f, 0.54f, 0.52f), ambientGround = new Color(0.3f, 0.28f, 0.24f),
                fogColor = new Color(0.68f, 0.74f, 0.82f), fogDensity = 0.004f,
                postExposure = 0.25f, contrast = 10, saturation = 6, temperature = 2, bloom = 0.25f, vignette = 0.15f,
                colorFilter = Color.white
            }),
            ("overcast", "Soft, even light under a grey sky; weak shadows.", new Preset
            {
                sunAngles = new Vector2(60, -20), sunColor = new Color(0.86f, 0.88f, 0.9f), sunIntensity = 0.65f, shadowStrength = 0.45f,
                skyTint = new Color(0.4f, 0.41f, 0.43f), ground = new Color(0.42f, 0.42f, 0.42f), atmosphere = 0.45f, skyExposure = 0.85f, sunDisk = 0, cloudCover = true,
                ambientSky = new Color(0.62f, 0.64f, 0.68f), ambientEquator = new Color(0.55f, 0.56f, 0.57f), ambientGround = new Color(0.33f, 0.32f, 0.3f),
                fogColor = new Color(0.62f, 0.64f, 0.67f), fogDensity = 0.009f,
                postExposure = 0.3f, contrast = 6, saturation = -12, temperature = -4, bloom = 0.1f, vignette = 0.18f,
                colorFilter = Color.white
            }),
            ("golden_hour", "Low warm sun with long shadows and a warm grade.", new Preset
            {
                sunAngles = new Vector2(14, -60), sunColor = new Color(1f, 0.72f, 0.45f), sunIntensity = 1.5f, shadowStrength = 0.9f,
                skyTint = new Color(0.6f, 0.5f, 0.45f), ground = new Color(0.36f, 0.3f, 0.26f), atmosphere = 1.6f, skyExposure = 1.2f, sunDisk = 2,
                ambientSky = new Color(0.5f, 0.52f, 0.66f), ambientEquator = new Color(0.62f, 0.5f, 0.4f), ambientGround = new Color(0.26f, 0.22f, 0.18f),
                fogColor = new Color(0.82f, 0.66f, 0.52f), fogDensity = 0.006f,
                postExposure = 0.2f, contrast = 14, saturation = 10, temperature = 14, bloom = 0.45f, vignette = 0.22f,
                colorFilter = new Color(1f, 0.97f, 0.92f)
            }),
            ("wet_overcast", "Bright overcast sky and a low sun for dark, glossy wet ground: long highlights and strong reflections.", new Preset
            {
                sunAngles = new Vector2(17, -50), sunColor = new Color(0.95f, 0.9f, 0.82f), sunIntensity = 1.6f, shadowStrength = 0.7f,
                skyTint = new Color(0.56f, 0.58f, 0.61f), ground = new Color(0.3f, 0.3f, 0.29f), atmosphere = 0.5f, skyExposure = 1.15f, sunDisk = 0, cloudCover = true, wet = true,
                ambientSky = new Color(0.6f, 0.63f, 0.68f), ambientEquator = new Color(0.48f, 0.49f, 0.5f), ambientGround = new Color(0.2f, 0.19f, 0.18f),
                fogColor = new Color(0.74f, 0.75f, 0.77f), fogDensity = 0.008f,
                postExposure = 0.15f, contrast = 16, saturation = -14, temperature = -3, bloom = 0.5f, vignette = 0.22f,
                colorFilter = Color.white, bloomThreshold = 0.85f
            }),
            ("misty", "Thick cool fog that hides the far edge of the map; good for abandoned or eerie places.", new Preset
            {
                sunAngles = new Vector2(30, -40), sunColor = new Color(0.82f, 0.86f, 0.9f), sunIntensity = 0.7f, shadowStrength = 0.5f,
                skyTint = new Color(0.44f, 0.46f, 0.47f), ground = new Color(0.45f, 0.46f, 0.46f), atmosphere = 0.5f, skyExposure = 0.9f, sunDisk = 0, cloudCover = true,
                ambientSky = new Color(0.58f, 0.63f, 0.68f), ambientEquator = new Color(0.54f, 0.58f, 0.6f), ambientGround = new Color(0.3f, 0.31f, 0.3f),
                fogColor = new Color(0.6f, 0.65f, 0.68f), fogDensity = 0.018f,
                postExposure = 0.25f, contrast = 4, saturation = -20, temperature = -8, bloom = 0.15f, vignette = 0.25f,
                colorFilter = new Color(0.96f, 0.99f, 1f)
            }),
            ("rainy_dusk", "Dark rain clouds at dusk: dim cool light, low mist and soaked, glossy ground; warm lights stand out.", new Preset
            {
                sunAngles = new Vector2(14, -65), sunColor = new Color(0.78f, 0.82f, 0.9f), sunIntensity = 0.85f, shadowStrength = 0.4f,
                skyTint = new Color(0.34f, 0.36f, 0.39f), ground = new Color(0.2f, 0.21f, 0.21f), atmosphere = 0.5f, skyExposure = 0.95f, sunDisk = 0, cloudCover = true, wet = true,
                ambientSky = new Color(0.5f, 0.54f, 0.6f), ambientEquator = new Color(0.38f, 0.41f, 0.43f), ambientGround = new Color(0.17f, 0.17f, 0.16f),
                fogColor = new Color(0.44f, 0.47f, 0.5f), fogDensity = 0.0095f,
                postExposure = 0.1f, contrast = 14, saturation = -18, temperature = -5, bloom = 0.6f, vignette = 0.28f,
                colorFilter = new Color(0.95f, 0.98f, 1f), bloomThreshold = 0.8f
            }),
        };

        public static string[] PresetNames => Presets.Select(preset => preset.Name).ToArray();

        public static string PresetDescription(string name) =>
            Array.Find(Presets, preset => preset.Name == name).Description ?? "";

        public static object[] DescribePresets() =>
            Presets.Select(preset => (object)new { name = preset.Name, description = preset.Description }).ToArray();

        /// <summary>Apply a preset to the open map and save the sky and Volume assets in the map folder.</summary>
        public static void Apply(MapTerrainRoot map, string presetName, float? fogDensity = null)
        {
            if (map == null)
                throw new InvalidOperationException("Open a map created by Map Workspace.");
            string scenePath = map.gameObject.scene.path;
            if (string.IsNullOrEmpty(scenePath))
                throw new InvalidOperationException("Save the map before changing its atmosphere.");
            Apply(map, Path.GetDirectoryName(scenePath).Replace('\\', '/'), presetName, fogDensity);
        }

        internal static void Apply(MapTerrainRoot map, string folder, string presetName, float? fogDensity = null)
        {
            int index = Array.FindIndex(Presets, preset => preset.Name == presetName);
            if (index < 0)
                throw new ArgumentException($"Unknown atmosphere preset '{presetName}'. Choose one of: {string.Join(", ", PresetNames)}.");
            if (fogDensity.HasValue && !(fogDensity.Value >= 0 && fogDensity.Value <= 1))
                throw new ArgumentException("Fog density must be between 0 and 1.");
            Preset preset = Presets[index].Value;
            TerrainData data = MapWorkspace.GetData(map);
            Vector3 size = data.size;
            Vector3 center = map.Terrain.GetPosition() + new Vector3(size.x / 2, size.y / 2, size.z / 2);

            Light sun = FindOrCreateChild(map, SunName, typeof(Light)).GetComponent<Light>();
            Undo.RecordObject(sun, "Set map atmosphere");
            Undo.RecordObject(sun.transform, "Set map atmosphere");
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = preset.shadowStrength;
            sun.color = preset.sunColor;
            sun.intensity = preset.sunIntensity;
            sun.transform.rotation = Quaternion.Euler(preset.sunAngles.x, preset.sunAngles.y, 0);

            Material sky = SkyMaterial(folder);
            Undo.RecordObject(sky, "Set map atmosphere");
            if (preset.cloudCover)
            {
                sky.shader = Shader.Find("Skybox/Panoramic");
                sky.SetTexture("_MainTex", CloudTexture(folder, preset));
                sky.SetColor("_Tint", new Color(0.5f, 0.5f, 0.5f));
                sky.SetFloat("_Exposure", preset.skyExposure);
                sky.SetFloat("_Mapping", 1);
                sky.SetFloat("_ImageType", 0);
                sky.SetFloat("_MirrorOnBack", 0);
                sky.SetFloat("_Rotation", 0);
            }
            else
            {
                sky.shader = Shader.Find("Skybox/Procedural");
                sky.SetFloat("_SunDisk", preset.sunDisk);
                sky.SetFloat("_SunSize", 0.035f);
                sky.SetFloat("_SunSizeConvergence", 6);
                sky.SetFloat("_AtmosphereThickness", preset.atmosphere);
                sky.SetColor("_SkyTint", preset.skyTint);
                sky.SetColor("_GroundColor", preset.ground);
                sky.SetFloat("_Exposure", preset.skyExposure);
            }
            EditorUtility.SetDirty(sky);

            // RenderSettings belong to the active scene; make sure that is the map.
            var previous = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(map.gameObject.scene);
            try
            {
                RenderSettings.skybox = sky;
                RenderSettings.sun = sun;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = preset.ambientSky;
                RenderSettings.ambientEquatorColor = preset.ambientEquator;
                RenderSettings.ambientGroundColor = preset.ambientGround;
                RenderSettings.ambientIntensity = 1;
                float fog = fogDensity ?? preset.fogDensity;
                RenderSettings.fog = fog > 0;
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = preset.fogColor;
                RenderSettings.fogDensity = fog;
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
                // Refresh the ambient probe and default reflection so glossy surfaces pick up the new sky.
                DynamicGI.UpdateEnvironment();
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded)
                    UnityEngine.SceneManagement.SceneManager.SetActiveScene(previous);
            }

            var probe = FindOrCreateChild(map, ProbeName, typeof(ReflectionProbe)).GetComponent<ReflectionProbe>();
            Undo.RecordObject(probe, "Set map atmosphere");
            Undo.RecordObject(probe.transform, "Set map atmosphere");
            probe.transform.position = center;
            // Baked synchronously into the map folder: a realtime probe only refreshes while the editor ticks,
            // so a background editor (or a capture right after this call) would keep the old sky.
            probe.mode = ReflectionProbeMode.Baked;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            probe.size = new Vector3(size.x, Mathf.Max(size.y, 32), size.z);
            probe.resolution = 128;
            probe.boxProjection = true;

            var volume = FindOrCreateChild(map, VolumeName, typeof(Volume)).GetComponent<Volume>();
            Undo.RecordObject(volume, "Set map atmosphere");
            volume.isGlobal = true;
            volume.priority = 1;
            volume.weight = 1;
            volume.sharedProfile = Profile(folder, preset);

            EditorUtility.SetDirty(map);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            if (!Lightmapping.BakeReflectionProbe(probe, $"{folder}/Reflection Probe.exr"))
                Debug.LogWarning("Map atmosphere: the reflection probe could not be baked.");
            SceneView.RepaintAll();
        }

        internal static object Describe(MapTerrainRoot map)
        {
            var volume = map.transform.Find(VolumeName)?.GetComponent<Volume>();
            return new
            {
                skybox = RenderSettings.skybox != null ? AssetDatabase.GetAssetPath(RenderSettings.skybox) : null,
                ambient = RenderSettings.ambientMode.ToString(),
                fog = RenderSettings.fog ? RenderSettings.fogDensity : 0,
                postProcessing = volume != null && volume.sharedProfile != null ? AssetDatabase.GetAssetPath(volume.sharedProfile) : null
            };
        }

        private static GameObject FindOrCreateChild(MapTerrainRoot map, string name, Type component)
        {
            Transform child = map.transform.Find(name);
            if (child != null && child.TryGetComponent(component, out _))
                return child.gameObject;
            if (child != null)
            {
                Undo.AddComponent(child.gameObject, component);
                return child.gameObject;
            }
            var created = new GameObject(name, component);
            created.transform.SetParent(map.transform, false);
            Undo.RegisterCreatedObjectUndo(created, "Set map atmosphere");
            return created;
        }

        private static Material SkyMaterial(string folder)
        {
            string path = $"{folder}/Sky.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
                return material;
            Shader shader = Shader.Find("Skybox/Procedural");
            if (shader == null)
                throw new InvalidOperationException("The Skybox/Procedural shader is missing.");
            material = new Material(shader) { name = "Sky" };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>
        /// A 2:1 equirectangular overcast sky: a grey gradient from the horizon (fog colour) to the zenith,
        /// soft cloud masses, and the ground colour below the horizon. Wraps seamlessly in longitude.
        /// </summary>
        private static Texture2D CloudTexture(string folder, Preset preset)
        {
            const int width = 1024, height = 512;
            string path = $"{folder}/Sky Clouds.png";
            var pixels = new Color32[width * height];
            Color zenith = preset.skyTint, horizon = preset.fogColor, ground = preset.ground;
            for (int y = 0; y < height; y++)
            {
                float latitude = (y + 0.5f) / height * 2 - 1; // -1 nadir, 0 horizon, 1 zenith
                for (int x = 0; x < width; x++)
                {
                    float angle = (x + 0.5f) / width * Mathf.PI * 2;
                    Color color;
                    if (latitude < 0)
                        color = Color.Lerp(horizon, ground, Mathf.SmoothStep(0, 1, Mathf.Clamp01(-latitude * 6)));
                    else
                    {
                        float up = Mathf.Pow(latitude, 0.6f);
                        color = Color.Lerp(horizon, zenith, up);
                        // Cloud masses: noise sampled on a cylinder so the image wraps around.
                        float radius = 2.2f, v = latitude * 3.5f;
                        float n = 0, amp = 0.5f, norm = 0;
                        for (int o = 0; o < 4; o++)
                        {
                            float scale = 1 << o;
                            n += amp * Mathf.PerlinNoise(Mathf.Cos(angle) * radius * scale + 31.7f + v * scale,
                                Mathf.Sin(angle) * radius * scale + 11.3f + v * 0.7f * scale);
                            norm += amp;
                            amp *= 0.5f;
                        }
                        n /= norm;
                        float cloud = Mathf.SmoothStep(0.35f, 0.75f, n) * Mathf.Clamp01(latitude * 8);
                        color = Color.Lerp(color, color * 0.72f + horizon * 0.12f, cloud);
                        color = Color.Lerp(color, color * 1.12f, Mathf.Clamp01(0.5f - n) * Mathf.Clamp01(latitude * 8));
                    }
                    color.a = 1;
                    pixels[y * width + x] = (Color32)color;
                }
            }
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply(false);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.wrapModeU = TextureWrapMode.Repeat;
            importer.wrapModeV = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.sRGBTexture = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static VolumeProfile Profile(string folder, Preset preset)
        {
            string path = $"{folder}/Post Processing.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "Post Processing";
                AssetDatabase.CreateAsset(profile, path);
            }
            Undo.RecordObject(profile, "Set map atmosphere");

            var tonemapping = Component<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.ACES);

            var color = Component<ColorAdjustments>(profile);
            color.postExposure.Override(preset.postExposure);
            color.contrast.Override(preset.contrast);
            color.saturation.Override(preset.saturation);
            color.colorFilter.Override(preset.colorFilter);

            var balance = Component<WhiteBalance>(profile);
            balance.temperature.Override(preset.temperature);

            var bloom = Component<Bloom>(profile);
            bloom.threshold.Override(preset.bloomThreshold > 0 ? preset.bloomThreshold : 1.1f);
            bloom.intensity.Override(preset.bloom);
            bloom.scatter.Override(0.65f);

            var vignette = Component<Vignette>(profile);
            vignette.intensity.Override(preset.vignette);
            vignette.smoothness.Override(0.45f);

            MapGround.ConfigureReflections(profile, preset.wet);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssetIfDirty(profile);
            return profile;
        }

        private static T Component<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T existing))
            {
                Undo.RecordObject(existing, "Set map atmosphere");
                return existing;
            }
            T component = profile.Add<T>();
            component.name = typeof(T).Name;
            component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(component, profile);
            return component;
        }
    }
}
