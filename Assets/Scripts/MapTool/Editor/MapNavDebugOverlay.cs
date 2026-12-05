using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Overlays;
using UnityEngine;
using UnityEngine.UIElements;

namespace PWTA.MapTool
{
    /// <summary>
    /// Scene view panel with the navigation grid overlay's settings, a legend and status. Every Scene view has one (shown
    /// or not), and it owns the <see cref="MapNavDebugDrawer"/> that draws the grid into that view.
    /// </summary>
    [Overlay(typeof(SceneView), Id, "Navigation Grid")]
    public sealed class MapNavDebugOverlay : Overlay
    {
        public const string Id = "map-navigation-grid";

        private readonly MapNavDebugDrawer drawer = new MapNavDebugDrawer();
        private Toggle show, outlines, hover;
        private DropdownField profile;
        private EnumField mode;
        private Slider radius, opacity;
        private Label legend, status;

        /// <summary>The drawer of this Scene view.</summary>
        public MapNavDebugDrawer Drawer => drawer;

        public override void OnCreated()
        {
            base.OnCreated();
            SceneView.duringSceneGui += DrawInOwnView;
        }

        public override void OnWillBeDestroyed()
        {
            SceneView.duringSceneGui -= DrawInOwnView;
            drawer.Dispose();
            base.OnWillBeDestroyed();
        }

        private void DrawInOwnView(SceneView sceneView)
        {
            if (sceneView == containerWindow)
                drawer.Draw(sceneView);
        }

        public override VisualElement CreatePanelContent()
        {
            var root = new VisualElement { style = { width = 300, paddingLeft = 4, paddingRight = 4, paddingBottom = 4 } };
            show = new Toggle("Show grid") { value = MapNavDebugSettings.Enabled };
            show.RegisterValueChangedCallback(e => MapNavDebugSettings.Enabled = e.newValue);
            profile = new DropdownField("Profile");
            profile.RegisterValueChangedCallback(e => MapNavDebugSettings.Profile = e.newValue);
            mode = new EnumField("Mode", MapNavDebugSettings.Mode);
            mode.RegisterValueChangedCallback(e => MapNavDebugSettings.Mode = (MapNavDebugMode)e.newValue);
            radius = new Slider("Radius (0 = all)", 0, 128) { value = MapNavDebugSettings.Radius, showInputField = true };
            radius.RegisterValueChangedCallback(e => MapNavDebugSettings.Radius = Mathf.Round(e.newValue));
            opacity = new Slider("Opacity", 0.1f, 1.5f) { value = MapNavDebugSettings.Opacity };
            opacity.RegisterValueChangedCallback(e => MapNavDebugSettings.Opacity = e.newValue);
            outlines = new Toggle("Occupant outlines") { value = MapNavDebugSettings.ShowOccupants };
            outlines.RegisterValueChangedCallback(e => MapNavDebugSettings.ShowOccupants = e.newValue);
            hover = new Toggle("Cell info under mouse") { value = MapNavDebugSettings.ShowHover };
            hover.RegisterValueChangedCallback(e => MapNavDebugSettings.ShowHover = e.newValue);
            legend = new Label { style = { whiteSpace = WhiteSpace.Normal, fontSize = 10, marginTop = 4 } };
            status = new Label { style = { whiteSpace = WhiteSpace.Normal, fontSize = 10, color = new Color(0.75f, 0.75f, 0.75f), marginTop = 2 } };
            foreach (var element in new VisualElement[] { show, profile, mode, radius, opacity, outlines, hover, legend, status })
                root.Add(element);
            Refresh();
            root.schedule.Execute(Refresh).Every(1000);
            return root;
        }

        private void Refresh()
        {
            if (show == null)
                return;
            show.SetValueWithoutNotify(MapNavDebugSettings.Enabled);
            mode.SetValueWithoutNotify(MapNavDebugSettings.Mode);
            var names = new List<string>();
            if (MapNavDebugDrawer.TryGetTarget(out var navigation, out _, out var current))
                names.AddRange(navigation.ProfileNames());
            profile.choices = names;
            profile.SetValueWithoutNotify(current != null ? current.name : "(no grid)");
            profile.SetEnabled(names.Count > 0);
            legend.text = MapNavDebug.Legend(MapNavDebugSettings.Mode);
            status.text = MapNavDebugSettings.Enabled ? drawer.Status : "Hidden. Turn on Show grid.";
        }
    }
}
