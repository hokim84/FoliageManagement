using System.Text;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// <see cref="MonsterSpawnPoint"/> in the editor: drag the rectangle's edges in the Scene view (the opposite edge stays
    /// put), see every point's area and what it brings as a gizmo, and place a new point on the ground from
    /// GameObject → Planting Day → Monster Spawn Point.
    /// </summary>
    [CustomEditor(typeof(MonsterSpawnPoint)), CanEditMultipleObjects]
    internal sealed class MonsterSpawnPointEditor : Editor
    {
        private static readonly Color Line = new Color(1f, 0.35f, 0.25f, 0.95f);
        private static readonly Color Fill = new Color(1f, 0.35f, 0.25f, 0.08f);
        private static readonly Color SelectedFill = new Color(1f, 0.35f, 0.25f, 0.22f);
        private static readonly Color Reach = new Color(1f, 0.8f, 0.3f, 0.8f);
        // The outline floats this high over the point, so it is not lost in grass.
        private const float Lift = 0.05f;
        private readonly BoxBoundsHandle handle = new BoxBoundsHandle { axes = PrimitiveBoundsHandle.Axes.X | PrimitiveBoundsHandle.Axes.Z };

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            if (serializedObject.isEditingMultipleObjects)
                return;
            var point = (MonsterSpawnPoint)target;
            if (SpawnKind.Pick(point.Kinds, 0) == null)
                EditorGUILayout.HelpBox("No kinds: the point brings the Game World's Monster Settings kinds.", MessageType.Info);
            if (point.ActivationRadius <= 0)
                EditorGUILayout.HelpBox("Activation Radius 0: the point brings monsters wherever the player is.", MessageType.None);
            if (point.InitialCount > point.MaxAlive)
                EditorGUILayout.HelpBox($"Only {point.MaxAlive} of the {point.InitialCount} initial monsters come: Max Alive caps them.",
                    MessageType.Warning);
            if (Application.isPlaying)
                EditorGUILayout.LabelField("Alive / brought", $"{point.AliveCount} / {point.TotalSpawned}");
        }

        private void OnSceneGUI()
        {
            var point = (MonsterSpawnPoint)target;
            Transform transform = point.transform;
            SpawnArea area = point.Area;
            using (new Handles.DrawingScope(Line, Matrix4x4.TRS(transform.position + Vector3.up * Lift, area.Rotation, Vector3.one)))
            {
                handle.center = Vector3.zero;
                handle.size = new Vector3(area.Size.x, 0, area.Size.y);
                EditorGUI.BeginChangeCheck();
                handle.DrawHandle();
                if (!EditorGUI.EndChangeCheck())
                    return;
                Undo.RecordObjects(new Object[] { point, transform }, "Resize spawn area");
                // The handle moves the dragged edge only; the centre follows it, so the object moves with the centre.
                transform.position += area.Rotation * new Vector3(handle.center.x, 0, handle.center.z);
                var data = new SerializedObject(point);
                data.FindProperty("size").vector2Value = new Vector2(Mathf.Max(0.5f, handle.size.x), Mathf.Max(0.5f, handle.size.z));
                data.ApplyModifiedProperties();
            }
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected | GizmoType.Pickable)]
        private static void DrawArea(MonsterSpawnPoint point, GizmoType type)
        {
            bool selected = (type & GizmoType.Selected) != 0;
            SpawnArea area = point.Area;
            Vector3 lift = Vector3.up * Lift;

            // A thin slab: it shows the area and lets a click in it select the point.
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
            Handles.DrawAAPolyLine(selected ? 4 : 2.5f, corners);
            // Forward: an arrow from the centre to the front edge.
            Vector3 front = area.Point(0.5f, 1) + lift, center = area.Center + lift;
            Handles.DrawAAPolyLine(2, center, front);
            Vector3 back = (center - front).normalized * Mathf.Min(0.6f, area.Size.y * 0.2f);
            Vector3 side = Vector3.Cross(Vector3.up, back);
            Handles.DrawAAPolyLine(2, front + back + side * 0.6f, front, front + back - side * 0.6f);

            if (selected && point.ActivationRadius > 0)
            {
                Handles.color = Reach;
                Handles.DrawWireDisc(area.Center + lift, Vector3.up, point.ActivationRadius);
            }
            Handles.Label(area.Center + Vector3.up * 1.2f, Describe(point), EditorStyles.whiteMiniLabel);
        }

        private static string Describe(MonsterSpawnPoint point)
        {
            var text = new StringBuilder(point.name).Append('\n');
            bool any = false;
            foreach (var kind in point.Kinds)
            {
                if (kind.Kind == null)
                    continue;
                text.Append(any ? ", " : "").Append(kind.Kind.name);
                any = true;
            }
            if (!any)
                text.Append("World kinds");
            text.Append($"\n{point.InitialCount} at start · every {point.Interval:0.#} s · max {point.MaxAlive}");
            if (point.TotalLimit > 0)
                text.Append($" · total {point.TotalLimit}");
            if (Application.isPlaying)
                text.Append($"\nalive {point.AliveCount} · brought {point.TotalSpawned}");
            return text.ToString();
        }

        /// <summary>A new spawn point on the ground under the Scene view's centre (in the selected object, when one is).</summary>
        [MenuItem("GameObject/Planting Day/Monster Spawn Point", false, 10)]
        private static void Create(MenuCommand command)
        {
            var point = new GameObject("Monster Spawn Point").AddComponent<MonsterSpawnPoint>();
            GameObject parent = command.context as GameObject;
            if (parent != null)
                GameObjectUtility.SetParentAndAlign(point.gameObject, parent);
            point.transform.position = GroundUnderView(parent != null ? parent.transform.position : Vector3.zero);
            Undo.RegisterCreatedObjectUndo(point.gameObject, "Create Monster Spawn Point");
            Selection.activeGameObject = point.gameObject;
        }

        private static Vector3 GroundUnderView(Vector3 fallback)
        {
            SceneView view = SceneView.lastActiveSceneView;
            if (view == null)
                return fallback;
            Vector3 pivot = view.pivot;
            return Physics.Raycast(pivot + Vector3.up * 500, Vector3.down, out RaycastHit hit, 2000, ~0, QueryTriggerInteraction.Ignore)
                ? hit.point
                : pivot;
        }
    }
}
