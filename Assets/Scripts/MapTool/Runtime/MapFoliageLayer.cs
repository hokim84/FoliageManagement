using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>How a foliage region stores what it generates.</summary>
    public enum MapFoliageOutput
    {
        /// <summary>Instances live in the layer and <see cref="MapFoliageRenderer"/> draws them. Best for grass and ground cover.</summary>
        Instanced,
        /// <summary>Each plant is a prefab instance under the map's Foliage Trees root, so it can be moved or removed one by one.</summary>
        PrefabObjects
    }

    [Serializable]
    public sealed class MapFoliageRegion
    {
        public string label = "Region";
        public Rect normalizedBounds = new Rect(0, 0, 1, 1);
        public TerrainLayer surface;
        public GameObject prefab;
        [Tooltip("Instanced keeps instances in the layer (cheap, not individually editable). PrefabObjects spawns prefab instances under the Foliage Trees root.")]
        public MapFoliageOutput output = MapFoliageOutput.Instanced;
        [Tooltip("Meters around each prefab object where other generated foliage is not planted. Used by PrefabObjects regions.")]
        [Min(0)] public float objectClearance = 0.8f;
        public int seed = 397;
        [Range(0, 1)] public float density = 0.65f;
        [Min(0.15f)] public float minimumSpacing = 0.65f;
        [Range(0, 90)] public float maximumSlope = 35;
        public Vector2 scaleRange = new Vector2(0.75f, 1.3f);
        [Tooltip("0 spreads instances evenly; 1 gathers them into clumps with clearings between.")]
        [Range(0, 1)] public float clustering = 0.5f;
        [Tooltip("Typical clump size in meters.")]
        [Min(1)] public float clusterScale = 14;
        [Tooltip("Meters over which density fades at region edges that are inside the terrain.")]
        [Min(0)] public float edgeFalloff = 3;
        [SerializeField, HideInInspector] private string id;
        public string Id => id;
        internal void AssignId() => id = Guid.NewGuid().ToString("N");

        /// <summary>Why the region's settings cannot generate anything, or null when they are valid.</summary>
        public string Problem()
        {
            Rect area = normalizedBounds;
            if (string.IsNullOrWhiteSpace(label))
                return "Give the foliage region a name.";
            if (!(area.xMin >= 0 && area.yMin >= 0 && area.xMax <= 1 && area.yMax <= 1 && area.width > 0 && area.height > 0))
                return "The region bounds must lie inside the map (normalized 0 to 1).";
            if (!(minimumSpacing >= 0.15f && float.IsFinite(minimumSpacing)) || !(density >= 0 && density <= 1) ||
                !(maximumSlope >= 0 && maximumSlope <= 90))
                return "Check the region's spacing (0.15 m or more), density (0 to 1) and slope (0 to 90°).";
            if (!(scaleRange.x > 0 && scaleRange.y >= scaleRange.x && float.IsFinite(scaleRange.y)))
                return "The scale range must be positive with the maximum at least the minimum.";
            if (!(clustering >= 0 && clustering <= 1) || !(clusterScale >= 1 && float.IsFinite(clusterScale)) ||
                !(edgeFalloff >= 0 && float.IsFinite(edgeFalloff)))
                return "Check the region's clustering (0 to 1), cluster scale (1 m or more) and edge falloff.";
            if (!(objectClearance >= 0 && float.IsFinite(objectClearance)))
                return "The object clearance must be zero or more meters.";
            return null;
        }
    }

    [Serializable]
    public struct MapFoliageInstance
    {
        /// <summary>True when position, yaw and scale are finite and the scale is positive.</summary>
        public bool IsValid => scale > 0 && float.IsFinite(scale) && float.IsFinite(yaw) &&
            float.IsFinite(position.x) && float.IsFinite(position.y) && float.IsFinite(position.z);

        public GameObject prefab;
        public Vector3 position;
        public float yaw;
        public float scale;

        public Matrix4x4 Matrix => Matrix4x4.TRS(position, Quaternion.Euler(0, yaw, 0), Vector3.one * scale);
    }

    [Serializable]
    public sealed class MapFoliageBake
    {
        public string regionId;
        public List<MapFoliageInstance> instances = new List<MapFoliageInstance>();
    }

    [DisallowMultipleComponent, RequireComponent(typeof(MapTerrainRoot))]
    public sealed class MapFoliageLayer : MonoBehaviour
    {
        public List<MapFoliageRegion> regions = new List<MapFoliageRegion>();
        public List<Rect> exclusionZonesXZ = new List<Rect>();
        [SerializeField, HideInInspector] private List<MapFoliageInstance> manual = new List<MapFoliageInstance>();
        [SerializeField, HideInInspector] private List<MapFoliageBake> baked = new List<MapFoliageBake>();
        [SerializeField, HideInInspector] private bool terrainBaked;
        private int revision;
        public int Revision => revision;
        /// <summary>True while this layer's foliage is drawn as terrain trees instead; the renderer skips the layer.</summary>
        public bool TerrainBaked => terrainBaked;
        public IReadOnlyList<MapFoliageInstance> Manual => manual;
        public IReadOnlyList<MapFoliageBake> Baked => baked;

        public void AddRegion(MapFoliageRegion region)
        {
            region.AssignId();
            regions.Add(region);
            revision++;
        }

        public void Replace(string id, List<MapFoliageInstance> instances)
        {
            var batch = baked.Find(value => value.regionId == id);
            if (batch == null)
            {
                batch = new MapFoliageBake { regionId = id };
                baked.Add(batch);
            }
            batch.instances = instances;
            revision++;
        }

        public void AddManual(IEnumerable<MapFoliageInstance> instances)
        {
            var saved = new HashSet<MapFoliageInstance>(manual);
            foreach (var instance in instances)
                if (saved.Add(instance))
                    manual.Add(instance);
            revision++;
        }

        public void Exclude(Rect worldBounds)
        {
            exclusionZonesXZ.Add(worldBounds);
            foreach (MapFoliageBake batch in baked)
                batch.instances.RemoveAll(instance => worldBounds.Contains(new Vector2(instance.position.x, instance.position.z)));
            revision++;
        }

        public bool HasRegion(string id) => regions.Exists(region => region != null && region.Id == id);

        /// <summary>Fingerprint of every drawn instance (prefab, position, yaw, scale); changes when the layer is edited.</summary>
        public int InstanceSignature()
        {
            unchecked
            {
                int hash = 17;
                foreach (var instance in AllInstances())
                    hash = hash * 31 + (instance.prefab != null ? instance.prefab.GetHashCode() : 0) ^ instance.position.GetHashCode() ^
                        instance.yaw.GetHashCode() * 7 ^ instance.scale.GetHashCode() * 13;
                return hash;
            }
        }

        /// <summary>
        /// Every instance the layer draws: manual ones, then each generated batch whose region still exists (optionally
        /// leaving out one region's batch).
        /// </summary>
        public IEnumerable<MapFoliageInstance> AllInstances(string exceptRegion = null)
        {
            foreach (var instance in manual)
                yield return instance;
            foreach (var batch in baked)
                if (batch.regionId != exceptRegion && HasRegion(batch.regionId))
                    foreach (var instance in batch.instances)
                        yield return instance;
        }

        public void InvalidateRenderData() => revision++;

        public void SetTerrainBaked(bool value)
        {
            terrainBaked = value;
            revision++;
        }

        private void OnValidate()
        {
            var used = new HashSet<string>();
            foreach (MapFoliageRegion region in regions)
            {
                if (region == null)
                    continue;
                if (string.IsNullOrEmpty(region.Id) || !used.Add(region.Id))
                {
                    region.AssignId();
                    used.Add(region.Id);
                }
            }
            InvalidateRenderData();
        }
    }
}
