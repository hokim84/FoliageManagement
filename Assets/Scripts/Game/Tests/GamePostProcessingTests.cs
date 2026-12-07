using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PWTA.Game
{
    /// <summary>
    /// The game's own post-processing on the Game World prefab: Bloom over every map's atmosphere volume, so emissive
    /// rounds and sparks glow while the lit scene does not.
    /// </summary>
    public sealed class GamePostProcessingTests
    {
        private const string PrefabPath = "Assets/Map Resources/Game World.prefab";
        private const int MapAtmospherePriority = 1;   // MapAtmosphere's "Post Processing" volume

        [Test]
        public void TheGameWorldBloomsEmissiveEffectsOverTheMapButLeavesTheGradeToTheMap()
        {
            var world = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Volume[] volumes = world.GetComponentsInChildren<Volume>(true);
            Assert.That(volumes, Has.Length.EqualTo(1));
            Volume volume = volumes[0];
            Assert.That(volume.isGlobal, Is.True);
            Assert.That(volume.weight, Is.EqualTo(1));
            Assert.That(volume.priority, Is.GreaterThan(MapAtmospherePriority), "must win over the map's bloom");

            VolumeProfile profile = volume.sharedProfile;
            Assert.That(profile, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(profile), Is.Not.EqualTo(""), "a saved asset, not a scene-only profile");
            Assert.That(profile.components.Select(c => c.GetType()), Is.EqualTo(new[] { typeof(Bloom) }),
                "tonemapping, colour and vignette stay the map's");

            var bloom = (Bloom)profile.components[0];
            Assert.That(bloom.active, Is.True);
            Assert.That(bloom.intensity.overrideState && bloom.intensity.value > 0, Is.True);
            // Gamma threshold 0.85 is about 0.69 linear: the lit map stays under 0.5, HDR emission goes over.
            Assert.That(bloom.threshold.overrideState && bloom.threshold.value >= 0.85f, Is.True);
            Assert.That(bloom.scatter.overrideState, Is.True);
        }
    }
}
