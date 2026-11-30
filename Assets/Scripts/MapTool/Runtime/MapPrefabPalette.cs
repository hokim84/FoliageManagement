using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    [Serializable]
    public struct MapPrefabSettings
    {
        public Rect footprintXZ;
        [Range(0, 90)] public float maximumSlope;
        [Min(0)] public float minimumSpacing;
        public bool snapToTerrain;
        public bool blocksMovement;
        [Min(0)] public float foliageExclusion;
        public bool hasEntrance;
        public Vector3 entranceLocalPosition;
        public float entranceLocalYaw;

        public static MapPrefabSettings Default => new MapPrefabSettings
        {
            footprintXZ = new Rect(-1, -1, 2, 2),
            maximumSlope = 20,
            snapToTerrain = true,
            blocksMovement = true,
            foliageExclusion = 0.5f
        };
    }

    [Serializable]
    public sealed class MapPrefabEntry
    {
        [SerializeField, HideInInspector] private string id;
        public string label;
        public GameObject prefab;
        public string[] tags = Array.Empty<string>();
        public MapPrefabSettings settings = MapPrefabSettings.Default;

        public string Id => id;
        public string DisplayName => !string.IsNullOrWhiteSpace(label) ? label :
            prefab != null ? prefab.name : "Unassigned prefab";

        internal void AssignId() => id = Guid.NewGuid().ToString("N");
    }

    [CreateAssetMenu(menuName = "Planting Day/Map Prefab Palette", fileName = "Map Prefab Palette")]
    public sealed class MapPrefabPalette : ScriptableObject
    {
        [SerializeField] private List<MapPrefabEntry> entries = new List<MapPrefabEntry>();
        public IReadOnlyList<MapPrefabEntry> Entries => entries;

        public MapPrefabEntry GetEntry(string id) =>
            entries.Find(entry => entry != null && !string.IsNullOrEmpty(id) && entry.Id == id);

        public void Add(MapPrefabEntry entry)
        {
            if (entry == null)
                throw new ArgumentNullException(nameof(entry));
            if (entries.Contains(entry))
                throw new ArgumentException("That entry is already in the palette.", nameof(entry));
            entries.Add(entry);
            EnsureIds();
        }

        private void OnValidate() => EnsureIds();

        private void EnsureIds()
        {
            var ids = new HashSet<string>();
            foreach (MapPrefabEntry entry in entries)
            {
                if (entry == null)
                    continue;
                if (!string.IsNullOrEmpty(entry.Id) && ids.Add(entry.Id))
                    continue;
                entry.AssignId();
                ids.Add(entry.Id);
            }
        }
    }
}
