using UnityEngine;

// HDRP-only feature (HDAdditionalLightData.RequestSubShadowMapRendering) with no URP equivalent.
// Kept as a no-op so existing scene/prefab references to this component stay valid.
[ExecuteAlways]
[RequireComponent(typeof(Light))]
public class StaggeredCascade : MonoBehaviour
{
    public enum Mode
    {
        None = -1,
        Full0Alt12Fix3 = 0,
        Full01Alt23 = 1,
        Full012Fix3 = 2,
    }

    public Mode mode;
}
