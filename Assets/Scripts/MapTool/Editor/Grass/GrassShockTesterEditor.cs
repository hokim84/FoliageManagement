using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>The tester's settings and a button that starts a wave at its position, in edit mode or Play.</summary>
    [CustomEditor(typeof(GrassShockTester))]
    internal sealed class GrassShockTesterEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            EditorGUILayout.Space();
            if (GUILayout.Button("Trigger Shock Wave Here", GUILayout.Height(26)))
                foreach (Object target in targets)
                    ((GrassShockTester)target).Trigger();
            EditorGUILayout.HelpBox("Move this object to choose the impact point. The wave uses the shader's clock, so it plays in the Scene view too.", MessageType.None);
        }
    }
}
