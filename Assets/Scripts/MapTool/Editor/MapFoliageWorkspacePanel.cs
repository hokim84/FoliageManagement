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
        private readonly List<MapFoliageRegion> regions = new List<MapFoliageRegion>();
        private MapTerrainRoot map;
        private MapFoliageLayer Layer => map != null ? map.GetComponent<MapFoliageLayer>() : null;

        public MapFoliageWorkspacePanel(Foldout root, Action<Action> run, Action<string, HelpBoxMessageType> message)
        {
            this.root = root;
            regionField = root.Q<DropdownField>("foliageRegion");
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
                int count = MapFoliageAuthoring.Preview(map, Layer, CurrentRegion()).Count;
                message($"{count} candidates after terrain and exclusion checks.", HelpBoxMessageType.Info);
            });
            root.Q<Button>("generateFoliage").clicked += () => run(() =>
            {
                int count = MapFoliageAuthoring.Generate(map, Layer, CurrentRegion());
                message($"Generated {count} instances in this region. Save the map to keep them.", HelpBoxMessageType.Info);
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
                GameObject prefab = CurrentRegion().prefab;
                MapFoliageAuthoring.ValidatePrefab(prefab);
                point.y = map.Terrain.SampleHeight(point) + map.Terrain.GetPosition().y;
                MapFoliageAuthoring.AddManual(map, new[] { new MapFoliageInstance { prefab = prefab, position = point, scale = 1 } });
                message("Planted one manual instance.", HelpBoxMessageType.Info);
            });
            root.Q<Button>("excludeFoliage").clicked += () => run(() =>
            {
                Vector3 point = ViewCenter();
                float width = root.Q<FloatField>("foliageEraseSize").value;
                MapFoliageAuthoring.Exclude(map, new Rect(point.x - width / 2, point.z - width / 2, width, width));
                message("Excluded this area from automatic foliage.", HelpBoxMessageType.Info);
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
