using System;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    /// <summary>
    /// Saves the Edit Mode runner's untitled scene so tests can open scenes beside it. A set-up fixture covers only its own
    /// namespace and assembly, so other test assemblies derive their own (see PWTA.Game.GameTestSceneSetup).
    /// </summary>
    [SetUpFixture]
    public class MapTestSceneSetup
    {
        private string scenePath;

        [OneTimeSetUp]
        public void SaveTestRunnerScene()
        {
            // Host scenes of interrupted runs are never torn down; remove any that are not open.
            foreach (string guid in AssetDatabase.FindAssets("MapTestHost- t:Scene", new[] { "Assets" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith("Assets/MapTestHost-", StringComparison.Ordinal) && !SceneManager.GetSceneByPath(path).isLoaded)
                    AssetDatabase.DeleteAsset(path);
            }

            var scene = SceneManager.GetActiveScene();
            if (!string.IsNullOrEmpty(scene.path))
                return;

            // The Edit Mode runner supplies an untitled scene, which Unity cannot open scenes alongside.
            scenePath = $"Assets/MapTestHost-{Guid.NewGuid():N}.unity";
            Assert.That(EditorSceneManager.SaveScene(scene, scenePath), Is.True);
        }

        [OneTimeTearDown]
        public void RemoveTestRunnerScene()
        {
            if (string.IsNullOrEmpty(scenePath))
                return;
            var scene = SceneManager.GetSceneByPath(scenePath);
            if (scene.isLoaded)
            {
                if (SceneManager.sceneCount == 1)
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                else
                    EditorSceneManager.CloseScene(scene, true);
            }
            AssetDatabase.DeleteAsset(scenePath);
        }
    }
}
