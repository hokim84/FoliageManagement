using PWTA.MapTool;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PWTA.Game
{
    /// <summary>
    /// Graphics options that can change while the game runs (an options menu calls these). For now the terrain grass:
    /// <see cref="SetGrass"/> applies a <see cref="GrassQuality"/> to the terrains of the world's scene
    /// (<see cref="GrassQualityControl"/>). In Play the world starts with <see cref="GraphicsOptions.Grass"/>; on shutdown
    /// the terrains and the shared grass materials are put back as they were authored.
    /// <para>
    /// The world starts while its scene is still loading, when the scene's objects cannot be looked up yet: a quality set
    /// then waits and is applied on the first tick after the scene has loaded.
    /// </para>
    /// </summary>
    public sealed class GraphicsOptionsManager : GameManager
    {
        private GrassQualityControl control;
        private GrassQuality grass;
        private bool pending;

        /// <summary>The grass quality asked for (in effect once <see cref="GrassPending"/> is false).</summary>
        public GrassQuality Grass => grass;
        /// <summary>A grass quality waits for the scene to finish loading.</summary>
        public bool GrassPending => pending;
        /// <summary>Terrains the grass options reach (0 while the scene is loading).</summary>
        public int GrassTerrains => SceneLoaded ? Control.TerrainCount : 0;

        private Scene Scene => World.gameObject.scene;
        private bool SceneLoaded => Scene.IsValid() && Scene.isLoaded;
        private GrassQualityControl Control => control ??= GrassQualityControl.ForScene(Scene);

        protected internal override void Initialize()
        {
            grass = World.GraphicsOptions.Grass;
            // Only in Play: edit-mode worlds (tools, tests) leave the authored terrains alone unless told otherwise.
            if (Application.isPlaying)
                SetGrass(grass);
        }

        /// <summary>Draws the terrain grass at <paramref name="quality"/> from now on (or once the scene has loaded).</summary>
        public void SetGrass(GrassQuality quality)
        {
            grass = quality;
            pending = true;
            ApplyIfLoaded();
        }

        protected internal override void Tick(float dt)
        {
            if (pending)
                ApplyIfLoaded();
        }

        private void ApplyIfLoaded()
        {
            if (!SceneLoaded)
                return;
            Control.Apply(grass);
            pending = false;
        }

        protected internal override void Shutdown()
        {
            control?.Restore();
            control = null;
            pending = false;
        }
    }
}
