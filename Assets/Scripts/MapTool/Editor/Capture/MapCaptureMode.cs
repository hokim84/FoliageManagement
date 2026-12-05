using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>What one capture is asked for: the map, the image size, the view (perspective mode) and the navigation profile.</summary>
    internal sealed class CaptureRequest
    {
        public CaptureRequest(MapTerrainRoot map, TerrainData data, int width, int height, MapCapture.ViewSettings view,
            string navigationProfile)
        {
            Map = map;
            Data = data;
            Width = width;
            Height = height;
            View = view;
            NavigationProfile = navigationProfile;
        }

        public MapTerrainRoot Map { get; }
        public TerrainData Data { get; }
        public int Width { get; }
        public int Height { get; }
        public MapCapture.ViewSettings View { get; }
        public string NavigationProfile { get; }
        /// <summary>World position of the terrain's corner.</summary>
        public Vector3 Origin => Map.Terrain.GetPosition();
        /// <summary>Terrain size in meters.</summary>
        public Vector3 Size => Data.size;

        /// <summary>Hill shading of pixel (x, z), lit from the north-west (0..1).</summary>
        public float Shade(int x, int z) => CaptureShading.Shade(Data, x, z, Width, Height);
    }

    /// <summary>
    /// One kind of map image (<see cref="MapCapture.Modes"/>). A new kind is a new subclass added to
    /// <see cref="MapCapture"/>'s list. Top-down kinds get grid lines, placement outlines and the top-down orientation text.
    /// </summary>
    internal abstract class MapCaptureMode
    {
        /// <summary>The mode's name in commands (lower case).</summary>
        public abstract string Name { get; }

        /// <summary>True for images seen from straight above with north up.</summary>
        public virtual bool TopDown => true;

        /// <summary>Pixel size for a requested <paramref name="size"/>: the longer terrain side gets it, the other keeps the aspect.</summary>
        public virtual Vector2Int ImageSize(TerrainData data, int size)
        {
            Vector3 terrain = data.size;
            return terrain.x >= terrain.z
                ? new Vector2Int(size, Mathf.Max(1, Mathf.RoundToInt(size * terrain.z / terrain.x)))
                : new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(size * terrain.x / terrain.z)), size);
        }

        /// <summary>Draws the image and fills <paramref name="result"/>'s legend and metrics.</summary>
        public abstract Color32[] Draw(CaptureRequest request, MapCapture.Result result);

        /// <summary>Marks drawn on a top-down image before placements and grid lines (none by default).</summary>
        public virtual void Decorate(CaptureFrame frame, Color32[] pixels, MapTerrainRoot map) { }

        /// <summary>How to read the image.</summary>
        public virtual string Orientation(CaptureRequest request, float gridStep, bool overlay)
        {
            Vector3 origin = request.Origin, size = request.Size;
            return $"Top-down. North (+Z) is up, east (+X) is right. World X {origin.x:0}–{origin.x + size.x:0} m, " +
                   $"Z {origin.z:0}–{origin.z + size.z:0} m. Labelled grid lines every {gridStep:0.#} m." +
                   (overlay ? " White outlines are prefab footprints, yellow dots their entrances, cyan/magenta squares the route entrance/plaza." : "");
        }
    }
}
