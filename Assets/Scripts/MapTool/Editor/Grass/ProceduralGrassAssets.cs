using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    /// <summary>
    /// The procedural grass's assets — the clump mesh, its material and the detail prefab Terrain paints — and the menu
    /// commands around them: build (or rebuild in place, keeping GUIDs), register the prefab as a GPU-instanced detail
    /// mesh on a terrain (without painting any), and start a test shock wave.
    /// </summary>
    public static class ProceduralGrassAssets
    {
        public const string Folder = "Assets/Map Resources/Grass/Procedural Grass";
        public const string MeshPath = Folder + "/Procedural Grass Clump.asset";
        public const string MaterialPath = Folder + "/Procedural Grass.mat";
        public const string PrefabPath = Folder + "/Procedural Grass.prefab";
        public const string ShaderName = GrassQualityControl.ShaderName;
        /// <summary>Detail cells per meter given to a terrain that had no detail map yet.</summary>
        public const int DetailCellsPerMeter = 4;

        public static GameObject Prefab => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);

        /// <summary>
        /// Builds the mesh, material and prefab, or rebuilds them in place (same assets, same GUIDs; a material's settings
        /// are kept). Returns the prefab.
        /// </summary>
        public static GameObject Build()
        {
            EnsureFolder(Folder);

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
            if (mesh == null)
            {
                mesh = new GrassClumpShape().Build();
                AssetDatabase.CreateAsset(mesh, MeshPath);
            }
            else
            {
                new GrassClumpShape().Build(mesh);
                EditorUtility.SetDirty(mesh);
            }

            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                Shader shader = Shader.Find(ShaderName);
                if (shader == null)
                    throw new System.InvalidOperationException($"Shader '{ShaderName}' is missing or failed to compile.");
                material = new Material(shader) { name = "Procedural Grass" };
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            // Terrain draws GPU-instanced details only with a material that allows instancing.
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);

            var go = new GameObject("Procedural Grass");
            try
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.On;
                renderer.receiveShadows = true;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            AssetDatabase.SaveAssets();
            return Prefab;
        }

        /// <summary>The detail layer for <paramref name="prefab"/>: a GPU-instanced mesh, sized around its modelled size.</summary>
        public static DetailPrototype Prototype(GameObject prefab) => new DetailPrototype
        {
            prototype = prefab,
            usePrototypeMesh = true,
            useInstancing = true,
            renderMode = DetailRenderMode.VertexLit,
            minWidth = 0.85f,
            maxWidth = 1.2f,
            minHeight = 0.8f,
            maxHeight = 1.25f,
            noiseSpread = 0.3f,
            healthyColor = Color.white,
            dryColor = Color.white,
            alignToGround = 0.2f,
            positionJitter = 0.8f,
            density = 6,
            useDensityScaling = true,
        };

        /// <summary>
        /// Adds <paramref name="prefab"/> to <paramref name="terrain"/>'s details (Paint Details list) unless it is there
        /// already. Paints nothing. A terrain without a detail map gets one (<see cref="DetailCellsPerMeter"/> cells per
        /// meter), empty, so the brush works. Undoable. Returns the layer's index.
        /// </summary>
        public static int Register(Terrain terrain, GameObject prefab)
        {
            TerrainData data = terrain.terrainData;
            DetailPrototype[] prototypes = data.detailPrototypes;
            for (int i = 0; i < prototypes.Length; i++)
                if (prototypes[i].prototype == prefab)
                    return i;

            Undo.RegisterCompleteObjectUndo(data, "Add procedural grass detail");
            if (data.detailResolution <= 0)
            {
                int resolution = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(data.size.x, data.size.z) * DetailCellsPerMeter / 32f) * 32, 32, 4096);
                data.SetDetailResolution(resolution, 32);
            }
            DetailPrototype prototype = Prototype(prefab);
            if (!prototype.Validate(out string error))
                throw new System.InvalidOperationException($"The grass detail layer is not valid: {error}");
            data.detailPrototypes = prototypes.Append(prototype).ToArray();
            EditorUtility.SetDirty(data);
            return prototypes.Length;
        }

        [MenuItem("Map Tool/Procedural Grass/Build Assets", priority = 60)]
        private static void BuildMenu()
        {
            GameObject prefab = Build();
            EditorGUIUtility.PingObject(prefab);
            Debug.Log($"Procedural grass built: {PrefabPath}", prefab);
        }

        [MenuItem("Map Tool/Procedural Grass/Add To Selected Terrain", priority = 61)]
        private static void RegisterMenu()
        {
            GameObject prefab = Prefab != null ? Prefab : Build();
            foreach (Terrain terrain in Selection.GetFiltered<Terrain>(SelectionMode.Editable | SelectionMode.TopLevel))
            {
                int index = Register(terrain, prefab);
                Debug.Log($"'{terrain.name}': procedural grass is detail {index}. Paint it with Paint Details.", terrain);
            }
        }

        [MenuItem("Map Tool/Procedural Grass/Add To Selected Terrain", true)]
        private static bool CanRegister() => Selection.GetFiltered<Terrain>(SelectionMode.Editable | SelectionMode.TopLevel).Length > 0;

        [MenuItem("Map Tool/Procedural Grass/Shock Wave At Scene View Center", priority = 62)]
        private static void ShockMenu()
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null)
                return;
            Vector3 at = view.pivot;
            if (Physics.Raycast(view.camera.transform.position, view.camera.transform.forward, out RaycastHit hit, 1000))
                at = hit.point;
            FoliageEffects effects = FoliageEffects.For(SceneManager.GetActiveScene());
            effects?.GrassWaves.Trigger(at);
            Debug.Log($"Grass shock wave at {at} ({GrassShockSettings.Default}).");
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;
            int slash = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, slash));
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }
    }

    /// <summary>Clears the grass shock waves when Play ends: the editor's clock is not the one the wave was started on.</summary>
    [InitializeOnLoad]
    internal static class GrassShockPlayModeReset
    {
        static GrassShockPlayModeReset() => EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode || state == PlayModeStateChange.ExitingEditMode)
                GrassShockwaves.UploadNone();
        };
    }
}
