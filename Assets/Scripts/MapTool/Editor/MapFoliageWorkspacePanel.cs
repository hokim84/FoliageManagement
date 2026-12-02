using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace PWTA.MapTool
{
    internal sealed class MapFoliageWorkspacePanel : IDisposable
    {
        private readonly Foldout root;
        private readonly DropdownField regionField;
        private readonly EnumField outputField;
        private readonly List<MapFoliageRegion> regions = new List<MapFoliageRegion>();
        private MapTerrainRoot map;
        private MapFoliageLayer Layer => map != null ? map.GetComponent<MapFoliageLayer>() : null;

        public MapFoliageWorkspacePanel(Foldout root, Action<Action> run, Action<string, HelpBoxMessageType> message)
        {
            this.root = root;
            regionField = root.Q<DropdownField>("foliageRegion");
            outputField = root.Q<EnumField>("foliageOutput");
            outputField.Init(MapFoliageOutput.Instanced);
            regionField.RegisterValueChangedCallback(_ => ShowOutput());
            outputField.RegisterValueChangedCallback(e => run(() =>
            {
                var region = CurrentRegion();
                var value = (MapFoliageOutput)e.newValue;
                if (region.output == value)
                    return;
                Undo.RecordObject(Layer, "Set foliage region output");
                region.output = value;
                EditorUtility.SetDirty(Layer);
                message(value == MapFoliageOutput.PrefabObjects
                    ? "Generate the region again to turn its instances into prefab objects under the Foliage Trees root."
                    : "Generate the region again to turn its objects back into layer instances.", HelpBoxMessageType.Info);
            }));
            root.Q<Button>("selectFoliageRules").clicked += () => run(() =>
            {
                var layer = MapFoliageAuthoring.GetOrCreate(map);
                if (layer.regions.Count == 0)
                    MapFoliageAuthoring.AddRegion(map, new MapFoliageRegion { label = "New foliage region" });
                Selection.activeGameObject = layer.gameObject;
                Refresh();
                message("Edit regions, prefab and Terrain Layer in the Map Foliage Layer inspector.", HelpBoxMessageType.Info);
            });
            root.Q<Button>("sampleFoliageRules").clicked += () => run(() =>
            {
                int count = MapFoliageSample.AddRegions(map);
                Refresh();
                message($"Sample foliage regions generated ({count} instances).", HelpBoxMessageType.Info);
            });
            root.Q<Button>("previewFoliage").clicked += () => run(() =>
            {
                var region = CurrentRegion();
                int count = MapFoliageAuthoring.Preview(map, Layer, region).Count;
                bool objects = region.output == MapFoliageOutput.PrefabObjects;
                message($"{count} candidates after terrain and exclusion checks." +
                    (objects ? $" Prefab objects are limited to {MapFoliageAuthoring.MaximumObjects:N0} per region." : ""),
                    objects && count > MapFoliageAuthoring.MaximumObjects ? HelpBoxMessageType.Warning : HelpBoxMessageType.Info);
            });
            root.Q<Button>("generateFoliage").clicked += () => run(() =>
            {
                var region = CurrentRegion();
                int count = MapFoliageAuthoring.Generate(map, Layer, region);
                bool objects = region.output == MapFoliageOutput.PrefabObjects;
                string text = $"Generated {count} {(objects ? "prefab objects" : "layer instances")} in this region. Save the map to keep them.";
                string problem = objects ? MapFoliageAuthoring.TerrainTreeProblem(region.prefab) : null;
                if (problem != null)
                    text += $" These objects cannot be baked into terrain trees: {problem}";
                if (!objects && Layer.TerrainBaked)
                    text += " The layer is baked into terrain trees and not drawn: bake to terrain again to see the change.";
                message(text, problem != null || !objects && Layer.TerrainBaked ? HelpBoxMessageType.Warning : HelpBoxMessageType.Info);
            });
            root.Q<Button>("plantFoliage").clicked += () => run(() =>
            {
                Vector3 point = ViewCenter();
                TerrainData data = MapWorkspace.GetData(map);
                Vector3 offset = point - map.Terrain.GetPosition();
                if (offset.x < 0 || offset.z < 0 || offset.x >= data.size.x || offset.z >= data.size.z ||
                    data.IsHole((int)(offset.x / data.size.x * data.holesResolution),
                        (int)(offset.z / data.size.z * data.holesResolution)))
                    throw new ArgumentException("Place the Scene view pivot on the terrain.");
                var region = CurrentRegion();
                MapFoliageAuthoring.ValidatePrefab(region.prefab);
                point.y = map.Terrain.SampleHeight(point) + map.Terrain.GetPosition().y;
                if (region.output == MapFoliageOutput.PrefabObjects)
                {
                    // A hand-planted object: no region, so regenerating the region leaves it alone.
                    var planted = MapFoliageAuthoring.SpawnObject(MapFoliageAuthoring.GetOrCreateTreeRoot(map), region.prefab, point, 0, 1, "", region.objectClearance);
                    Selection.activeGameObject = planted.gameObject;
                    message("Planted one prefab object under the Foliage Trees root.", HelpBoxMessageType.Info);
                    return;
                }
                MapFoliageAuthoring.AddManual(map, new[] { new MapFoliageInstance { prefab = region.prefab, position = point, scale = 1 } });
                message(Layer.TerrainBaked ? "Planted one manual layer instance. The layer is baked into terrain trees: bake again to see it."
                    : "Planted one manual layer instance.", Layer.TerrainBaked ? HelpBoxMessageType.Warning : HelpBoxMessageType.Info);
            });
            root.Q<Button>("excludeFoliage").clicked += () => run(() =>
            {
                Vector3 point = ViewCenter();
                float width = root.Q<FloatField>("foliageEraseSize").value;
                MapFoliageAuthoring.Exclude(map, new Rect(point.x - width / 2, point.z - width / 2, width, width));
                message("Excluded this area from automatic foliage.", HelpBoxMessageType.Info);
            });
            root.Q<Button>("bakeTerrainTrees").clicked += () => run(() =>
            {
                var report = MapFoliageTerrainBake.Bake(MapFoliageAuthoring.GetOrCreateTreeRoot(map));
                message($"Baked {report.bakedLayerInstances} layer instances and {report.bakedObjects} tree objects into terrain trees " +
                    $"({report.totalTerrainTrees} in total). Options and the full report: Foliage Trees root.",
                    report.warnings.Count > 0 || report.skipped.Count > 0 ? HelpBoxMessageType.Warning : HelpBoxMessageType.Info);
            });
            root.Q<Button>("unbakeTerrainTrees").clicked += () => run(() =>
            {
                var treeRoot = MapFoliageAuthoring.FindTreeRoot(map) ??
                    throw new InvalidOperationException("Nothing is baked: this map has no Foliage Trees root.");
                var report = MapFoliageTerrainBake.Unbake(treeRoot);
                message($"Removed {report.removedPrevious} baked terrain trees; the layer and tree objects are drawn again.", HelpBoxMessageType.Info);
            });
            root.Q<Button>("selectTreeRoot").clicked += () => run(() =>
            {
                Selection.activeGameObject = MapFoliageAuthoring.GetOrCreateTreeRoot(map).gameObject;
                message("Tree objects, terrain bake options, analysis and the last report are in the Foliage Trees inspector.", HelpBoxMessageType.Info);
            });
            root.RegisterValueChangedCallback(_ => Refresh());
            Undo.postprocessModifications += AfterInspectorChange;
        }

        public void Bind(MapTerrainRoot activeMap)
        {
            map = activeMap;
            Layer?.InvalidateRenderData();
            Refresh();
        }

        private void Refresh()
        {
            string selected = regionField.index >= 0 && regionField.index < regions.Count ? regions[regionField.index].Id : null;
            regions.Clear();
            if (Layer != null)
                regions.AddRange(Layer.regions.FindAll(region => region != null));
            var choices = new List<string>(regions.Count);
            for (int i = 0; i < regions.Count; i++)
                choices.Add($"{regions[i].label} ({i + 1})");
            regionField.choices = choices;
            regionField.index = regions.Count == 0 ? -1 : Mathf.Max(0, regions.FindIndex(region => region.Id == selected));
            regionField.SetEnabled(regions.Count > 0);
            foreach (string name in new[] { "previewFoliage", "generateFoliage", "plantFoliage" })
                root.Q<Button>(name).SetEnabled(regions.Count > 0);
            ShowOutput();
        }

        private void ShowOutput()
        {
            bool any = regionField.index >= 0 && regionField.index < regions.Count;
            outputField.SetEnabled(any);
            outputField.SetValueWithoutNotify(any ? regions[regionField.index].output : MapFoliageOutput.Instanced);
        }

        private UndoPropertyModification[] AfterInspectorChange(UndoPropertyModification[] modifications)
        {
            if (Array.Exists(modifications, change => change.currentValue?.target != null && change.currentValue.target == Layer))
                root.schedule.Execute(Refresh);
            return modifications;
        }

        private MapFoliageRegion CurrentRegion() => regionField.index >= 0 && regionField.index < regions.Count
            ? regions[regionField.index] : throw new InvalidOperationException("Select a foliage region.");

        private static Vector3 ViewCenter() => SceneView.lastActiveSceneView != null
            ? SceneView.lastActiveSceneView.pivot : throw new InvalidOperationException("Open a Scene view.");

        public void Dispose() => Undo.postprocessModifications -= AfterInspectorChange;
    }
}
