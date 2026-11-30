using System;
using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    internal static class MapPrefabSample
    {
        private const string Folder = "Assets/Maps/PrefabPaletteSample";
        private const string PalettePath = Folder + "/Mining Village.asset";

        public static MapPrefabPalette LoadOrCreate()
        {
            var existing = AssetDatabase.LoadAssetAtPath<MapPrefabPalette>(PalettePath);
            if (existing != null)
                return existing;
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("The sample palette requires URP Lit.");
            TerrainSurfaceSample.EnsureFolder("Assets", "Maps");
            TerrainSurfaceSample.EnsureFolder(MapWorkspace.MapsFolder, "PrefabPaletteSample");

            Material roof = MaterialFor(shader, "Slate", new Color(0.24f, 0.27f, 0.29f));
            Material door = MaterialFor(shader, "Dark timber", new Color(0.24f, 0.15f, 0.10f));
            var palette = ScriptableObject.CreateInstance<MapPrefabPalette>();
            palette.Add(Cottage(shader, "Miners Cottage", new Color(0.43f, 0.31f, 0.21f), 4.5f, roof, door));
            palette.Add(Cottage(shader, "Foremans Cottage", new Color(0.56f, 0.45f, 0.28f), 5, roof, door));
            palette.Add(Cottage(shader, "Storekeepers Cottage", new Color(0.36f, 0.33f, 0.22f), 5.5f, roof, door));
            AssetDatabase.CreateAsset(palette, PalettePath);
            AssetDatabase.SaveAssetIfDirty(palette);
            return palette;
        }

        private static MapPrefabEntry Cottage(Shader shader, string name, Color color, float width, Material roof, Material door)
        {
            const float length = 4;
            string path = $"{Folder}/{name}.prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Material timber = MaterialFor(shader, name + " Timber", color);
                var root = new GameObject(name);
                try
                {
                    Cube(root.transform, "Timber walls", new Vector3(0, 1.25f, 0), new Vector3(width, 2.5f, length), timber);
                    Cube(root.transform, "Door", new Vector3(0, 0.9f, length / 2 + 0.03f), new Vector3(0.85f, 1.8f, 0.1f), door);
                    Cube(root.transform, "Left roof", new Vector3(-width / 4, 2.85f, 0),
                        new Vector3(width * 0.6f, 0.18f, length + 0.5f), roof, 17);
                    Cube(root.transform, "Right roof", new Vector3(width / 4, 2.85f, 0),
                        new Vector3(width * 0.6f, 0.18f, length + 0.5f), roof, -17);
                    prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                    if (prefab == null)
                        throw new InvalidOperationException($"Could not save '{path}'.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }

            MapPrefabSettings settings = MapPrefabSettings.Default;
            settings.footprintXZ = new Rect(-width / 2, -length / 2, width, length);
            settings.minimumSpacing = 1;
            settings.hasEntrance = true;
            settings.entranceLocalPosition = new Vector3(0, 0, length / 2 + 0.65f);
            return new MapPrefabEntry
            {
                label = name,
                prefab = prefab,
                tags = new[] { "worn", "wooden", "building", "mining", "낡은", "목조", "건물", "폐광" },
                settings = settings
            };
        }

        private static Material MaterialFor(Shader shader, string name, Color color)
        {
            string path = $"{Folder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null)
                return material;
            material = new Material(shader) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static void Cube(Transform parent, string name, Vector3 position, Vector3 scale, Material material, float pitch = 0)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(0, 0, pitch));
            cube.transform.localScale = scale;
            cube.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
