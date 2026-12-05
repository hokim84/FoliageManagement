using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Navigation grid overlay settings, kept in EditorPrefs (per user, shared by every Scene view). It holds no state of
    /// its own: each property reads or writes the preference, and a change repaints the Scene views. Panels that show a
    /// setting read it again when they refresh.
    /// </summary>
    public static class MapNavDebugSettings
    {
        private const string Prefix = "PWTA.MapTool.NavDebug.";

        public static bool Enabled { get => EditorPrefs.GetBool(Prefix + "Enabled", false); set => Set("Enabled", value); }
        public static MapNavDebugMode Mode { get => (MapNavDebugMode)EditorPrefs.GetInt(Prefix + "Mode", 0); set => Set("Mode", (int)value); }
        /// <summary>Profile name; empty means the map's first profile.</summary>
        public static string Profile { get => EditorPrefs.GetString(Prefix + "Profile", ""); set => Set("Profile", value ?? ""); }
        /// <summary>Meters around the Scene view pivot; 0 draws the whole map.</summary>
        public static float Radius { get => EditorPrefs.GetFloat(Prefix + "Radius", 40); set => Set("Radius", Mathf.Max(0, value)); }
        public static float Opacity { get => EditorPrefs.GetFloat(Prefix + "Opacity", 1); set => Set("Opacity", Mathf.Clamp(value, 0.1f, 1.5f)); }
        public static bool ShowOccupants { get => EditorPrefs.GetBool(Prefix + "ShowOccupants", true); set => Set("ShowOccupants", value); }
        public static bool ShowHover { get => EditorPrefs.GetBool(Prefix + "ShowHover", true); set => Set("ShowHover", value); }

        private static void Set(string key, bool value) { if (EditorPrefs.GetBool(Prefix + key) == value && EditorPrefs.HasKey(Prefix + key)) return; EditorPrefs.SetBool(Prefix + key, value); Notify(); }
        private static void Set(string key, int value) { if (EditorPrefs.GetInt(Prefix + key) == value && EditorPrefs.HasKey(Prefix + key)) return; EditorPrefs.SetInt(Prefix + key, value); Notify(); }
        private static void Set(string key, float value) { if (Mathf.Approximately(EditorPrefs.GetFloat(Prefix + key), value) && EditorPrefs.HasKey(Prefix + key)) return; EditorPrefs.SetFloat(Prefix + key, value); Notify(); }
        private static void Set(string key, string value) { if (EditorPrefs.GetString(Prefix + key) == value && EditorPrefs.HasKey(Prefix + key)) return; EditorPrefs.SetString(Prefix + key, value); Notify(); }

        private static void Notify() => SceneView.RepaintAll();

        [MenuItem("Map Tool/Navigation Grid Overlay", priority = 40)]
        private static void ToggleFromMenu()
        {
            Enabled = !Enabled;
            var sceneView = SceneView.lastActiveSceneView;
            if (Enabled && sceneView != null && sceneView.TryGetOverlay(MapNavDebugOverlay.Id, out var overlay))
                overlay.displayed = true;
        }

        [MenuItem("Map Tool/Navigation Grid Overlay", true)]
        private static bool ToggleFromMenuCheck()
        {
            Menu.SetChecked("Map Tool/Navigation Grid Overlay", Enabled);
            return true;
        }
    }
}
