using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// <see cref="FarmZone"/> in the editor: drag the rectangle's edges in the Scene view to size the farmable area,
    /// inspect tile counts, and place a new zone via GameObject → Planting Day → Farm Zone.
    /// </summary>
    [CustomEditor(typeof(FarmZone)), CanEditMultipleObjects]
    internal sealed class FarmZoneEditor : Editor
    {
        private static readonly Color Line = new Color(0.28f, 0.92f, 0.42f, 0.95f);
        private static readonly Color Fill = new Color(0.25f, 0.85f, 0.38f, 0.10f);
        private static readonly Color SelectedFill = new Color(0.25f, 0.85f, 0.38f, 0.24f);
        private const float Lift = 0.06f;

        private readonly BoxBoundsHandle handle = new BoxBoundsHandle
        {
            axes = PrimitiveBoundsHandle.Axes.X | PrimitiveBoundsHandle.Axes.Z,
        };

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (serializedObject.isEditingMultipleObjects)
                return;
            var zone = (FarmZone)target;
            GameWorld world = GameWorld.Find();
            float tileSize = world != null ? world.FarmSettings.TileSize : 1.5f;
            int cols = Mathf.Max(1, Mathf.RoundToInt(zone.Size.x / tileSize));
            int rows = Mathf.Max(1, Mathf.RoundToInt(zone.Size.y / tileSize));
            EditorGUILayout.HelpBox(
                $"Approx. {cols} × {rows} farm tiles ({tileSize:0.##} m each). Drag the green Scene handles to resize.",
                MessageType.Info);
        }

        private void OnSceneGUI()
        {
            var zone = (FarmZone)target;
            Transform transform = zone.transform;
            SpawnArea area = zone.Area;
            using (new Handles.DrawingScope(Line, Matrix4x4.TRS(transform.position + Vector3.up * Lift, area.Rotation, Vector3.one)))
            {
                handle.center = Vector3.zero;
                handle.size = new Vector3(area.Size.x, 0f, area.Size.y);
                EditorGUI.BeginChangeCheck();
                handle.DrawHandle();
                if (!EditorGUI.EndChangeCheck())
                    return;
                Undo.RecordObjects(new Object[] { zone, transform }, "Resize farm zone");
                transform.position += area.Rotation * new Vector3(handle.center.x, 0f, handle.center.z);
                var data = new SerializedObject(zone);
                data.FindProperty("size").vector2Value = new Vector2(Mathf.Max(1f, handle.size.x), Mathf.Max(1f, handle.size.z));
                data.ApplyModifiedProperties();
            }
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected | GizmoType.Pickable)]
        private static void DrawZone(FarmZone zone, GizmoType type)
        {
            bool selected = (type & GizmoType.Selected) != 0;
            SpawnArea area = zone.Area;
            Vector3 lift = Vector3.up * Lift;

            Matrix4x4 previous = Gizmos.matrix;
            Gizmos.matrix = Matrix4x4.TRS(area.Center + lift, area.Rotation, Vector3.one);
            Gizmos.color = selected ? SelectedFill : Fill;
            Gizmos.DrawCube(Vector3.zero, new Vector3(area.Size.x, 0.02f, area.Size.y));
            Gizmos.matrix = previous;

            Handles.color = Line;
            var corners = new Vector3[5];
            for (int i = 0; i < 4; i++)
                corners[i] = area.Corner(i) + lift;
            corners[4] = corners[0];
            Handles.DrawAAPolyLine(selected ? 4f : 2.5f, corners);

            Handles.Label(area.Center + Vector3.up * 1.1f,
                $"{zone.name}\n{area.Size.x:0.#} × {area.Size.y:0.#} m", EditorStyles.whiteMiniLabel);
        }

        [MenuItem("GameObject/Planting Day/Farm Zone", false, 11)]
        private static void CreateFarmZone(MenuCommand command)
        {
            var go = new GameObject("Farm Zone");
            go.AddComponent<FarmZone>();

            Vector3 position = Vector3.zero;
            SceneView view = SceneView.lastActiveSceneView;
            if (view != null)
            {
                position = view.pivot;
                WorldGround ground = WorldGround.FromScene();
                position.y = ground.Height(position, position.y);
            }
            go.transform.position = position;
            GameObjectUtility.SetParentAndAlign(go, command.context as GameObject);
            Undo.RegisterCreatedObjectUndo(go, "Create Farm Zone");
            Selection.activeGameObject = go;
        }
    }
}
