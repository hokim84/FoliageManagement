using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>Inspector of the Foliage Trees root: bake controls plus the numbers needed to see what the bake will do.</summary>
    [CustomEditor(typeof(MapFoliageTreeRoot))]
    public sealed class MapFoliageTreeRootEditor : Editor
    {
        // Which sections are open is kept for the editor session (SessionState), shared by every tree root inspector.
        private const string SectionKey = "PWTA.MapTool.TreeRootEditor.";

        private MapFoliageTerrainBake.Analysis analysis;
        private bool stale = true;
        private MapFoliageBakeReport dryRun;
        private string message;
        private MessageType messageType = MessageType.None;
        private readonly HashSet<int> importSelection = new HashSet<int>();
        private float importClearance = 0.8f;

        private void OnEnable()
        {
            Undo.undoRedoPerformed += MarkStale;
            EditorApplication.hierarchyChanged += MarkStale;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= MarkStale;
            EditorApplication.hierarchyChanged -= MarkStale;
        }

        // A foldout header whose open state lasts for the editor session.
        private static bool Section(string key, bool openByDefault, string label)
        {
            bool open = SessionState.GetBool(SectionKey + key, openByDefault);
            bool now = EditorGUILayout.BeginFoldoutHeaderGroup(open, label);
            if (now != open)
                SessionState.SetBool(SectionKey + key, now);
            return now;
        }

        private void MarkStale()
        {
            stale = true;
            Repaint();
        }

        public override void OnInspectorGUI()
        {
            var root = (MapFoliageTreeRoot)target;
            if (stale || analysis == null)
            {
                try { analysis = MapFoliageTerrainBake.Analyze(root); }
                catch (Exception exception) { analysis = new MapFoliageTerrainBake.Analysis(); analysis.warnings.Add(exception.Message); }
                stale = false;
            }

            if (!string.IsNullOrEmpty(message))
                EditorGUILayout.HelpBox(message, messageType);
            DrawStatus(root);
            DrawOptions(root);
            DrawButtons(root);
            DrawWarnings();
            DrawSource(root);
            DrawLayer();
            DrawTerrain(root);
            DrawReport(root);
            DrawDebug(root);
        }

        // ---------------------------------------------------------------------------------------------- sections

        private void DrawStatus(MapFoliageTreeRoot root)
        {
            var map = root.Map;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("Map", map != null ? map.MapId : "(root is not under a map)");
                EditorGUILayout.LabelField("Layer foliage", analysis.hasLayer
                    ? (analysis.layerTerrainBaked ? "Hidden: drawn as terrain trees" : "Drawn by the Foliage Layer renderer") : "No Foliage Layer");
                EditorGUILayout.LabelField("Terrain trees", analysis.hasTerrain
                    ? $"{analysis.terrainTrees:N0} total  =  {analysis.terrainBakedTrees:N0} baked by this tool  +  {analysis.TerrainOtherTrees:N0} painted/other" : "No terrain");
                EditorGUILayout.LabelField("Tree objects", $"{analysis.objectCount:N0} ({analysis.objectsEdited:N0} edited, {analysis.objectsPinned:N0} pinned, " +
                    $"{analysis.objectsInactive:N0} inactive, {analysis.objectsHiddenByBake:N0} hidden by bake)");
                if (Application.isPlaying)
                    EditorGUILayout.HelpBox("Stop Play mode to bake or edit foliage.", MessageType.Warning);
            }
        }

        private void DrawOptions(MapFoliageTreeRoot root)
        {
            serializedObject.Update();
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Bake options", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(MapFoliageTreeRoot.includeLayerFoliage)));
            EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(MapFoliageTreeRoot.includePrefabTrees)));
            using (new EditorGUI.DisabledScope(!root.includePrefabTrees))
                EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(MapFoliageTreeRoot.hideSourcesAfterBake)));
            EditorGUILayout.PropertyField(serializedObject.FindProperty(nameof(MapFoliageTreeRoot.bendFactor)));
            if (serializedObject.ApplyModifiedProperties())
                dryRun = null;
            if (root.includePrefabTrees)
                EditorGUILayout.HelpBox("Baked trees can only be edited with the terrain tree brush. Unbake brings the tree objects back.", MessageType.Info);
        }

        private void DrawButtons(MapFoliageTreeRoot root)
        {
            EditorGUILayout.Space(4);
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Dry run", GUILayout.Height(24)))
                        Run("Dry run finished.", () => dryRun = MapFoliageTerrainBake.Bake(root, true));
                    GUI.backgroundColor = new Color(0.55f, 0.85f, 0.55f);
                    if (GUILayout.Button("Bake to Terrain", GUILayout.Height(24)))
                        Run(null, () =>
                        {
                            var report = MapFoliageTerrainBake.Bake(root);
                            dryRun = null;
                            message = $"Baked {report.bakedLayerInstances:N0} layer instances and {report.bakedObjects:N0} tree objects " +
                                $"({report.totalTerrainTrees:N0} terrain trees, {report.milliseconds:0} ms). Save the map to keep them.";
                            messageType = MessageType.Info;
                        });
                    GUI.backgroundColor = Color.white;
                    if (GUILayout.Button("Unbake", GUILayout.Height(24)))
                        Run(null, () =>
                        {
                            var report = MapFoliageTerrainBake.Unbake(root);
                            dryRun = null;
                            message = $"Removed {report.removedPrevious:N0} baked terrain trees and restored the sources.";
                            messageType = MessageType.Info;
                        });
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Regenerate tree regions"))
                        Run(null, () =>
                        {
                            int count = MapFoliageTerrainBake.RegenerateObjectRegions(root);
                            message = $"Regenerated the prefab-object regions ({count:N0} objects). Edited and pinned objects were kept.";
                            messageType = MessageType.Info;
                        });
                    if (GUILayout.Button("Refresh numbers"))
                        Run(null, () => { });
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                var map = root.Map;
                using (new EditorGUI.DisabledScope(map == null || map.Terrain == null))
                {
                    if (GUILayout.Button("Select terrain"))
                        Selection.activeGameObject = map.Terrain.gameObject;
                    if (GUILayout.Button("Select map root / layer"))
                        Selection.activeGameObject = map.gameObject;
                    if (GUILayout.Button("Ping Terrain Data") && map.Terrain.terrainData != null)
                        EditorGUIUtility.PingObject(map.Terrain.terrainData);
                }
            }
        }

        private void DrawWarnings()
        {
            foreach (string warning in analysis.warnings)
                EditorGUILayout.HelpBox(warning, MessageType.Warning);
        }

        private void DrawSource(MapFoliageTreeRoot root)
        {
            if (Section("Source", true, $"Tree objects ({analysis.objectCount:N0})"))
            {
                if (analysis.objectPrefabs.Count == 0)
                    EditorGUILayout.LabelField("None. Set a foliage region's Output to Prefab Objects and generate it, or import terrain trees below.", EditorStyles.wordWrappedMiniLabel);
                foreach (var entry in analysis.objectPrefabs)
                    Row(entry.name, entry.count.ToString("N0"), entry.hasLodGroup ? "LODGroup" : "no LOD", entry.terrainCompatible ? "terrain OK" : "NOT terrain");
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawLayer()
        {
            if (Section("Layer", true, $"Foliage Layer ({analysis.layerBaked + analysis.layerManual:N0} instances)"))
            {
                EditorGUILayout.LabelField("Manual instances", analysis.layerManual.ToString("N0"));
                foreach (var region in analysis.regions)
                    Row(region.label, region.output == MapFoliageOutput.Instanced ? $"{region.layerInstances:N0} instanced" : $"{region.objects:N0} objects",
                        region.prefabName, region.output.ToString());
                if (analysis.regions.Count == 0)
                    EditorGUILayout.LabelField("No foliage regions.", EditorStyles.miniLabel);
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawTerrain(MapFoliageTreeRoot root)
        {
            if (Section("Terrain", true, $"Terrain tree prototypes ({analysis.prototypes.Count})"))
            {
                if (analysis.prototypes.Count > 0)
                    Row("Prototype", "total", "baked / other", "usable");
                foreach (var proto in analysis.prototypes)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        bool importable = proto.Other > 0 && proto.prefab != null;
                        using (new EditorGUI.DisabledScope(!importable))
                        {
                            bool selected = importSelection.Contains(proto.index);
                            bool now = EditorGUILayout.Toggle(selected, GUILayout.Width(16));
                            if (now != selected)
                            {
                                if (now) importSelection.Add(proto.index); else importSelection.Remove(proto.index);
                            }
                        }
                        Row($"{proto.index}: {proto.name}", proto.total.ToString("N0"), $"{proto.baked:N0} / {proto.Other:N0}", proto.compatible ? "yes" : "no");
                    }
                }
                if (analysis.prototypes.Count > 0)
                {
                    importClearance = EditorGUILayout.FloatField(new GUIContent("Clearance for imported objects (m)", "Radius around each imported object where generated foliage is not planted."), Mathf.Max(0, importClearance));
                    using (new EditorGUI.DisabledScope(Application.isPlaying || importSelection.Count == 0))
                        if (GUILayout.Button($"Import checked prototypes as tree objects ({importSelection.Count})"))
                            Run(null, () =>
                            {
                                int count = MapFoliageTerrainBake.ImportTerrainTrees(root, importSelection, importClearance);
                                importSelection.Clear();
                                message = $"Imported {count:N0} terrain trees as prefab objects (painted/other trees only; baked trees stay). Ctrl+Z undoes it.";
                                messageType = MessageType.Info;
                            });
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawReport(MapFoliageTreeRoot root)
        {
            var report = dryRun ?? root.LastReport;
            if (Section("Report", true, dryRun != null ? "Dry run result" : "Last bake report"))
            {
                if (!report.HasRun)
                    EditorGUILayout.LabelField("No bake has run on this root yet.", EditorStyles.miniLabel);
                else
                {
                    EditorGUILayout.LabelField(report.kind, $"{report.time}  ({report.milliseconds:0} ms)");
                    EditorGUILayout.LabelField("Replaced previous bake", report.removedPrevious.ToString("N0"));
                    EditorGUILayout.LabelField("Baked layer instances", report.bakedLayerInstances.ToString("N0"));
                    EditorGUILayout.LabelField("Baked tree objects", report.bakedObjects.ToString("N0"));
                    EditorGUILayout.LabelField("Terrain trees after", report.totalTerrainTrees.ToString("N0"));
                    EditorGUILayout.LabelField("Outside the terrain (skipped)", report.outsideTerrain.ToString("N0"));
                    EditorGUILayout.LabelField($"Off the surface by more than {MapFoliageTerrainBake.SnapReportMeters:0.#} m",
                        $"{report.snappedOverTenCm:N0} (largest {report.maxSnapMeters:0.00} m)");
                    foreach (var note in report.skipped)
                        EditorGUILayout.HelpBox($"Skipped {note.count:N0} x {note.label}", MessageType.Warning);
                    foreach (string warning in report.warnings)
                        EditorGUILayout.HelpBox(warning, MessageType.Warning);
                }
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        private void DrawDebug(MapFoliageTreeRoot root)
        {
            if (Section("Debug", false, "Debug"))
            {
                var map = root.Map;
                var terrain = map != null ? map.Terrain : null;
                var data = terrain != null ? terrain.terrainData : null;
                EditorGUILayout.LabelField("Bake tag (lightmapColor.a)", MapFoliageTerrainBake.BakeTag.ToString());
                EditorGUILayout.LabelField("Root transform", root.transform.localPosition == Vector3.zero && root.transform.localScale == Vector3.one &&
                    root.transform.localRotation == Quaternion.identity ? "identity (good)" : "NOT identity: object scales and positions are measured in world space");
                if (data != null)
                {
                    EditorGUILayout.LabelField("Terrain size / origin", $"{data.size}  /  {terrain.GetPosition()}");
                    EditorGUILayout.LabelField("Terrain Data asset", AssetDatabase.GetAssetPath(data));
                    EditorGUILayout.LabelField("Terrain Data dirty", EditorUtility.IsDirty(data).ToString());
                    EditorGUILayout.LabelField("Tree distance / billboard / full LOD", $"{terrain.treeDistance:0} m / {terrain.treeBillboardDistance:0} m / {terrain.treeMaximumFullLODCount}");
                    EditorGUILayout.LabelField("Draw instanced", terrain.drawInstanced.ToString());
                }
                var layer = map != null ? map.GetComponent<MapFoliageLayer>() : null;
                if (layer != null)
                {
                    EditorGUILayout.LabelField("Layer revision / terrainBaked", $"{layer.Revision} / {layer.TerrainBaked}");
                    EditorGUILayout.LabelField("Layer regions / exclusion zones", $"{layer.regions.Count} / {layer.exclusionZonesXZ.Count}");
                }
                EditorGUILayout.LabelField("Objects hidden by last bake", root.HiddenByBake.Count.ToString());
                EditorGUILayout.LabelField("Max prefab objects per region", MapFoliageAuthoring.MaximumObjects.ToString("N0"));
            }
            EditorGUILayout.EndFoldoutHeaderGroup();
        }

        // ---------------------------------------------------------------------------------------------- helpers

        private static void Row(string a, string b, string c, string d)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(a, GUILayout.MinWidth(120), GUILayout.ExpandWidth(true));
                GUILayout.Label(b, GUILayout.Width(86));
                GUILayout.Label(c, GUILayout.Width(110));
                GUILayout.Label(d, GUILayout.Width(70));
            }
        }

        private void Run(string done, Action action)
        {
            message = null;
            try
            {
                action();
                if (done != null)
                {
                    message = done;
                    messageType = MessageType.Info;
                }
            }
            catch (Exception exception)
            {
                message = exception.Message;
                messageType = MessageType.Error;
                Debug.LogException(exception, target);
            }
            stale = true;
            Repaint();
        }
    }
}
