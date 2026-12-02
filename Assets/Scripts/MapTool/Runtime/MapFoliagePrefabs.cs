using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// How a prefab's own root transform combines with an instance's scale. Unity's terrain trees apply the root's scale
    /// (a negative one mirrors) and ignore its position and rotation; layer instances, prefab objects and the navigation
    /// bake do the same, so one prefab looks and blocks alike whichever way it is placed.
    /// </summary>
    public static class MapFoliagePrefabs
    {
        /// <summary>World scale of an instance with the given width (X, Z) and height (Y) scale.</summary>
        public static Vector3 WorldScale(GameObject prefab, float widthScale, float heightScale) =>
            Vector3.Scale(prefab.transform.localScale, new Vector3(widthScale, heightScale, widthScale));

        /// <summary>Instance scale of a scene copy of the prefab: its world scale divided by the root's own scale, per axis.</summary>
        public static Vector3 InstanceScale(GameObject prefab, Vector3 lossyScale)
        {
            Vector3 root = prefab.transform.localScale;
            return new Vector3(Ratio(lossyScale.x, root.x), Ratio(lossyScale.y, root.y), Ratio(lossyScale.z, root.z));
        }

        /// <summary>A child mesh's transform relative to an instance's pivot, before the instance's position, yaw and scale.</summary>
        public static Matrix4x4 ChildMatrix(GameObject prefab, Transform child) =>
            Matrix4x4.Scale(prefab.transform.localScale) * prefab.transform.worldToLocalMatrix * child.localToWorldMatrix;

        private static float Ratio(float value, float root) => root != 0 ? value / root : value;
    }
}
