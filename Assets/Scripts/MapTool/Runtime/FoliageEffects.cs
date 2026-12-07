using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    /// <summary>
    /// The foliage effects of one scene: its shock waves (<see cref="Shockwaves"/>, and the procedural grass's
    /// <see cref="GrassWaves"/>) and the pushes of its <see cref="FoliageInteractor"/>s (<see cref="Interaction"/>, which
    /// the procedural grass follows too). Before each camera renders, the effects of the active
    /// scene set the shader globals the BotD wind code reads, and how far that camera looks down (<see cref="GrassView"/>);
    /// effects of other loaded scenes wait.
    /// <para>
    /// Find a scene's effects with <see cref="For(Scene)"/>, once, where an object joins its scene (an interactor's
    /// OnEnable, the game world's start). A scene without one gets a hidden one that is not saved.
    /// </para>
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Map Tool/Foliage Effects")]
    public sealed class FoliageEffects : MonoBehaviour
    {
        [SerializeField, Min(0), Tooltip("Shock wave sway frequency, radians per second (about 1 Hz at 6.5).")]
        private float shockFrequency = FoliageShockwaves.DefaultFrequency;

        private FoliageShockwaves shockwaves;
        private FoliageInteraction interaction;
        private GrassShockwaves grassWaves;

        public FoliageShockwaves Shockwaves => shockwaves ??= new FoliageShockwaves { Frequency = shockFrequency };
        public FoliageInteraction Interaction => interaction ??= new FoliageInteraction();
        /// <summary>
        /// The procedural grass's shock waves (up to <see cref="GrassShockwaves.MaxWaves"/> at once). Unlike
        /// <see cref="Shockwaves"/> they set their shader globals when triggered, not before each camera.
        /// </summary>
        public GrassShockwaves GrassWaves => grassWaves ??= new GrassShockwaves();

        /// <summary>
        /// The effects of <paramref name="scene"/>: the first <see cref="FoliageEffects"/> in it, or a new hidden one that
        /// is not saved with the scene. Null when the scene is not loaded yet (objects enabled while it loads try again
        /// later). Call it where an object enters its scene.
        /// </summary>
        public static FoliageEffects For(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
                return null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var found = root.GetComponentInChildren<FoliageEffects>(true);
                if (found != null)
                    return found;
            }
            // Not saved, but an ordinary member of the scene otherwise: it goes when the scene unloads or Play starts.
            var holder = new GameObject("Foliage Effects")
            {
                hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild,
            };
            SceneManager.MoveGameObjectToScene(holder, scene);
            return holder.AddComponent<FoliageEffects>();
        }

        /// <summary>The effects of the scene <paramref name="member"/> is in (see <see cref="For(Scene)"/>).</summary>
        public static FoliageEffects For(Component member) => member != null ? For(member.gameObject.scene) : null;

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += Upload;

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Upload;
            if (gameObject.scene == SceneManager.GetActiveScene())
            {
                FoliageShockwaves.UploadNone();
                FoliageInteraction.UploadNone();
                GrassShockwaves.UploadNone();
                GrassView.UploadNone();
            }
        }

        private void OnValidate()
        {
            if (shockwaves != null)
                shockwaves.Frequency = shockFrequency;
        }

        private void Upload(ScriptableRenderContext context, Camera camera)
        {
            if (gameObject.scene != SceneManager.GetActiveScene())
                return;
            Shockwaves.Upload();
            Interaction.Upload(camera.transform.position);
            GrassView.Upload(camera);
        }
    }
}
