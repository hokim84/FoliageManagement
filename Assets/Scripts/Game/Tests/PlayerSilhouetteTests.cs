using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>The player's silhouette through what hides it: the layer, the player's parts on it, and the renderer's passes.</summary>
    public sealed class PlayerSilhouetteTests
    {
        private const string MaterialPath = "Assets/Map Resources/Effects/Player Silhouette.mat";

        private static int PlayerLayer => LayerMask.NameToLayer(Layers.PlayerName);

        [Test]
        public void SettingALayerCoversEverythingUnderIt()
        {
            var root = new GameObject("Root");
            try
            {
                var child = new GameObject("Child");
                child.transform.SetParent(root.transform);
                var hidden = new GameObject("Hidden");
                hidden.transform.SetParent(child.transform);
                hidden.SetActive(false);
                Layers.Set(root, 6);
                Assert.That(new[] { root, child, hidden }.Select(o => o.layer), Is.All.EqualTo(6));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void ThePlayerPrefabIsOnThePlayerLayer()
        {
            Assert.That(PlayerLayer, Is.GreaterThanOrEqualTo(0), "the Player layer exists");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Prefab/PlayerCharacter.prefab");
            Assert.That(prefab.layer, Is.EqualTo(PlayerLayer), "its body parts and gun take the root's layer");
            foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                Assert.That(renderer.gameObject.layer, Is.EqualTo(PlayerLayer), renderer.name);
        }

        [Test]
        public void TheSilhouetteShaderHasAMaskAndASilhouettePass()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            Assert.That(material, Is.Not.Null);
            Assert.That(material.shader.name, Is.EqualTo("Planting Day/Player Silhouette"));
            Assert.That(material.shader.isSupported);
            Assert.That(material.passCount, Is.EqualTo(2));
            Assert.That(material.GetPassName(0), Is.EqualTo("Mask"));
            Assert.That(material.GetPassName(1), Is.EqualTo("Silhouette"));
        }

        [TestCase("Assets/Settings/PC_Renderer.asset")]
        [TestCase("Assets/Settings/Mobile_Renderer.asset")]
        public void TheRendererMarksThePlayerThenDrawsItsSilhouette(string path)
        {
            var data = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(path);
            var mask = data.rendererFeatures.OfType<RenderObjects>().FirstOrDefault(f => f.name == "Player Silhouette Mask");
            var silhouette = data.rendererFeatures.OfType<RenderObjects>().FirstOrDefault(f => f.name == "Player Silhouette");
            Assert.That(mask, Is.Not.Null);
            Assert.That(silhouette, Is.Not.Null);
            Assert.That(data.rendererFeatures.IndexOf(mask), Is.LessThan(data.rendererFeatures.IndexOf(silhouette)), "mask first");
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            foreach (var (feature, pass) in new[] { (mask, 0), (silhouette, 1) })
            {
                // On or off is a choice made in the renderer asset; only how it is set up is checked.
                var settings = feature.settings;
                Assert.That(settings.Event, Is.EqualTo(RenderPassEvent.AfterRenderingOpaques));
                Assert.That(settings.filterSettings.RenderQueueType, Is.EqualTo(RenderQueueType.Opaque));
                Assert.That(settings.filterSettings.LayerMask.value, Is.EqualTo(1 << PlayerLayer), "only the player");
                Assert.That(settings.overrideMaterial, Is.EqualTo(material));
                Assert.That(settings.overrideMaterialPassIndex, Is.EqualTo(pass));
                Assert.That(settings.overrideDepthState, Is.False, "the shader's own depth and stencil tests");
            }
        }
    }
}
