using UnityEngine;

namespace PWTA.MapTool
{
    [DisallowMultipleComponent]
    public sealed class MapPrefabPlacement : MonoBehaviour
    {
        [SerializeField, HideInInspector] private string id;
        [SerializeField, HideInInspector] private MapPrefabPalette palette;
        [SerializeField, HideInInspector] private string entryId;
        [SerializeField, HideInInspector] private MapPrefabSettings settings;
        [SerializeField] private bool locked;

        public string Id => id;
        public MapPrefabPalette Palette => palette;
        public string EntryId => entryId;
        public MapPrefabSettings Settings => settings;
        public bool Locked => locked;
        public Vector3 EntrancePosition => transform.TransformPoint(settings.entranceLocalPosition);
        public Vector3 EntranceForward => transform.TransformDirection(
            Quaternion.Euler(0, settings.entranceLocalYaw, 0) * Vector3.forward);

        public void Initialize(string placementId, MapPrefabPalette source, MapPrefabEntry entry)
        {
            id = placementId;
            palette = source;
            entryId = entry.Id;
            settings = entry.settings;
        }

        public void SetLocked(bool value) => locked = value;

        public Vector3[] FootprintCorners(float padding = 0)
        {
            return FootprintCorners(transform.localToWorldMatrix, settings.footprintXZ, padding);
        }

        public static Vector3[] FootprintCorners(Matrix4x4 matrix, Rect footprint, float padding = 0)
        {
            float xMin = footprint.xMin - padding;
            float xMax = footprint.xMax + padding;
            float zMin = footprint.yMin - padding;
            float zMax = footprint.yMax + padding;
            return new[]
            {
                matrix.MultiplyPoint3x4(new Vector3(xMin, 0, zMin)),
                matrix.MultiplyPoint3x4(new Vector3(xMax, 0, zMin)),
                matrix.MultiplyPoint3x4(new Vector3(xMax, 0, zMax)),
                matrix.MultiplyPoint3x4(new Vector3(xMin, 0, zMax))
            };
        }
    }
}
