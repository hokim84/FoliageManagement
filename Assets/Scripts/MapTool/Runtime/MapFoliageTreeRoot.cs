using System;
using System.Collections.Generic;
using UnityEngine;

namespace PWTA.MapTool
{
    [Serializable]
    public sealed class MapFoliageBakeNote
    {
        public string label;
        public int count;
    }

    /// <summary>What the last terrain bake did; stored on the root so the inspector can show it after a reload.</summary>
    [Serializable]
    public sealed class MapFoliageBakeReport
    {
        public string kind = "";
        public string time = "";
        public float milliseconds;
        public int removedPrevious;
        public int bakedLayerInstances;
        public int bakedObjects;
        public int totalTerrainTrees;
        public int snappedOverTenCm;
        public float maxSnapMeters;
        public int outsideTerrain;
        [Tooltip("Fingerprint of the layer instances when they were baked; a different one means the layer changed since.")]
        public int layerSignature;
        public List<MapFoliageBakeNote> skipped = new List<MapFoliageBakeNote>();
        public List<string> warnings = new List<string>();
        public bool HasRun => !string.IsNullOrEmpty(time);
    }

    /// <summary>
    /// Root of the map's tree objects ("Foliage Trees" in the Hierarchy). Foliage regions whose output is
    /// <see cref="MapFoliageOutput.PrefabObjects"/> spawn their prefab instances under it, and its inspector bakes
    /// the layer foliage (and optionally the tree objects) into the terrain's tree list.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MapFoliageTreeRoot : MonoBehaviour
    {
        public const string RootName = "Foliage Trees";

        [Tooltip("Bake the instances of the map's Foliage Layer (grass and other ground cover).")]
        public bool includeLayerFoliage = true;
        [Tooltip("Also bake the prefab tree objects under this root. They stop being editable one by one.")]
        public bool includePrefabTrees;
        [Tooltip("Deactivate the baked tree objects so they are not drawn twice. Unbake turns them back on.")]
        public bool hideSourcesAfterBake = true;
        [Tooltip("Terrain tree Bend Factor for prototypes this tool adds. 0 keeps the BotD shader wind in charge.")]
        [Range(0, 1)] public float bendFactor;
        [SerializeField] private MapFoliageBakeReport lastReport = new MapFoliageBakeReport();
        [SerializeField] private List<GameObject> hiddenByBake = new List<GameObject>();

        public MapFoliageBakeReport LastReport => lastReport;
        /// <summary>Tree objects the last bake deactivated; Unbake reactivates exactly these.</summary>
        public IReadOnlyList<GameObject> HiddenByBake => hiddenByBake;
        public MapTerrainRoot Map => GetComponentInParent<MapTerrainRoot>();

        public void SetReport(MapFoliageBakeReport report) => lastReport = report ?? new MapFoliageBakeReport();
        public void SetHiddenByBake(IEnumerable<GameObject> objects) => hiddenByBake = new List<GameObject>(objects);
    }
}
