using System;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PWTA.MapTool
{
    /// <summary>
    /// Grass quality applied to a terrain at run time: density, distance and grass shadows, and back again. Each test uses
    /// its own scene, terrain and grass material (a copy, so the project's shared material is never touched).
    /// </summary>
    public sealed class GrassQualityTests
    {
        /// <summary>
        /// A scene with one terrain (Detail Density 0.8, Detail Distance 70) whose detail layer is a mesh drawn with a
        /// procedural grass material, plus a second layer with some other material.
        /// </summary>
        public static void WithGrassTerrain(Action<Terrain, Material, Material> test)
        {
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var grass = new Material(Shader.Find(GrassQualityControl.ShaderName));
            var other = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var data = new TerrainData { heightmapResolution = 33, size = new Vector3(16, 4, 16) };
            try
            {
                data.SetDetailResolution(64, 32);
                data.detailPrototypes = new[] { Layer("Grass", grass), Layer("Other", other) };
                Terrain terrain = Terrain.CreateTerrainGameObject(data).GetComponent<Terrain>();
                terrain.detailObjectDensity = 0.8f;
                terrain.detailObjectDistance = 70;
                test(terrain, grass, other);
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
                Object.DestroyImmediate(grass);
                Object.DestroyImmediate(other);
                Object.DestroyImmediate(data);
            }

            DetailPrototype Layer(string name, Material material)
            {
                // A scene object stands in for the prefab: the control only reads its renderers' materials.
                var holder = new GameObject(name);
                holder.AddComponent<MeshFilter>();
                holder.AddComponent<MeshRenderer>().sharedMaterial = material;
                holder.SetActive(false);
                return new DetailPrototype { prototype = holder, usePrototypeMesh = true, useInstancing = true, renderMode = DetailRenderMode.VertexLit };
            }
        }

        [Test]
        public void ApplyingAQualitySetsDensityDistanceAndGrassShadowsFromTheAuthoredValues()
        {
            WithGrassTerrain((terrain, grass, other) =>
            {
                var control = GrassQualityControl.ForScene(terrain.gameObject.scene);
                Assert.That(control.TerrainCount, Is.EqualTo(1));
                Assert.That(control.Materials, Is.EqualTo(new[] { grass }), "only the procedural grass material");

                control.Apply(GrassQuality.Low);
                Assert.That(terrain.detailObjectDensity, Is.EqualTo(0.4f).Within(1e-5f), "0.8 painted × 0.5");
                Assert.That(terrain.detailObjectDistance, Is.EqualTo(50));
                Assert.That(grass.GetShaderPassEnabled(GrassQualityControl.ShadowPass), Is.False);
                Assert.That(other.GetShaderPassEnabled(GrassQualityControl.ShadowPass), Is.True, "other materials keep their shadows");

                // Again and again: always from the authored values, never compounding.
                control.Apply(GrassQuality.Medium);
                control.Apply(GrassQuality.Medium);
                Assert.That(terrain.detailObjectDensity, Is.EqualTo(0.6f).Within(1e-5f));
                Assert.That(terrain.detailObjectDistance, Is.EqualTo(65));

                control.Apply(GrassQuality.High);
                Assert.That(terrain.detailObjectDensity, Is.EqualTo(0.8f).Within(1e-5f));
                Assert.That(terrain.detailObjectDistance, Is.EqualTo(70), "never farther than the map's own 70 m");
                Assert.That(grass.GetShaderPassEnabled(GrassQualityControl.ShadowPass), Is.True);
                Assert.That(control.Current, Is.EqualTo(GrassQuality.High));
            });
        }

        [Test]
        public void RestorePutsTheTerrainAndTheMaterialBackAsAuthored()
        {
            WithGrassTerrain((terrain, grass, other) =>
            {
                var control = GrassQualityControl.ForScene(terrain.gameObject.scene);
                control.Apply(new GrassQuality(0.1f, 5, false));
                control.Restore();
                Assert.That(terrain.detailObjectDensity, Is.EqualTo(0.8f).Within(1e-5f));
                Assert.That(terrain.detailObjectDistance, Is.EqualTo(70));
                Assert.That(grass.GetShaderPassEnabled(GrassQualityControl.ShadowPass), Is.True);
                Assert.That(control.Current, Is.Null);

                // A material authored without grass shadows stays without them, whatever the quality.
                grass.SetShaderPassEnabled(GrassQualityControl.ShadowPass, false);
                var second = GrassQualityControl.ForScene(terrain.gameObject.scene);
                second.Apply(GrassQuality.High);
                Assert.That(grass.GetShaderPassEnabled(GrassQualityControl.ShadowPass), Is.False);
            });
        }

        [Test]
        public void QualityValuesClampAndThePresetsGoFromCheapToFull()
        {
            var q = new GrassQuality(2, -5, true);
            Assert.That(q.Density, Is.EqualTo(1));
            Assert.That(q.Distance, Is.Zero);
            Assert.That(GrassQuality.Low.Density, Is.LessThan(GrassQuality.Medium.Density));
            Assert.That(GrassQuality.Medium.Density, Is.LessThan(GrassQuality.High.Density));
            Assert.That(GrassQuality.High.Shadows && !GrassQuality.Medium.Shadows && !GrassQuality.Low.Shadows, Is.True);
            Assert.That(GrassQuality.Low.WithShadows(true), Is.EqualTo(new GrassQuality(0.5f, 50, true)));
        }
    }
}
