using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace PWTA.MapTool
{
    [CustomEditor(typeof(MapNavFootprint)), CanEditMultipleObjects]
    internal sealed class MapNavFootprintEditor : Editor
    {
        private static readonly Color Fill = new Color(1f, 0.55f, 0.1f, 0.18f);
        private static readonly Color Line = new Color(1f, 0.55f, 0.1f, 0.95f);
        private static readonly Color Selected = new Color(1f, 0.9f, 0.2f, 1f);
        private readonly BoxBoundsHandle boxHandle = new BoxBoundsHandle();
        private readonly CapsuleBoundsHandle capsuleHandle = new CapsuleBoundsHandle { heightAxis = CapsuleBoundsHandle.HeightAxis.Y };
        private int selectedShape;
        private (float fitted, float bounds, float top, bool colliders, bool any)? comparison;

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var footprint = (MapNavFootprint)target;
            EditorGUILayout.PropertyField(serializedObject.FindProperty("mode"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("kind"));
            if (footprint.mode == MapNavFootprintMode.Shapes)
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("shapes"), true);
                EditorGUILayout.PropertyField(serializedObject.FindProperty("fitFromHeight"));
            }
            serializedObject.ApplyModifiedProperties();

            bool isRoot = footprint.transform.parent == null || PrefabUtility.IsAnyPrefabInstanceRoot(footprint.gameObject) ||
                PrefabStageRoot(footprint) == footprint.gameObject;
            if (!isRoot)
                EditorGUILayout.HelpBox("The navigation bake reads this component on the prefab root only.", MessageType.Warning);

            if (footprint.mode == MapNavFootprintMode.Shapes && !serializedObject.isEditingMultipleObjects)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Fit from mesh"))
                    {
                        Undo.RecordObject(footprint, "Fit navigation footprint");
                        if (!MapNavFootprintAuthoring.Fit(footprint))
                            Debug.Log($"{footprint.name}: nothing reaches above {footprint.fitFromHeight:0.##} m, so it is now Passable.", footprint);
                        EditorUtility.SetDirty(footprint);
                        comparison = null;
                    }
                    if (GUILayout.Button("Add box") && footprint.shapes.Count < MapNavFootprint.MaxShapes)
                    {
                        Undo.RecordObject(footprint, "Add footprint box");
                        footprint.shapes.Add(MapNavFootprintShape.Box(Vector2.zero, Vector2.one, 0, 1));
                        selectedShape = footprint.shapes.Count - 1;
                        EditorUtility.SetDirty(footprint);
                    }
                    if (GUILayout.Button("Add circle") && footprint.shapes.Count < MapNavFootprint.MaxShapes)
                    {
                        Undo.RecordObject(footprint, "Add footprint circle");
                        footprint.shapes.Add(MapNavFootprintShape.Circle(Vector2.zero, 0.5f, 1));
                        selectedShape = footprint.shapes.Count - 1;
                        EditorUtility.SetDirty(footprint);
                    }
                }
                if (footprint.shapes.Count > 1)
                    selectedShape = EditorGUILayout.IntSlider("Edit shape in Scene", selectedShape, 0, footprint.shapes.Count - 1);
                if (footprint.shapes.Count == 0)
                    EditorGUILayout.HelpBox("No shapes: the bake fits an outline itself, as without this component.", MessageType.Info);
            }

            if (!serializedObject.isEditingMultipleObjects)
                DrawComparison(footprint);
            EditorGUILayout.HelpBox("Bake navigation again to apply changes. Keep physics colliders consistent with this outline: " +
                "a mover controller should step at least as high as the profile's Max Step.", MessageType.None);
        }

        private void DrawComparison(MapNavFootprint footprint)
        {
            if (comparison == null)
            {
                var geometry = MapNavFootprintFit.Collect(footprint.gameObject);
                float vertical = MapNavFootprintAuthoring.VerticalScale(footprint);
                Vector3 scale = footprint.transform.localScale;
                float areaScale = Mathf.Abs(scale.x * scale.z);
                bool any = MapNavFootprintFit.TryFit(geometry, footprint.fitFromHeight / vertical, MapNavFootprintFit.DefaultTop / vertical, out var fitted);
                comparison = (any ? MapNavFootprintFit.Area(fitted) * areaScale : 0, MapNavFootprintFit.BoundsArea(geometry) * areaScale,
                    geometry.IsEmpty ? 0 : geometry.top * vertical, geometry.fromColliders, any);
            }
            var c = comparison.Value;
            float current = 0;
            foreach (var shape in footprint.shapes)
                current += MapNavFootprintAuthoring.AreaMeters(footprint, shape);
            EditorGUILayout.LabelField("Debug (meters at instance scale 1)", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField("Measured from", c.colliders ? "Colliders" : "Coarsest LOD mesh");
                EditorGUILayout.TextField(c.colliders ? "Collider top" : "Mesh top", $"{c.top:0.00} m above the pivot");
                EditorGUILayout.TextField("Shapes area", $"{current:0.00} m²");
                EditorGUILayout.TextField("Fitted area", c.any ? $"{c.fitted:0.00} m²" : $"nothing above {footprint.fitFromHeight:0.##} m (passable)");
                EditorGUILayout.TextField("Bounding box area", $"{c.bounds:0.00} m² (old outline)");
            }
            if (GUILayout.Button("Refresh measurements", EditorStyles.miniButton))
                comparison = null;
        }

        private static GameObject PrefabStageRoot(MapNavFootprint footprint)
        {
            var stage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();
            return stage != null ? stage.prefabContentsRoot : null;
        }

        private void OnSceneGUI()
        {
            var footprint = (MapNavFootprint)target;
            if (footprint.mode != MapNavFootprintMode.Shapes || footprint.shapes == null)
                return;
            var transform = footprint.transform;
            // The bake applies the root's position, yaw and scale; draw in the same space.
            Matrix4x4 root = Matrix4x4.TRS(transform.position, Quaternion.Euler(0, transform.eulerAngles.y, 0), transform.lossyScale);
            for (int i = 0; i < footprint.shapes.Count; i++)
            {
                var shape = footprint.shapes[i];
                Matrix4x4 matrix = root * Matrix4x4.TRS(new Vector3(shape.center.x, 0, shape.center.y),
                    Quaternion.Euler(0, shape.shape == MapNavShape.Box ? shape.yaw : 0, 0), Vector3.one);
                using (new Handles.DrawingScope(i == selectedShape ? Selected : Line, matrix))
                    DrawShape(shape);
                if (i != selectedShape)
                    continue;
                using (new Handles.DrawingScope(Selected, matrix))
                {
                    EditorGUI.BeginChangeCheck();
                    var edited = shape;
                    if (shape.shape == MapNavShape.Box)
                    {
                        boxHandle.center = new Vector3(0, shape.height * 0.5f, 0);
                        boxHandle.size = new Vector3(shape.size.x, shape.height, shape.size.y);
                        boxHandle.DrawHandle();
                        Vector3 offset = boxHandle.center - new Vector3(0, boxHandle.size.y * 0.5f, 0);
                        edited.size = new Vector2(boxHandle.size.x, boxHandle.size.z);
                        edited.height = Mathf.Max(0, boxHandle.center.y + boxHandle.size.y * 0.5f);
                        edited.center += Rotate(new Vector2(offset.x, offset.z), shape.yaw);
                        Quaternion turned = Handles.Disc(Quaternion.identity, Vector3.zero, Vector3.up,
                            Mathf.Max(shape.size.x, shape.size.y) * 0.6f + 0.2f, false, 5);
                        edited.yaw += turned.eulerAngles.y > 180 ? turned.eulerAngles.y - 360 : turned.eulerAngles.y;
                    }
                    else
                    {
                        float radius = shape.size.x * 0.5f;
                        capsuleHandle.center = new Vector3(0, shape.height * 0.5f, 0);
                        capsuleHandle.radius = radius;
                        capsuleHandle.height = Mathf.Max(shape.height, radius * 2);
                        capsuleHandle.DrawHandle();
                        edited.size = Vector2.one * capsuleHandle.radius * 2;
                        edited.height = Mathf.Max(0, capsuleHandle.center.y + capsuleHandle.height * 0.5f);
                    }
                    Vector3 moved = Handles.Slider2D(Vector3.zero, Vector3.up, Vector3.right, Vector3.forward,
                        HandleUtility.GetHandleSize(Vector3.zero) * 0.08f, Handles.CircleHandleCap, 0);
                    edited.center += Rotate(new Vector2(moved.x, moved.z), shape.shape == MapNavShape.Box ? shape.yaw : 0);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(footprint, "Edit navigation footprint");
                        edited.size = Vector2.Max(edited.size, Vector2.one * 0.02f);
                        footprint.shapes[i] = edited;
                        EditorUtility.SetDirty(footprint);
                    }
                }
            }
        }

        /// <summary>Local box offset turned by the box's yaw into the root's X/Z.</summary>
        private static Vector2 Rotate(Vector2 local, float yaw)
        {
            Vector3 turned = Quaternion.Euler(0, yaw, 0) * new Vector3(local.x, 0, local.y);
            return new Vector2(turned.x, turned.z);
        }

        private static void DrawShape(MapNavFootprintShape shape)
        {
            Color line = Handles.color;
            if (shape.shape == MapNavShape.Circle)
            {
                float radius = shape.size.x * 0.5f;
                Handles.color = Fill;
                Handles.DrawSolidDisc(Vector3.zero, Vector3.up, radius);
                Handles.color = line;
                Handles.DrawWireDisc(Vector3.zero, Vector3.up, radius);
                Handles.DrawWireDisc(Vector3.up * shape.height, Vector3.up, radius);
                for (int k = 0; k < 4; k++)
                {
                    Vector3 side = Quaternion.Euler(0, k * 90, 0) * Vector3.right * radius;
                    Handles.DrawLine(side, side + Vector3.up * shape.height);
                }
                return;
            }
            Vector3 half = new Vector3(shape.size.x * 0.5f, 0, shape.size.y * 0.5f);
            var corners = new[]
            {
                new Vector3(-half.x, 0, -half.z), new Vector3(half.x, 0, -half.z),
                new Vector3(half.x, 0, half.z), new Vector3(-half.x, 0, half.z)
            };
            Handles.DrawSolidRectangleWithOutline(corners, Fill, line);
            for (int k = 0; k < 4; k++)
            {
                Vector3 up = Vector3.up * shape.height;
                Handles.DrawLine(corners[k], corners[k] + up);
                Handles.DrawLine(corners[k] + up, corners[(k + 1) % 4] + up);
            }
        }
    }
}
