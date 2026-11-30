using System;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace PWTA.MapTool
{
    [SetUpFixture]
    public sealed class MapTestSceneSetup
    {
        private string scenePath;

        [OneTimeSetUp]
        public void SaveTestRunnerScene()
        {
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
