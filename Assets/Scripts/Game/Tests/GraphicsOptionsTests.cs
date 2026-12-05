using NUnit.Framework;
using PWTA.MapTool;

namespace PWTA.Game
{
    /// <summary>The world's graphics options reach its scene's terrains and are undone when the world shuts down.</summary>
    public sealed class GraphicsOptionsTests
    {
        [Test]
        public void SetGrassChangesTheWorldsTerrainsAndShutdownPutsThemBack()
        {
            GrassQualityTests.WithGrassTerrain((terrain, grass, _) =>
            {
                GameWorld world = GameWorld.Create();
                try
                {
                    Assert.That(world.Graphics.Grass, Is.EqualTo(world.GraphicsOptions.Grass), "edit mode: the starting value, not applied");
                    Assert.That(terrain.detailObjectDensity, Is.EqualTo(0.8f).Within(1e-5f), "edit mode leaves the terrain alone");
                    Assert.That(world.Graphics.GrassTerrains, Is.EqualTo(1));

                    world.Graphics.SetGrass(GrassQuality.Low);
                    Assert.That(world.Graphics.GrassPending, Is.False, "the scene is loaded: applied at once");
                    Assert.That(world.Graphics.Grass, Is.EqualTo(GrassQuality.Low));
                    Assert.That(terrain.detailObjectDensity, Is.EqualTo(0.4f).Within(1e-5f));
                    Assert.That(grass.GetShaderPassEnabled(GrassQualityControl.ShadowPass), Is.False);
                }
                finally
                {
                    world.Shutdown();
                }
                Assert.That(terrain.detailObjectDensity, Is.EqualTo(0.8f).Within(1e-5f));
                Assert.That(terrain.detailObjectDistance, Is.EqualTo(70));
                Assert.That(grass.GetShaderPassEnabled(GrassQualityControl.ShadowPass), Is.True);
                UnityEngine.Object.DestroyImmediate(world.gameObject);
            });
        }
    }
}
