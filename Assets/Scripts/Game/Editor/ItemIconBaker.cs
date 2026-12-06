using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PWTA.Game
{
    /// <summary>
    /// Planting Day → Bake Item Icons: renders every <see cref="ItemDefinition"/>'s ground look (its primitive in its colour
    /// and glow) from above at an angle into a 128-pixel PNG sprite under <c>Items/Icons/</c> next to the item, and sets it as
    /// the item's icon. An icon set by hand (anywhere else) is kept. Run it again after changing an item's look.
    /// </summary>
    public static class ItemIconBaker
    {
        private const int Size = 128;
        private const string IconFolder = "Icons";

        [MenuItem("Planting Day/Bake Item Icons")]
        public static void BakeAll()
        {
            int baked = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(ItemDefinition)))
            {
                var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (item != null && Bake(item))
                    baked++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"Baked {baked} item icons.");
        }

        /// <summary>Bakes <paramref name="item"/>'s icon unless it has one set by hand. True when it baked.</summary>
        public static bool Bake(ItemDefinition item)
        {
            string itemPath = AssetDatabase.GetAssetPath(item);
            string folder = Path.Combine(Path.GetDirectoryName(itemPath) ?? "Assets", IconFolder).Replace('\\', '/');
            string iconPath = $"{folder}/{item.name}.png";
            if (item.Icon != null && AssetDatabase.GetAssetPath(item.Icon) != iconPath)
                return false;
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(Path.GetDirectoryName(folder), Path.GetFileName(folder));

            File.WriteAllBytes(iconPath, Render(item).EncodeToPNG());
            AssetDatabase.ImportAsset(iconPath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(iconPath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();

            item.Icon = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
            EditorUtility.SetDirty(item);
            return true;
        }

        // Rendered twice, over black and over white: the difference gives each pixel's coverage, so the icon's edges and
        // glow are see-through whatever the render pipeline does with the background's alpha.
        private static Texture2D Render(ItemDefinition item)
        {
            var preview = new PreviewRenderUtility();
            Material material = null;
            Mesh mesh = null;
            try
            {
                Material template = GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultMaterial : null;
                material = new Material(template != null ? template : new Material(Shader.Find("Standard"))) { color = item.Color };
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", item.Emission * 0.35f);
                var primitive = GameObject.CreatePrimitive(item.Shape);
                mesh = Object.Instantiate(primitive.GetComponent<MeshFilter>().sharedMesh);
                Object.DestroyImmediate(primitive);

                Camera camera = preview.camera;
                camera.orthographic = true;
                camera.orthographicSize = 0.72f;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 10;
                camera.transform.SetPositionAndRotation(new Vector3(0, 2.2f, -2.6f), Quaternion.Euler(40, 0, 0));
                camera.transform.position = camera.transform.rotation * new Vector3(0, 0, -4);
                preview.lights[0].intensity = 1.25f;
                preview.lights[0].transform.rotation = Quaternion.Euler(45, -35, 0);
                preview.lights[1].intensity = 0.55f;
                preview.ambientColor = new Color(0.35f, 0.35f, 0.38f);

                Vector3 scale = item.Shape == PrimitiveType.Capsule || item.Shape == PrimitiveType.Cylinder
                    ? new Vector3(0.62f, 0.5f, 0.62f) : Vector3.one * 0.82f;
                Quaternion pose = Quaternion.Euler(0, 35, item.Shape == PrimitiveType.Capsule || item.Shape == PrimitiveType.Cylinder ? 25 : 0);
                Matrix4x4 matrix = Matrix4x4.TRS(Vector3.zero, pose, scale);

                Texture2D black = Shot(preview, mesh, material, matrix, Color.black);
                Texture2D white = Shot(preview, mesh, material, matrix, Color.white);
                var result = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
                Color[] onBlack = black.GetPixels(), onWhite = white.GetPixels(), pixels = new Color[onBlack.Length];
                for (int i = 0; i < pixels.Length; i++)
                {
                    Color b = onBlack[i], w = onWhite[i];
                    float alpha = Mathf.Clamp01(1 - ((w.r - b.r) + (w.g - b.g) + (w.b - b.b)) / 3);
                    pixels[i] = alpha > 0.002f ? new Color(b.r / alpha, b.g / alpha, b.b / alpha, alpha) : Color.clear;
                }
                result.SetPixels(pixels);
                result.Apply();
                Object.DestroyImmediate(black);
                Object.DestroyImmediate(white);
                return result;
            }
            finally
            {
                preview.Cleanup();
                if (material != null) Object.DestroyImmediate(material);
                if (mesh != null) Object.DestroyImmediate(mesh);
            }
        }

        private static Texture2D Shot(PreviewRenderUtility preview, Mesh mesh, Material material, Matrix4x4 matrix, Color background)
        {
            preview.BeginStaticPreview(new Rect(0, 0, Size, Size));
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = background;
            preview.DrawMesh(mesh, matrix, material, 0);
            preview.camera.Render();
            Texture2D shot = preview.EndStaticPreview();
            if (shot.width == Size && shot.height == Size)
                return shot;
            // A high-DPI screen renders larger: scale down.
            var target = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(shot, target);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var scaled = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            scaled.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
            scaled.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(shot);
            return scaled;
        }
    }
}
