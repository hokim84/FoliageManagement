using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PWTA.MapTool
{
    /// <summary>
    /// How far the camera looks down, for the procedural grass's lean seen from above: worked out per camera and uploaded
    /// by the scene's foliage effects before that camera renders.
    /// </summary>
    public sealed class GrassViewTests
    {
        [TearDown]
        public void ClearGlobal() => GrassView.UploadNone();

        [Test]
        public void ItIsTheSineOfThePitchBelowTheHorizonAndZeroLookingLevelOrUp()
        {
            var camera = new GameObject("View").AddComponent<Camera>();
            try
            {
                float Down(float pitch)
                {
                    camera.transform.rotation = Quaternion.Euler(pitch, 123, 0);
                    return GrassView.Down(camera);
                }
                Assert.That(Down(0), Is.EqualTo(0).Within(1e-5f));
                Assert.That(Down(30), Is.EqualTo(0.5f).Within(1e-5f));
                Assert.That(Down(90), Is.EqualTo(1).Within(1e-5f));
                Assert.That(Down(-20), Is.EqualTo(0), "looking up: no lean");
                Assert.That(GrassView.Down(null), Is.EqualTo(0));

                GrassView.Upload(camera);
                Assert.That(Shader.GetGlobalFloat(GrassView.DownId), Is.EqualTo(0));
                camera.transform.rotation = Quaternion.Euler(60, 0, 0);
                GrassView.Upload(camera);
                Assert.That(Shader.GetGlobalFloat(GrassView.DownId), Is.EqualTo(Mathf.Sin(60 * Mathf.Deg2Rad)).Within(1e-5f));
                GrassView.UploadNone();
                Assert.That(Shader.GetGlobalFloat(GrassView.DownId), Is.EqualTo(0));
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
            }
        }

        [Test]
        public void EachCameraRendersWithItsOwnPitch()
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var target = new RenderTexture(16, 16, 16);
            try
            {
                Assert.That(FoliageEffects.For(scene), Is.Not.Null);
                float RenderedAt(float pitch)
                {
                    var camera = new GameObject("View").AddComponent<Camera>();
                    camera.transform.rotation = Quaternion.Euler(pitch, 0, 0);
                    camera.targetTexture = target;
                    Shader.SetGlobalFloat(GrassView.DownId, -1);
                    camera.Render();
                    Object.DestroyImmediate(camera.gameObject);
                    return Shader.GetGlobalFloat(GrassView.DownId);
                }
                Assert.That(RenderedAt(70), Is.EqualTo(Mathf.Sin(70 * Mathf.Deg2Rad)).Within(1e-4f));
                Assert.That(RenderedAt(10), Is.EqualTo(Mathf.Sin(10 * Mathf.Deg2Rad)).Within(1e-4f));
            }
            finally
            {
                target.Release();
                Object.DestroyImmediate(target);
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void TheGrassLeansOnlyOnceTheCameraLooksWellDown()
        {
            Shader shader = Shader.Find("Planting Day/Procedural Grass");
            Assert.That(shader, Is.Not.Null);
            float Default(string name)
            {
                int index = shader.FindPropertyIndex(name);
                Assert.That(index, Is.GreaterThanOrEqualTo(0), name);
                return shader.GetPropertyDefaultFloatValue(index);
            }
            float lean = Default("_TopViewLean"), from = Default("_TopViewFrom"), full = Default("_TopViewFull");
            Assert.That(lean, Is.GreaterThan(0).And.LessThanOrEqualTo(GrassClumpShape.MaxBendRadians));
            Assert.That(from, Is.GreaterThanOrEqualTo(30), "a low, side-on view keeps the upright blades");
            Assert.That(full, Is.GreaterThan(from).And.LessThanOrEqualTo(90));
        }
    }
}
