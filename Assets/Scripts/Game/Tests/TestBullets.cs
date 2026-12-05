using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Bullet prefabs for tests: a bare <see cref="BulletModel"/> (no body, no trail) firing a given round.</summary>
    internal static class TestBullets
    {
        /// <summary>
        /// An inactive bullet "prefab" in the active scene that fires <paramref name="round"/> (a default round when null).
        /// It goes with the test's scene.
        /// </summary>
        public static BulletModel Of(ProjectileDefinition round)
        {
            var root = new GameObject("Test Bullet");
            root.SetActive(false);
            var model = root.AddComponent<BulletModel>();
            model.Configure(round, null, null, Color.white);
            return model;
        }
    }
}
