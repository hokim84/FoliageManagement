using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A time scale control on the editor's main toolbar, next to Play: a slider and a menu of presets.
    /// <list type="bullet">
    /// <item>In Play it sets <see cref="Time.timeScale"/> at once.</item>
    /// <item>In Edit mode it only remembers the choice (for this editor session) and applies it when Play starts, so the
    /// project's Time setting is never written.</item>
    /// <item>Leaving Play puts back the scale the project had before Play.</item>
    /// </list>
    /// The choice lives in <see cref="SessionState"/>, not in a static field.
    /// </summary>
    [InitializeOnLoad]
    public static class TimeScaleToolbar
    {
        public const string Path = "Planting Day/Time Scale";
        public const float Max = 4f;

        private const string ChosenKey = "PWTA.Game.TimeScale.Chosen";
        private const string ProjectKey = "PWTA.Game.TimeScale.Project";
        private static readonly float[] Presets = { 0f, 0.05f, 0.1f, 0.25f, 0.5f, 1f, 2f, 4f };

        static TimeScaleToolbar() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        /// <summary>The scale picked on the toolbar (1 until one is picked).</summary>
        public static float Chosen => SessionState.GetFloat(ChosenKey, 1f);

        [MainToolbarElement(Path, defaultDockPosition = MainToolbarDockPosition.Middle)]
        public static IEnumerable<MainToolbarElement> Create()
        {
            yield return new MainToolbarSlider(new MainToolbarContent("Time", "Time.timeScale (0 ~ 4)"), Chosen, 0, Max, Choose);
            yield return new MainToolbarDropdown(new MainToolbarContent(Label(Chosen), "Time scale presets"), ShowPresets);
        }

        /// <summary>Picks a scale: applied now in Play, at the next Play otherwise.</summary>
        public static void Choose(float scale)
        {
            scale = Mathf.Clamp(scale, 0, Max);
            SessionState.SetFloat(ChosenKey, scale);
            if (EditorApplication.isPlaying)
                Time.timeScale = scale;
        }

        /// <summary>"×0.25", "×1", "×4".</summary>
        public static string Label(float scale) => "×" + scale.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        private static void ShowPresets(Rect rect)
        {
            var menu = new GenericMenu();
            float chosen = Chosen;
            foreach (float preset in Presets)
            {
                float value = preset;
                menu.AddItem(new GUIContent(Label(value)), Mathf.Approximately(chosen, value), () =>
                {
                    Choose(value);
                    MainToolbar.Refresh(Path);
                });
            }
            menu.DropDown(rect);
        }

        private static void OnPlayModeChanged(PlayModeStateChange change)
        {
            switch (change)
            {
                case PlayModeStateChange.ExitingEditMode:
                    SessionState.SetFloat(ProjectKey, Time.timeScale);
                    break;
                case PlayModeStateChange.EnteredPlayMode:
                    Time.timeScale = Chosen;
                    break;
                case PlayModeStateChange.ExitingPlayMode:
                    Time.timeScale = SessionState.GetFloat(ProjectKey, 1f);
                    break;
            }
            MainToolbar.Refresh(Path);
        }
    }
}
