using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// How far the camera about to render looks down, for the procedural grass: seen from above, its blades lean further
    /// out of their clumps (the material's Lean Seen From Above) so their length shows and they cover the ground.
    /// <see cref="FoliageEffects"/> uploads it before each camera, so every pass of that camera (colour, depth, shadows)
    /// bends the blades alike.
    /// </summary>
    public static class GrassView
    {
        /// <summary>Shader global: the sine of the camera's pitch below the horizon, 0 (level or looking up) to 1 (straight down).</summary>
        public static readonly int DownId = Shader.PropertyToID("_GrassViewDown");

        /// <summary>The sine of <paramref name="camera"/>'s pitch below the horizon, 0..1.</summary>
        public static float Down(Camera camera) => camera != null ? Mathf.Clamp01(-camera.transform.forward.y) : 0;

        /// <summary>Sets <see cref="DownId"/> for <paramref name="camera"/>.</summary>
        public static void Upload(Camera camera) => Shader.SetGlobalFloat(DownId, Down(camera));

        /// <summary>Back to level: no extra lean.</summary>
        public static void UploadNone() => Shader.SetGlobalFloat(DownId, 0);
    }
}
