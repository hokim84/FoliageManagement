using UnityEngine;

namespace PWTA.MapTool
{
    /// <summary>
    /// Draws on a top-down capture: lines, outlines and dots in world coordinates, labelled grid lines, and prefab
    /// footprints with the route entrance and plaza.
    /// </summary>
    internal sealed class CaptureFrame
    {
        // 3×5 digit glyphs, rows top to bottom.
        private static readonly string[] Glyphs =
        {
            "111101101101111", "010110010010111", "111001111100111", "111001111001111", "101101111001001",
            "111100111001111", "111100111101111", "111001001001001", "111101111101111", "111101111001111"
        };
        private const string Minus = "000000111000000";

        private readonly Vector3 origin, size;
        private readonly int width, height;

        public CaptureFrame(MapTerrainRoot map, TerrainData data, int width, int height)
        {
            origin = map.Terrain.GetPosition();
            size = data.size;
            this.width = width;
            this.height = height;
        }

        /// <summary>Meters between labelled grid lines for a map <paramref name="extent"/> meters across.</summary>
        public static float GridStep(float extent) => CaptureShading.NiceStep(extent / 8);

        public Vector2 ToPixel(Vector3 world) => new Vector2(
            (world.x - origin.x) / size.x * width, (world.z - origin.z) / size.z * height);

        public Vector2 ToPixel(float worldX, float worldZ) => ToPixel(new Vector3(worldX, 0, worldZ));

        public void Line(Color32[] pixels, Vector3 a, Vector3 b, Color32 color, int thickness = 1) =>
            Line(pixels, ToPixel(a), ToPixel(b), color, thickness);

        public void Line(Color32[] pixels, Vector2 a, Vector2 b, Color32 color, int thickness = 1)
        {
            int steps = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y))) + 1;
            for (int s = 0; s <= steps; s++)
            {
                Vector2 p = Vector2.Lerp(a, b, s / (float)steps);
                Dot(pixels, Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y), thickness, color);
            }
        }

        public void Outline(Color32[] pixels, Rect worldXZ, Color32 color, int thickness = 1)
        {
            Vector2 a = ToPixel(worldXZ.xMin, worldXZ.yMin), b = ToPixel(worldXZ.xMax, worldXZ.yMin);
            Vector2 c = ToPixel(worldXZ.xMax, worldXZ.yMax), d = ToPixel(worldXZ.xMin, worldXZ.yMax);
            Line(pixels, a, b, color, thickness);
            Line(pixels, b, c, color, thickness);
            Line(pixels, c, d, color, thickness);
            Line(pixels, d, a, color, thickness);
        }

        public void Dot(Color32[] pixels, int x, int y, int radius, Color32 color)
        {
            int r = Mathf.Max(0, radius - 1);
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                    Set(pixels, x + dx, y + dy, color);
        }

        public void Set(Color32[] pixels, int x, int y, Color32 color)
        {
            if (x >= 0 && y >= 0 && x < width && y < height)
                pixels[y * width + x] = color;
        }

        /// <summary>Prefab footprints (white), their entrances (yellow), and the route entrance (cyan) and plaza (magenta).</summary>
        public void DrawPlacements(Color32[] pixels, MapTerrainRoot map)
        {
            int thickness = Mathf.Max(1, width / 512);
            foreach (var placement in map.GetComponentsInChildren<MapPrefabPlacement>())
            {
                Vector3[] corners = placement.FootprintCorners();
                for (int i = 0; i < corners.Length; i++)
                    Line(pixels, corners[i], corners[(i + 1) % corners.Length], new Color32(255, 255, 255, 255), thickness);
                if (placement.Settings.hasEntrance)
                {
                    Vector2 p = ToPixel(placement.EntrancePosition);
                    Dot(pixels, (int)p.x, (int)p.y, thickness + 2, new Color32(255, 215, 40, 255));
                }
            }
            if (map.TryGetComponent<MapNavigation>(out var navigation))
            {
                Vector2 entrance = ToPixel(navigation.entranceXZ.x, navigation.entranceXZ.y);
                Vector2 plaza = ToPixel(navigation.plazaXZ.x, navigation.plazaXZ.y);
                Dot(pixels, (int)entrance.x, (int)entrance.y, thickness + 3, new Color32(40, 230, 255, 255));
                Dot(pixels, (int)plaza.x, (int)plaza.y, thickness + 3, new Color32(255, 60, 200, 255));
            }
        }

        /// <summary>Faint grid lines every <paramref name="step"/> meters, labelled with their world X and Z.</summary>
        public void DrawGrid(Color32[] pixels, float step)
        {
            int scale = Mathf.Max(1, width / 384);
            var line = new Color32(255, 255, 255, 70);
            float originX = origin.x, originZ = origin.z;
            float maxX = originX + size.x, maxZ = originZ + size.z;

            for (float x = Mathf.Ceil(originX / step) * step; x <= maxX + 0.01f; x += step)
            {
                int px = Mathf.Clamp(Mathf.RoundToInt(ToPixel(x, 0).x), 0, width - 1);
                for (int y = 0; y < height; y++)
                    Blend(pixels, px, y, line);
                DrawNumber(pixels, Mathf.RoundToInt(x), px + 2 * scale, 2 * scale, scale);
            }
            for (float z = Mathf.Ceil(originZ / step) * step; z <= maxZ + 0.01f; z += step)
            {
                int py = Mathf.Clamp(Mathf.RoundToInt(ToPixel(0, z).y), 0, height - 1);
                for (int x = 0; x < width; x++)
                    Blend(pixels, x, py, line);
                if (z > originZ + 0.01f)
                    DrawNumber(pixels, Mathf.RoundToInt(z), 2 * scale, py + 2 * scale, scale);
            }
        }

        private void Blend(Color32[] pixels, int x, int y, Color32 color)
        {
            if (x < 0 || y < 0 || x >= width || y >= height)
                return;
            int i = y * width + x;
            pixels[i] = Color32.Lerp(pixels[i], new Color32(color.r, color.g, color.b, 255), color.a / 255f);
        }

        private void DrawNumber(Color32[] pixels, int value, int x, int y, int scale)
        {
            string text = value.ToString();
            var outline = new Color32(0, 0, 0, 255);
            var fill = new Color32(255, 255, 255, 255);
            for (int pass = 0; pass < 2; pass++)
            {
                int cursor = x;
                foreach (char character in text)
                {
                    string glyph = character == '-' ? Minus : Glyphs[character - '0'];
                    for (int row = 0; row < 5; row++)
                        for (int column = 0; column < 3; column++)
                        {
                            if (glyph[row * 3 + column] != '1')
                                continue;
                            int gx = cursor + column * scale, gy = y + (4 - row) * scale;
                            for (int sy = 0; sy < scale; sy++)
                                for (int sx = 0; sx < scale; sx++)
                                {
                                    if (pass == 0)
                                    {
                                        for (int oy = -1; oy <= 1; oy++)
                                            for (int ox = -1; ox <= 1; ox++)
                                                Set(pixels, gx + sx + ox, gy + sy + oy, outline);
                                    }
                                    else
                                        Set(pixels, gx + sx, gy + sy, fill);
                                }
                        }
                    cursor += 4 * scale;
                }
            }
        }
    }
}
