using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace PWTA.MapTool
{
    internal sealed class MapPrefabWorkspacePanel : IDisposable
    {
        private readonly Foldout root;
        private readonly Action<string, HelpBoxMessageType> message;
        private readonly ObjectField paletteField;
        private readonly TextField queryField;
        private readonly DropdownField entryField;
        private readonly Vector3Field positionField;
        private readonly FloatField yawField;
        private List<MapPrefabEntry> entries = new List<MapPrefabEntry>();
        private MapTerrainRoot map;
        private MapPrefabPlacement selection;
        private MapPlacementCheck? preview;

        public MapPrefabWorkspacePanel(Foldout root, Action<Action> run, Action<string, HelpBoxMessageType> message)
        {
            this.root = root;
            this.message = message;
            paletteField = root.Q<ObjectField>("prefabPalette");
            paletteField.objectType = typeof(MapPrefabPalette);
            paletteField.allowSceneObjects = false;
            queryField = root.Q<TextField>("prefabQuery");
            entryField = root.Q<DropdownField>("prefabEntry");
            positionField = root.Q<Vector3Field>("placementPosition");
            yawField = root.Q<FloatField>("placementYaw");

            paletteField.RegisterValueChangedCallback(change => run(() =>
            {
                MapPrefabAuthoring.SetPalette(map, (MapPrefabPalette)change.newValue);
                RefreshEntries();
            }));
            queryField.RegisterValueChangedCallback(_ => RefreshEntries());
            entryField.RegisterValueChangedCallback(_ => ClearPreview());
            positionField.RegisterValueChangedCallback(_ => ClearPreview());
            yawField.RegisterValueChangedCallback(_ => ClearPreview());
            root.RegisterValueChangedCallback(_ => ClearPreview());
            root.Q<Button>("samplePalette").clicked += () => run(() =>
            {
                MapPrefabAuthoring.SetPalette(map, MapPrefabSample.LoadOrCreate());
                Bind(map);
                message("Sample palette assigned. Save the map to keep the assignment.", HelpBoxMessageType.Info);
            });
            root.Q<Button>("useSceneCenter").clicked += () =>
            {
                if (SceneView.lastActiveSceneView != null)
                    positionField.value = SceneView.lastActiveSceneView.pivot;
            };
            root.Q<Button>("previewPrefab").clicked += () => run(() =>
            {
                var check = MapPrefabAuthoring.Preview(map, CurrentEntry.Id, positionField.value, yawField.value);
                preview = check;
                SceneView.RepaintAll();
                message(check.Message, check.CanPlace ? HelpBoxMessageType.Info : HelpBoxMessageType.Warning);
            });
            root.Q<Button>("placePrefab").clicked += () => run(() =>
            {
                var placement = MapPrefabAuthoring.Place(map, CurrentEntry.Id, positionField.value, yawField.value);
                Selection.activeGameObject = placement.gameObject;
                message($"Placed {placement.name}. Save the map to keep the placement.", HelpBoxMessageType.Info);
            });
            root.Q<Toggle>("placementLock").RegisterValueChangedCallback(change => run(() =>
            {
                MapPrefabAuthoring.SetLocked(map, selection, change.newValue);
                RefreshSelection(false);
            }));
            root.Q<Button>("movePrefab").clicked += () => run(() =>
            {
                MapPrefabAuthoring.Move(map, selection, positionField.value, yawField.value);
                RefreshSelection(true);
                message("Moved the selected placement.", HelpBoxMessageType.Info);
            });
            root.Q<Button>("removePrefab").clicked += () => run(() =>
            {
                MapPrefabAuthoring.Remove(map, selection);
                RefreshSelection(true);
                message("Removed the selected placement. Undo restores it.", HelpBoxMessageType.Info);
            });
            SceneView.duringSceneGui += DrawPreview;
            Selection.selectionChanged += OnSelectionChanged;
            EditorApplication.projectChanged += RefreshEntries;
        }

        private MapPrefabEntry CurrentEntry => entryField.index >= 0 && entryField.index < entries.Count
            ? entries[entryField.index] : throw new InvalidOperationException("Select a prefab from the search results.");

        public void Bind(MapTerrainRoot activeMap)
        {
            bool changed = map != activeMap;
            map = activeMap;
            paletteField.SetValueWithoutNotify(map != null ? map.PrefabPalette : null);
            if (changed && map != null && map.Terrain != null && map.Terrain.terrainData != null)
            {
                Vector3 size = map.Terrain.terrainData.size;
                positionField.value = map.Terrain.GetPosition() + new Vector3(size.x / 2, 0, size.z / 2);
            }
            RefreshEntries();
            RefreshSelection(changed);
        }

        private void RefreshEntries()
        {
            string selectedId = entryField.index >= 0 && entryField.index < entries.Count
                ? entries[entryField.index].Id : null;
            entries = MapPrefabAuthoring.Search(map != null ? map.PrefabPalette : null, queryField.value);
            var choices = new List<string>(entries.Count);
            foreach (MapPrefabEntry entry in entries)
            {
                string label = entry.DisplayName;
                if (entries.FindAll(candidate => candidate.DisplayName == label).Count > 1)
                    label += $" ({entry.Id[..Math.Min(8, entry.Id.Length)]})";
                choices.Add(label);
            }
            entryField.choices = choices;
            int index = entries.FindIndex(entry => entry.Id == selectedId);
            entryField.index = entries.Count > 0 ? Mathf.Max(0, index) : -1;
            bool hasMatches = entries.Count > 0;
            entryField.SetEnabled(hasMatches);
            root.Q<Button>("previewPrefab").SetEnabled(hasMatches);
            root.Q<Button>("placePrefab").SetEnabled(hasMatches);
            root.Q<Label>("prefabMatches").text = map != null && map.PrefabPalette == null
                ? "Assign a palette asset or load the sample palette." : $"{entries.Count} matching prefabs";
            ClearPreview();
        }

        private void OnSelectionChanged() => RefreshSelection(true);

        private void RefreshSelection(bool copyPosition)
        {
            GameObject active = Selection.activeGameObject;
            var placement = active != null ? active.GetComponentInParent<MapPrefabPlacement>() : null;
            selection = placement != null && map != null && placement.transform.IsChildOf(map.transform) ? placement : null;
            root.Q<VisualElement>("selectedPlacement").EnableInClassList("is-hidden", selection == null);
            if (selection == null)
                return;
            root.Q<Label>("placementSelection").text = $"Selected {selection.name}";
            root.Q<Toggle>("placementLock").SetValueWithoutNotify(selection.Locked);
            root.Q<Button>("movePrefab").SetEnabled(!selection.Locked);
            root.Q<Button>("removePrefab").SetEnabled(!selection.Locked);
            if (copyPosition)
            {
                positionField.value = selection.transform.position;
                yawField.value = selection.transform.eulerAngles.y;
            }
        }

        private void ClearPreview()
        {
            if (!preview.HasValue)
                return;
            preview = null;
            SceneView.RepaintAll();
        }

        private void DrawPreview(SceneView view)
        {
            if (Event.current.type != EventType.Repaint || !root.value || map == null ||
                !preview.HasValue || preview.Value.Footprint == null)
                return;
            var check = preview.Value;
            var outline = new Vector3[5];
            for (int i = 0; i < 5; i++)
            {
                Vector3 point = check.Footprint[i % 4];
                point.y = map.Terrain.SampleHeight(point) + map.Terrain.GetPosition().y + 0.08f;
                outline[i] = point;
            }
            using (new Handles.DrawingScope(check.CanPlace ? new Color(0.35f, 0.95f, 0.60f) : new Color(1, 0.35f, 0.28f)))
                Handles.DrawAAPolyLine(4, outline);
        }

        public void Dispose()
        {
            SceneView.duringSceneGui -= DrawPreview;
            Selection.selectionChanged -= OnSelectionChanged;
            EditorApplication.projectChanged -= RefreshEntries;
            ClearPreview();
        }
    }
}
