using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>Edits <see cref="MapNavFootprint"/> components, also on prefab assets (used by the CLI).</summary>
    public static class MapNavFootprintAuthoring
    {
        /// <summary>
        /// Replaces the shapes with one fitted to the object's colliders (or coarsest mesh) above
        /// <see cref="MapNavFootprint.fitFromHeight"/>. With nothing that high the footprint becomes Passable.
        /// </summary>
        public static bool Fit(MapNavFootprint footprint)
        {
            var geometry = MapNavFootprintFit.Collect(footprint.gameObject);
            footprint.shapes ??= new List<MapNavFootprintShape>();
            footprint.shapes.Clear();
            // Shapes are in the root's local units; the heights the author gives are meters at instance scale 1.
            float scale = VerticalScale(footprint);
            if (MapNavFootprintFit.TryFit(geometry, footprint.fitFromHeight / scale, MapNavFootprintFit.DefaultTop / scale, out var shape))
            {
                footprint.mode = MapNavFootprintMode.Shapes;
                footprint.shapes.Add(shape);
                return true;
            }
            footprint.mode = MapNavFootprintMode.Passable;
            return false;
        }

        /// <summary>Meters per local unit vertically: the prefab root's own scale, which terrain trees and instances apply.</summary>
        public static float VerticalScale(MapNavFootprint footprint) => Mathf.Max(1e-4f, Mathf.Abs(footprint.transform.localScale.y));

        /// <summary>Ground area in square meters of a shape at instance scale 1.</summary>
        public static float AreaMeters(MapNavFootprint footprint, in MapNavFootprintShape shape)
        {
            Vector3 scale = footprint.transform.localScale;
            return MapNavFootprintFit.Area(shape) * Mathf.Abs(scale.x * scale.z);
        }

        /// <summary>Opens the prefab asset, lets <paramref name="edit"/> change its root's footprint (null removes it) and saves it.</summary>
        public static void EditPrefab(GameObject prefab, Func<MapNavFootprint, bool> edit)
        {
            string path = AssetDatabase.GetAssetPath(prefab);
            if (string.IsNullOrEmpty(path) || !path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException($"'{prefab.name}' is not a .prefab asset.");
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var footprint = root.GetComponent<MapNavFootprint>();
                bool keep = edit(footprint ??= root.AddComponent<MapNavFootprint>());
                if (!keep)
                    UnityEngine.Object.DestroyImmediate(footprint);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Parses "box:cx,cz,width,depth,yaw,height; circle:cx,cz,radius,height" (meters, degrees).</summary>
        public static List<MapNavFootprintShape> ParseShapes(string text)
        {
            var result = new List<MapNavFootprintShape>();
            foreach (var entry in (text ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = entry.Split(':');
                if (parts.Length != 2)
                    throw new ArgumentException($"'{entry}' is not box:cx,cz,width,depth,yaw,height or circle:cx,cz,radius,height.");
                var values = Array.ConvertAll(parts[1].Split(','), value => float.Parse(value.Trim(), System.Globalization.CultureInfo.InvariantCulture));
                string kind = parts[0].Trim().ToLowerInvariant();
                if (kind == "box" && values.Length == 6 && values[2] > 0 && values[3] > 0 && values[5] >= 0)
                    result.Add(MapNavFootprintShape.Box(new Vector2(values[0], values[1]), new Vector2(values[2], values[3]), values[4], values[5]));
                else if (kind == "circle" && values.Length == 4 && values[2] > 0 && values[3] >= 0)
                    result.Add(MapNavFootprintShape.Circle(new Vector2(values[0], values[1]), values[2], values[3]));
                else
                    throw new ArgumentException($"'{entry}' is not box:cx,cz,width,depth,yaw,height or circle:cx,cz,radius,height with positive sizes.");
            }
            if (result.Count == 0 || result.Count > MapNavFootprint.MaxShapes)
                throw new ArgumentException($"Give between 1 and {MapNavFootprint.MaxShapes} shapes.");
            return result;
        }
    }
}
