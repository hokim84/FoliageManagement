using UnityEditor;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Creates the editable test backpack prefab (<see cref="PrefabPath"/>) and its URP/Lit materials,
    /// and wires it into <see cref="PlayerCharacterPrefabPath"/>'s <see cref="PlayerBody"/>.
    /// Safe to run again; overwrites the prefab in place while preserving its GUID.
    /// </summary>
    public static class BackpackSetup
    {
        public const string PrefabPath = "Assets/Characters/Prefab/TestBackpack.prefab";
        public const string PlayerCharacterPrefabPath = "Assets/Characters/Prefab/PlayerCharacter.prefab";
        private const string MaterialsFolder = "Assets/Characters/Materials";

        [MenuItem("Planting Day/Create Test Backpack Prefab")]
        public static GameObject CreatePrefab()
        {
            EnsureFolder(MaterialsFolder);
            Material canvas = EnsureMaterial("BackpackCanvas", new Color(0.32f, 0.36f, 0.24f), 0.15f);
            Material leather = EnsureMaterial("BackpackLeather", new Color(0.28f, 0.18f, 0.11f), 0.3f);
            Material bedroll = EnsureMaterial("BackpackBedroll", new Color(0.62f, 0.54f, 0.38f), 0.12f);
            Material brass = EnsureMaterial("BackpackBrass", new Color(0.85f, 0.68f, 0.24f), 0.7f, metallic: 0.85f);

            var root = new GameObject("TestBackpack");
            try
            {
                // Pivot sits at top strap level (0, 0, 0); +Z forward, -Z back, -Y down.
                Part(PrimitiveType.Cube, "Body", root.transform, new Vector3(0f, -0.17f, -0.09f), Vector3.zero, new Vector3(0.30f, 0.38f, 0.17f), canvas);
                Part(PrimitiveType.Cube, "TopFlap", root.transform, new Vector3(0f, 0.01f, -0.095f), new Vector3(8f, 0f, 0f), new Vector3(0.31f, 0.06f, 0.19f), leather);
                Part(PrimitiveType.Cube, "FrontPocket", root.transform, new Vector3(0f, -0.23f, -0.185f), Vector3.zero, new Vector3(0.21f, 0.16f, 0.055f), leather);
                Part(PrimitiveType.Cube, "Buckle", root.transform, new Vector3(0f, -0.15f, -0.215f), Vector3.zero, new Vector3(0.055f, 0.045f, 0.02f), brass);
                Part(PrimitiveType.Cylinder, "Bedroll", root.transform, new Vector3(0f, 0.075f, -0.085f), new Vector3(0f, 0f, 90f), new Vector3(0.095f, 0.18f, 0.095f), bedroll);

                var charmPivot = new GameObject("Backpack Charm");
                charmPivot.transform.SetParent(root.transform, false);
                var charmSpring = charmPivot.AddComponent<SpringAttachment>();
                charmSpring.Configure(
                    new Vector3(0.165f, -0.08f, -0.11f),
                    Quaternion.identity,
                    swingStiffness: 95f,
                    swingDamping: 14f,
                    inertia: 1.2f,
                    gravity: 0.22f,
                    pitchBackLimit: 24f,
                    pitchForwardLimit: 14f,
                    rollLimit: 20f,
                    verticalMaxBounce: 0.012f);
                Part(PrimitiveType.Cylinder, "CharmCord", charmPivot.transform, new Vector3(0f, -0.045f, 0f), Vector3.zero, new Vector3(0.012f, 0.045f, 0.012f), leather);
                Part(PrimitiveType.Sphere, "CharmTag", charmPivot.transform, new Vector3(0f, -0.105f, 0f), Vector3.zero, new Vector3(0.055f, 0.065f, 0.025f), brass);

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                WireToPlayerCharacter(prefab);
                AssetDatabase.SaveAssets();
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void WireToPlayerCharacter(GameObject backpackPrefab)
        {
            if (backpackPrefab == null || AssetDatabase.LoadAssetAtPath<GameObject>(PlayerCharacterPrefabPath) == null)
                return;
            GameObject contents = PrefabUtility.LoadPrefabContents(PlayerCharacterPrefabPath);
            try
            {
                var body = contents.GetComponent<PlayerBody>();
                if (body != null)
                {
                    var serialized = new SerializedObject(body);
                    serialized.FindProperty("showBackpack").boolValue = true;
                    serialized.FindProperty("backpackPrefab").objectReferenceValue = backpackPrefab;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(contents, PlayerCharacterPrefabPath);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static Material EnsureMaterial(string name, Color color, float smoothness, float metallic = 0f)
        {
            string path = $"{MaterialsFolder}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null)
                return mat;
            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(lit) { name = name };
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;
            int slash = folder.LastIndexOf('/');
            string parent = folder.Substring(0, slash);
            string leaf = folder.Substring(slash + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static void Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 euler, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localEulerAngles = euler;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }
    }
}
