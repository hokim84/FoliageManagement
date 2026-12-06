using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// Draws a stand-in inventory icon for an item without one: its shape (ball, block, capsule or can) in its colour,
    /// lit from the top left with a dark rim. Real icons replace it by setting <see cref="ItemDefinition.Icon"/>.
    /// </summary>
    public static class ItemIconPainter
    {
        /// <summary>A <paramref name="size"/>-pixel icon; the texture and sprite are added to <paramref name="owned"/> (the caller destroys them).</summary>
        public static Sprite Paint(PrimitiveType shape, Color color, int size, List<Object> owned)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color[size * size];
            Vector2 light = new Vector2(-0.45f, 0.55f).normalized;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // -1..1 across the icon, y up.
                    var p = new Vector2((x + 0.5f) / size * 2 - 1, (y + 0.5f) / size * 2 - 1);
                    float inside = Inside(shape, p, out Vector2 normal);
                    if (inside <= 0)
                        continue;
                    float lit = 0.62f + 0.38f * Vector2.Dot(normal, light);
                    float rim = Mathf.Clamp01(inside * 14);
                    Color c = color * Mathf.Lerp(0.35f, 1f, rim) * lit;
                    // A soft highlight near the top left.
                    float shine = Mathf.Clamp01(1 - (p - new Vector2(-0.28f, 0.32f)).magnitude * 3.2f) * 0.45f;
                    c = Color.Lerp(c, Color.white, shine);
                    c.a = Mathf.Clamp01(inside * size * 0.5f);
                    pixels[y * size + x] = c;
                }
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            owned.Add(texture);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100);
            sprite.hideFlags = HideFlags.DontSave;
            owned.Add(sprite);
            return sprite;
        }

        // How far inside the shape p is (0 or less: outside), with a 2D "surface normal" for the shading.
        // The switch is on Unity's primitive mesh (the item's look data, as the ground items use it), not on a kind of item:
        // a new item never changes it. Real icons skip it altogether.
        private static float Inside(PrimitiveType shape, Vector2 p, out Vector2 normal)
        {
            switch (shape)
            {
                case PrimitiveType.Cube:
                {
                    const float half = 0.62f;
                    float edge = half - Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y));
                    normal = new Vector2(p.x, p.y) / half * 0.7f;
                    return edge;
                }
                case PrimitiveType.Capsule:
                case PrimitiveType.Cylinder:
                {
                    // An upright pill (the can's ends are flatter).
                    float radius = 0.36f, length = shape == PrimitiveType.Capsule ? 0.4f : 0.5f;
                    Vector2 axis = new Vector2(0, Mathf.Clamp(p.y, -length, length));
                    Vector2 d = p - axis;
                    if (shape == PrimitiveType.Cylinder)
                        d.y *= 2.2f;
                    normal = d / radius;
                    return radius - d.magnitude;
                }
                default:
                {
                    const float radius = 0.7f;
                    normal = p / radius;
                    return radius - p.magnitude;
                }
            }
        }
    }
}
