using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Moves foliage between the map's three homes: the Foliage Layer (drawn by <see cref="MapFoliageRenderer"/>), prefab
    /// objects under the Foliage Trees root, and the terrain's own tree list. Everything the bake adds to the terrain is
    /// tagged (see <see cref="BakeTag"/>), so a bake can be repeated or undone without touching trees painted by hand.
    /// </summary>
    public static class MapFoliageTerrainBake
    {
        /// <summary>Alpha of <see cref="TreeInstance.lightmapColor"/> on trees this tool baked. Brush-painted trees use 255.</summary>
        public const byte BakeTag = 253;
        /// <summary>Terrain trees that had to move more than this to reach the heightmap count as snapped in the report.</summary>
        public const float SnapReportMeters = 0.1f;

        public sealed class PrefabCount
        {
            public GameObject prefab;
            public string name;
            public int count;
            public bool hasLodGroup;
            public bool terrainCompatible;
            public string reason;
        }

        public sealed class RegionInfo
        {
            public string label;
            public string prefabName;
            public MapFoliageOutput output;
            public int layerInstances;
            public int objects;
        }

        public sealed class PrototypeInfo
        {
            public int index;
            public GameObject prefab;
            public string name;
            public int total;
            public int baked;
            public bool compatible;
            public string reason;
            public int Other => total - baked;
        }

        public sealed class Analysis
        {
            public string mapName;
            public bool hasTerrain;
            public bool hasLayer;
            public bool layerTerrainBaked;
            public int objectCount, objectsEdited, objectsPinned, objectsInactive, objectsOutside, objectsHiddenByBake;
            public int layerManual, layerBaked, layerOutside;
            public int terrainTrees, terrainBakedTrees;
            public bool terrainDirty;
            public readonly List<PrefabCount> objectPrefabs = new List<PrefabCount>();
            public readonly List<RegionInfo> regions = new List<RegionInfo>();
            public readonly List<PrototypeInfo> prototypes = new List<PrototypeInfo>();
            public readonly List<string> warnings = new List<string>();
            public int TerrainOtherTrees => terrainTrees - terrainBakedTrees;
        }

        private struct Source
        {
            public GameObject prefab;
            public Vector3 position;
            public float yaw;
            public float scale;
            public GameObject sceneObject;
        }

        // ---------------------------------------------------------------------------------------------- analysis

        public static Analysis Analyze(MapFoliageTreeRoot root)
        {
            var result = new Analysis();
            var map = root != null ? root.Map : null;
            if (map == null)
            {
                result.warnings.Add("This root is not under a map root (MapTerrainRoot). Move it below the map.");
                return result;
            }
            result.mapName = map.MapId;
            var terrain = map.Terrain;
            var data = terrain != null ? terrain.terrainData : null;
            result.hasTerrain = data != null;
            var layer = map.GetComponent<MapFoliageLayer>();
            result.hasLayer = layer != null;
            result.layerTerrainBaked = layer != null && layer.TerrainBaked;

            var compatibility = new Dictionary<GameObject, string>();
            string Reason(GameObject prefab)
            {
                if (prefab == null)
                    return "Missing prefab.";
                if (!compatibility.TryGetValue(prefab, out string reason))
                    compatibility[prefab] = reason = TerrainTreeProblem(prefab);
                return reason;
            }

            Rect terrainRect = default;
            if (data != null)
            {
                Vector3 origin = terrain.GetPosition();
                terrainRect = new Rect(origin.x, origin.z, data.size.x, data.size.z);
            }

            // Prefab tree objects.
            var counts = new Dictionary<GameObject, PrefabCount>();
            foreach (var source in ObjectSources(root))
            {
                result.objectCount++;
                var marker = source.sceneObject.GetComponent<MapFoliageTreeObject>();
                if (marker != null && marker.Edited) result.objectsEdited++;
                if (marker != null && marker.Pinned) result.objectsPinned++;
                if (!source.sceneObject.activeSelf) result.objectsInactive++;
                if (data != null && !terrainRect.Contains(new Vector2(source.position.x, source.position.z))) result.objectsOutside++;
                if (!counts.TryGetValue(source.prefab, out var entry))
                {
                    string reason = Reason(source.prefab);
                    counts[source.prefab] = entry = new PrefabCount
                    {
                        prefab = source.prefab, name = source.prefab.name, terrainCompatible = reason == null, reason = reason,
                        hasLodGroup = source.prefab.GetComponent<LODGroup>() != null
                    };
                }
                entry.count++;
            }
            result.objectPrefabs.AddRange(counts.Values.OrderByDescending(entry => entry.count));
            result.objectsHiddenByBake = root.HiddenByBake.Count(go => go != null);

            // Layer foliage.
            if (layer != null)
            {
                result.layerManual = layer.Manual.Count;
                foreach (var region in layer.regions)
                {
                    if (region == null)
                        continue;
                    var batch = layer.Baked.FirstOrDefault(value => value.regionId == region.Id);
                    result.regions.Add(new RegionInfo
                    {
                        label = region.label, prefabName = region.prefab != null ? region.prefab.name : "(none)", output = region.output,
                        layerInstances = batch != null ? batch.instances.Count : 0,
                        objects = root.GetComponentsInChildren<MapFoliageTreeObject>(true).Count(tree => tree.RegionId == region.Id)
                    });
                }
                foreach (var instance in layer.AllInstances())
                {
                    result.layerBaked++;
                    if (data != null && !terrainRect.Contains(new Vector2(instance.position.x, instance.position.z)))
                        result.layerOutside++;
                }
                result.layerBaked -= result.layerManual;
            }

            // Terrain trees.
            if (data != null)
            {
                result.terrainTrees = data.treeInstanceCount;
                var protos = data.treePrototypes;
                var infos = new PrototypeInfo[protos.Length];
                for (int i = 0; i < protos.Length; i++)
                {
                    string reason = Reason(protos[i].prefab);
                    infos[i] = new PrototypeInfo
                    {
                        index = i, prefab = protos[i].prefab, name = protos[i].prefab != null ? protos[i].prefab.name : "(missing)",
                        compatible = reason == null, reason = reason
                    };
                }
                foreach (var tree in data.treeInstances)
                {
                    if (tree.prototypeIndex < 0 || tree.prototypeIndex >= infos.Length)
                        continue;
                    infos[tree.prototypeIndex].total++;
                    if (IsBaked(tree))
                    {
                        infos[tree.prototypeIndex].baked++;
                        result.terrainBakedTrees++;
                    }
                }
                result.prototypes.AddRange(infos);
                result.terrainDirty = EditorUtility.IsDirty(data);
            }

            // Warnings that explain odd results.
            if (!result.hasLayer)
                result.warnings.Add("The map has no Foliage Layer yet, so there is no grass to bake.");
            if (result.layerTerrainBaked && result.objectsHiddenByBake == 0 && root.includePrefabTrees && result.objectCount > 0)
                result.warnings.Add("Tree objects were not hidden by the last bake; they may be drawn twice.");
            if (result.terrainBakedTrees > 0 && !result.layerTerrainBaked && result.layerBaked + result.layerManual > 0)
                result.warnings.Add("Baked terrain trees exist while the Foliage Layer is still drawn: the grass is rendered twice. Bake again or Unbake.");
            if (result.layerTerrainBaked && root.LastReport.HasRun && layer != null && layer.InstanceSignature() != root.LastReport.layerSignature)
                result.warnings.Add("The Foliage Layer changed after it was baked. It is not drawn while baked, so bake to the terrain again to see the change.");
            if (result.objectsOutside > 0)
                result.warnings.Add($"{result.objectsOutside} tree objects are outside the terrain and cannot be baked.");
            if (result.layerOutside > 0)
                result.warnings.Add($"{result.layerOutside} layer instances are outside the terrain and cannot be baked.");
            if (result.objectCount > 2000)
                result.warnings.Add($"{result.objectCount} prefab objects is a lot for individual GameObjects. Consider baking the dense parts to the terrain.");
            if (result.terrainDirty)
                result.warnings.Add("Terrain data has unsaved changes. Save the map (map_save or Ctrl+S) to keep them.");
            foreach (var entry in result.objectPrefabs)
                if (!entry.terrainCompatible)
                    result.warnings.Add($"'{entry.name}' cannot be a terrain tree ({entry.reason}). It is skipped when baking.");
            return result;
        }

        public static bool IsBaked(TreeInstance tree) => tree.lightmapColor.a == BakeTag;

        /// <summary>Null when the prefab can be a terrain tree prototype; otherwise why not.</summary>
        public static string TerrainTreeProblem(GameObject prefab)
        {
            if (prefab == null)
                return "Missing prefab.";
            if (prefab.GetComponent<LODGroup>() != null)
                return null;
            if (prefab.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh != null && prefab.GetComponent<MeshRenderer>() != null)
                return null;
            return "No LODGroup and no mesh renderer on the prefab root.";
        }

        // ------------------------------------------------------------------------------------------------- bake

        /// <summary>Bakes the selected sources into the terrain trees. With <paramref name="dryRun"/> nothing changes.</summary>
        public static MapFoliageBakeReport Bake(MapFoliageTreeRoot root, bool dryRun = false)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var map = RequireMap(root, out var data, out var terrain, out var layer);
            if (!root.includeLayerFoliage && !root.includePrefabTrees)
                throw new ArgumentException("Enable at least one bake source: layer foliage or prefab trees.");

            var report = new MapFoliageBakeReport { kind = dryRun ? "Dry run" : "Bake", time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
            Vector3 origin = terrain.GetPosition();
            Vector3 size = data.size;

            var sources = new List<Source>();
            if (root.includeLayerFoliage && layer != null)
                foreach (var instance in layer.AllInstances())
                    sources.Add(new Source { prefab = instance.prefab, position = instance.position, yaw = instance.yaw, scale = instance.scale });
            int layerCount = sources.Count;
            int tilted = 0, nonUniform = 0;
            if (root.includePrefabTrees)
                foreach (var source in ObjectSources(root, out tilted, out nonUniform))
                    sources.Add(source);

            // Previous bake output is replaced, never duplicated.
            var kept = new List<TreeInstance>();
            foreach (var tree in data.treeInstances)
                if (IsBaked(tree))
                    report.removedPrevious++;
                else
                    kept.Add(tree);

            var protos = new List<TreePrototype>(data.treePrototypes);
            var problems = new Dictionary<GameObject, string>();
            var skipped = new Dictionary<string, int>();
            void Skip(string label) => skipped[label] = (skipped.TryGetValue(label, out int n) ? n : 0) + 1;
            int PrototypeIndex(GameObject prefab)
            {
                for (int i = 0; i < protos.Count; i++)
                    if (protos[i].prefab == prefab)
                        return i;
                if (dryRun)
                    return -1;
                protos.Add(new TreePrototype { prefab = prefab, bendFactor = root.bendFactor });
                return protos.Count - 1;
            }

            var created = new List<TreeInstance>(sources.Count);
            var bakedObjects = new List<GameObject>();
            float snapSum = 0;
            for (int i = 0; i < sources.Count; i++)
            {
                var source = sources[i];
                bool fromLayer = i < layerCount;
                if (source.prefab == null)
                {
                    Skip("Missing prefab");
                    continue;
                }
                if (!problems.TryGetValue(source.prefab, out string problem))
                    problems[source.prefab] = problem = TerrainTreeProblem(source.prefab);
                if (problem != null)
                {
                    Skip($"{source.prefab.name}: {problem}");
                    continue;
                }
                float u = (source.position.x - origin.x) / size.x, v = (source.position.z - origin.z) / size.z;
                if (!(u >= 0 && u <= 1 && v >= 0 && v <= 1) || !float.IsFinite(source.scale) || !(source.scale > 0))
                {
                    report.outsideTerrain++;
                    continue;
                }
                float groundY = origin.y + data.GetInterpolatedHeight(u, v);
                float snap = Mathf.Abs(source.position.y - groundY);
                if (snap > SnapReportMeters)
                {
                    report.snappedOverTenCm++;
                    report.maxSnapMeters = Mathf.Max(report.maxSnapMeters, snap);
                }
                snapSum += snap;
                int index = PrototypeIndex(source.prefab);
                created.Add(new TreeInstance
                {
                    prototypeIndex = index,
                    position = new Vector3(u, Mathf.Clamp01((groundY - origin.y) / size.y), v),
                    rotation = source.yaw * Mathf.Deg2Rad,
                    widthScale = source.scale,
                    heightScale = source.scale,
                    color = new Color32(255, 255, 255, 255),
                    lightmapColor = new Color32(255, 255, 255, BakeTag)
                });
                if (fromLayer)
                    report.bakedLayerInstances++;
                else
                {
                    report.bakedObjects++;
                    bakedObjects.Add(source.sceneObject);
                }
            }

            foreach (var pair in skipped.OrderByDescending(pair => pair.Value))
                report.skipped.Add(new MapFoliageBakeNote { label = pair.Key, count = pair.Value });
            if (tilted > 0)
                report.warnings.Add($"{tilted} tree objects are tilted; terrain trees only keep the yaw rotation.");
            if (nonUniform > 0)
                report.warnings.Add($"{nonUniform} tree objects have a non-uniform scale; the X scale is used.");
            if (report.snappedOverTenCm > 0)
                report.warnings.Add($"{report.snappedOverTenCm} instances were more than {SnapReportMeters:0.#} m off the terrain surface (largest {report.maxSnapMeters:0.00} m) and were put on the surface.");
            report.totalTerrainTrees = kept.Count + created.Count;

            if (dryRun)
            {
                report.milliseconds = (float)clock.Elapsed.TotalMilliseconds;
                return report;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Bake foliage to terrain");
            var undoTargets = new List<UnityEngine.Object> { data, root };
            if (layer != null)
                undoTargets.Add(layer);
            Undo.RegisterCompleteObjectUndo(undoTargets.ToArray(), "Bake foliage to terrain");

            RestoreHiddenObjects(root);
            for (int i = 0; i < created.Count; i++)
                if (created[i].prototypeIndex < 0)
                    throw new InvalidOperationException("Internal error: a baked tree has no prototype.");
            data.treePrototypes = protos.ToArray();
            kept.AddRange(created);
            data.SetTreeInstances(kept.ToArray(), false);

            if (layer != null)
            {
                layer.SetTerrainBaked(root.includeLayerFoliage);
                report.layerSignature = layer.InstanceSignature();
            }
            if (root.includePrefabTrees && root.hideSourcesAfterBake)
            {
                foreach (var go in bakedObjects)
                {
                    Undo.RecordObject(go, "Hide baked tree object");
                    go.SetActive(false);
                }
                root.SetHiddenByBake(bakedObjects);
            }

            report.milliseconds = (float)clock.Elapsed.TotalMilliseconds;
            root.SetReport(report);
            Undo.CollapseUndoOperations(undoGroup);
            Changed(map, data, layer, root);
            return report;
        }

        /// <summary>Removes the trees a bake added and brings the layer foliage and tree objects back.</summary>
        public static MapFoliageBakeReport Unbake(MapFoliageTreeRoot root)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var map = RequireMap(root, out var data, out _, out var layer);
            var report = new MapFoliageBakeReport { kind = "Unbake", time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") };
            var kept = new List<TreeInstance>();
            foreach (var tree in data.treeInstances)
                if (IsBaked(tree))
                    report.removedPrevious++;
                else
                    kept.Add(tree);

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Unbake foliage from terrain");
            var undoTargets = new List<UnityEngine.Object> { data, root };
            if (layer != null)
                undoTargets.Add(layer);
            Undo.RegisterCompleteObjectUndo(undoTargets.ToArray(), "Unbake foliage from terrain");
            data.SetTreeInstances(kept.ToArray(), false);
            if (layer != null)
                layer.SetTerrainBaked(false);
            RestoreHiddenObjects(root);
            report.totalTerrainTrees = kept.Count;
            report.milliseconds = (float)clock.Elapsed.TotalMilliseconds;
            root.SetReport(report);
            Undo.CollapseUndoOperations(undoGroup);
            Changed(map, data, layer, root);
            return report;
        }

        // ---------------------------------------------------------------------------------------- import / regenerate

        /// <summary>
        /// Turns terrain trees of the given prototypes into prefab objects under the root, at the same position,
        /// yaw and scale, and removes them from the terrain. Trees this tool baked are left alone (their sources still exist).
        /// </summary>
        public static int ImportTerrainTrees(MapFoliageTreeRoot root, IEnumerable<int> prototypeIndices, float clearance = 0.8f)
        {
            var map = RequireMap(root, out var data, out var terrain, out _);
            var wanted = new HashSet<int>(prototypeIndices ?? Array.Empty<int>());
            if (wanted.Count == 0)
                throw new ArgumentException("Select at least one tree prototype to import.");
            var protos = data.treePrototypes;
            foreach (int index in wanted)
                if (index < 0 || index >= protos.Length || protos[index].prefab == null)
                    throw new ArgumentException($"Tree prototype {index} does not exist or has no prefab.");
            Vector3 origin = terrain.GetPosition();
            Vector3 size = data.size;

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Import terrain trees as objects");
            Undo.RegisterCompleteObjectUndo(data, "Import terrain trees as objects");
            var kept = new List<TreeInstance>();
            int imported = 0;
            foreach (var tree in data.treeInstances)
            {
                if (!wanted.Contains(tree.prototypeIndex) || IsBaked(tree))
                {
                    kept.Add(tree);
                    continue;
                }
                var prefab = protos[tree.prototypeIndex].prefab;
                float groundY = origin.y + data.GetInterpolatedHeight(tree.position.x, tree.position.z);
                var position = new Vector3(origin.x + tree.position.x * size.x, groundY, origin.z + tree.position.z * size.z);
                MapFoliageAuthoring.SpawnObject(root, prefab, position, tree.rotation * Mathf.Rad2Deg, tree.widthScale, "", clearance);
                imported++;
            }
            data.SetTreeInstances(kept.ToArray(), false);
            Undo.CollapseUndoOperations(undoGroup);
            Changed(map, data, null, root);
            return imported;
        }

        /// <summary>Generates every foliage region whose output is prefab objects; returns the number of objects created.</summary>
        public static int RegenerateObjectRegions(MapFoliageTreeRoot root)
        {
            var map = RequireMap(root, out _, out _, out var layer);
            if (layer == null)
                return 0;
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            int total = 0;
            foreach (var region in layer.regions.ToArray())
                if (region != null && region.output == MapFoliageOutput.PrefabObjects)
                    total += MapFoliageAuthoring.Generate(map, layer, region);
            Undo.SetCurrentGroupName("Regenerate tree regions");
            Undo.CollapseUndoOperations(undoGroup);
            return total;
        }

        // -------------------------------------------------------------------------------------------------- helpers

        private static MapTerrainRoot RequireMap(MapFoliageTreeRoot root, out TerrainData data, out Terrain terrain, out MapFoliageLayer layer)
        {
            if (Application.isPlaying)
                throw new InvalidOperationException("Stop Play mode before editing a map.");
            var map = root != null ? root.Map : null;
            if (map == null)
                throw new InvalidOperationException("The Foliage Trees root must be a child of the map root.");
            data = MapWorkspace.GetData(map);
            terrain = map.Terrain;
            layer = map.GetComponent<MapFoliageLayer>();
            return map;
        }

        private static List<Source> ObjectSources(MapFoliageTreeRoot root) => ObjectSources(root, out _, out _);

        /// <summary>Every outermost prefab instance below the root, as a position/yaw/scale a terrain tree can take.</summary>
        private static List<Source> ObjectSources(MapFoliageTreeRoot root, out int tilted, out int nonUniform)
        {
            tilted = nonUniform = 0;
            var list = new List<Source>();
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
            {
                var go = child.gameObject;
                if (go == root.gameObject || !PrefabUtility.IsOutermostPrefabInstanceRoot(go))
                    continue;
                var prefab = PrefabUtility.GetCorrespondingObjectFromSource(go);
                if (prefab == null)
                    continue;
                Vector3 ratio = MapFoliagePrefabs.InstanceScale(prefab, child.lossyScale);
                float ratioX = ratio.x, ratioY = ratio.y, ratioZ = ratio.z;
                if (Mathf.Abs(ratioY - ratioX) > 0.001f * Mathf.Abs(ratioX) || Mathf.Abs(ratioZ - ratioX) > 0.001f * Mathf.Abs(ratioX))
                    nonUniform++;
                Vector3 up = child.up;
                if (up.y < 0.9999f)
                    tilted++;
                list.Add(new Source { prefab = prefab, position = child.position, yaw = child.eulerAngles.y, scale = ratioX, sceneObject = go });
            }
            return list;
        }

        private static void RestoreHiddenObjects(MapFoliageTreeRoot root)
        {
            foreach (var go in root.HiddenByBake)
            {
                if (go == null)
                    continue;
                Undo.RecordObject(go, "Show tree object");
                go.SetActive(true);
            }
            root.SetHiddenByBake(Array.Empty<GameObject>());
        }

        private static void Changed(MapTerrainRoot map, TerrainData data, MapFoliageLayer layer, MapFoliageTreeRoot root)
        {
            EditorUtility.SetDirty(data);
            if (layer != null)
                EditorUtility.SetDirty(layer);
            EditorUtility.SetDirty(root);
            EditorSceneManager.MarkSceneDirty(map.gameObject.scene);
            SceneView.RepaintAll();
        }
    }
}
