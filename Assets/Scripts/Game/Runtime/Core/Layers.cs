using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Unity layers the game draws by (the renderer's features filter on them).</summary>
    public static class Layers
    {
        /// <summary>The player's body and what it carries: its silhouette is drawn through what hides it (<c>PlayerSilhouette.shader</c>).</summary>
        public const string PlayerName = "Player";

        /// <summary>Puts <paramref name="root"/> and everything under it on <paramref name="layer"/>.</summary>
        public static void Set(GameObject root, int layer)
        {
            if (root == null)
                return;
            foreach (Transform part in root.GetComponentsInChildren<Transform>(true))
                part.gameObject.layer = layer;
        }
    }
}
