using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    /// <summary>Renders a map with a temporary camera into pixels, then puts the editor back as it was.</summary>
    internal static class CaptureCamera
    {
        /// <summary>
        /// Renders <paramref name="map"/>'s scene at <paramref name="width"/> × <paramref name="height"/> with a camera set up
        /// by <paramref name="setup"/>. Shadows reach at least <paramref name="shadowDistance"/>; <paramref name="fog"/> off
        /// renders without fog. Other open scenes are hidden meanwhile.
        /// </summary>
        public static Color32[] Render(MapTerrainRoot map, int width, int height, float shadowDistance,
            Action<Camera> setup, bool fog = true)
        {
            var holder = new GameObject("Map Capture Camera") { hideFlags = HideFlags.HideAndDontSave };
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float previousShadowDistance = pipeline != null ? pipeline.shadowDistance : 0;
            float previousLodBias = QualitySettings.lodBias;
            RenderTexture target = null;
            RenderTexture previousActive = RenderTexture.active;
            // Camera.scene does not restrict SRP rendering, so other open scenes (often other maps at the
            // same origin) are hidden for the capture. Lighting comes from the active scene, so the map is made active.
            var hidden = new List<GameObject>();
            var previousScene = SceneManager.GetActiveScene();
            bool previousFog = RenderSettings.fog;
            try
            {
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    var scene = SceneManager.GetSceneAt(i);
                    if (!scene.isLoaded || scene == map.gameObject.scene)
                        continue;
                    foreach (GameObject root in scene.GetRootGameObjects())
                        if (root.activeSelf)
                        {
                            root.SetActive(false);
                            hidden.Add(root);
                        }
                }
                SceneManager.SetActiveScene(map.gameObject.scene);
                if (!fog)
                    RenderSettings.fog = false;

                var camera = holder.AddComponent<Camera>();
                camera.enabled = false;
                camera.scene = map.gameObject.scene;
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.backgroundColor = new Color(0.2f, 0.22f, 0.24f);
                setup(camera);
                var cameraData = camera.GetUniversalAdditionalCameraData();
                cameraData.renderPostProcessing = true;
                cameraData.renderShadows = true;
                cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

                if (pipeline != null)
                    pipeline.shadowDistance = Mathf.Max(previousShadowDistance, shadowDistance);
                QualitySettings.lodBias = Mathf.Max(previousLodBias, 8);

                target = RenderTexture.GetTemporary(width, height, 24);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                try
                {
                    texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                    texture.Apply(false);
                    Color32[] pixels = texture.GetPixels32();
                    for (int i = 0; i < pixels.Length; i++)
                        pixels[i].a = 255;
                    return pixels;
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(texture);
                }
            }
            finally
            {
                RenderSettings.fog = previousFog;
                if (previousScene.IsValid() && previousScene.isLoaded)
                    SceneManager.SetActiveScene(previousScene);
                foreach (GameObject root in hidden)
                    if (root != null)
                        root.SetActive(true);
                RenderTexture.active = previousActive;
                if (target != null)
                    RenderTexture.ReleaseTemporary(target);
                if (pipeline != null)
                    pipeline.shadowDistance = previousShadowDistance;
                QualitySettings.lodBias = previousLodBias;
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }
    }
}
