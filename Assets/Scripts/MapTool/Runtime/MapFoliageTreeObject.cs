using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Marks a prefab instance that a foliage region generated under the Foliage Trees root. It remembers where the
    /// generator put the instance, so a later regeneration can tell untouched objects (replaced) from objects the
    /// author moved, rotated or scaled (kept).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapFoliageTreeObject : MonoBehaviour
    {
        [SerializeField, HideInInspector] private string regionId;
        [SerializeField, HideInInspector] private Vector3 generatedPosition;
        [SerializeField, HideInInspector] private float generatedYaw;
        [SerializeField, HideInInspector] private Vector3 generatedScale;
        [SerializeField, HideInInspector] private float clearance;
        [SerializeField, Tooltip("Keep this object when its region is generated again.")] private bool pinned;

        public string RegionId => regionId;
        public float Clearance => clearance;
        public bool Pinned => pinned;
        public Vector3 GeneratedPosition => generatedPosition;

        /// <summary>True when the object no longer matches what the generator placed.</summary>
        public bool Edited =>
            (transform.position - generatedPosition).sqrMagnitude > 1e-6f ||
            Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, generatedYaw)) > 0.01f ||
            (transform.lossyScale - generatedScale).sqrMagnitude > 1e-6f;

        /// <summary>Whether a regeneration of the region must leave this object alone.</summary>
        public bool KeepOnRegenerate => pinned || Edited;

        public void Initialize(string region, float clearanceMeters)
        {
            regionId = region;
            clearance = clearanceMeters;
            RecordPlacement();
        }

        /// <summary>Stores the current transform as the generated one.</summary>
        public void RecordPlacement()
        {
            generatedPosition = transform.position;
            generatedYaw = transform.eulerAngles.y;
            generatedScale = transform.lossyScale;
        }

        public void SetPinned(bool value) => pinned = value;
    }
}
