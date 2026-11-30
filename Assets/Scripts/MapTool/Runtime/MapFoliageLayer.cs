using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    [Serializable]
    public sealed class MapFoliageRegion
    {
        public string label = "Region";
        public Rect normalizedBounds = new Rect(0, 0, 1, 1);
        public TerrainLayer surface;
        public GameObject prefab;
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
    }

    [Serializable]
    public struct MapFoliageInstance
    {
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
        private int revision;
        public int Revision => revision;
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

        public void InvalidateRenderData() => revision++;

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
