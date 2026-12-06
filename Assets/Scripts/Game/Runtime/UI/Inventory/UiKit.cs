using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace PWTA.Game
{
    /// <summary>
    /// Makes the inventory windows' parts in code: rounded boxes (9-sliced sprites drawn once), images, text and buttons
    /// in the <see cref="InventoryStyle"/>, and item icons (the item's own, else one drawn from its shape and colour). It
    /// owns the textures and sprites it made: <see cref="Dispose"/> destroys them.
    /// </summary>
    public sealed class UiKit : IDisposable
    {
        private const int BoxSize = 32, BoxRadius = 9, IconSize = 64;

        private readonly List<Object> made = new List<Object>();
        private readonly Dictionary<ItemDefinition, Sprite> icons = new Dictionary<ItemDefinition, Sprite>();
        private Sprite box, outline;

        public UiKit(InventoryStyle style)
        {
            Style = style;
        }

        public InventoryStyle Style { get; }
        /// <summary>A rounded box, 9-sliced.</summary>
        public Sprite Box => box != null ? box : box = RoundedSprite("UI Box", fill: true);
        /// <summary>A rounded box's 2-pixel edge, 9-sliced.</summary>
        public Sprite Outline => outline != null ? outline : outline = RoundedSprite("UI Outline", fill: false);

        /// <summary>A child of <paramref name="parent"/> with a RectTransform.</summary>
        public RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent != null ? parent.gameObject.layer : 5;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        /// <summary>A rounded box (or a plain image when <paramref name="sprite"/> is null) of <paramref name="color"/>.</summary>
        public Image Image(string name, Transform parent, Color color, Sprite sprite = null, bool raycast = false)
        {
            var image = Rect(name, parent).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = sprite != null && sprite.border != Vector4.zero ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        public TextMeshProUGUI Text(string name, Transform parent, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.MidlineLeft, bool bold = false)
        {
            var text = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            text.font = Style.Font;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            return text;
        }

        /// <summary>A rounded button with a label; it never keeps keyboard focus (WASD moves the player, not the selection).</summary>
        public Button Button(string name, Transform parent, string label, Color color, Action onClick, float fontSize = 15)
        {
            Image background = Image(name, parent, color, Box, raycast: true);
            var button = background.gameObject.AddComponent<Button>();
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.25f, 1.2f, 1.1f, 1);
            colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1);
            colors.selectedColor = Color.white;
            button.colors = colors;
            button.onClick.AddListener(() =>
            {
                UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
                onClick?.Invoke();
            });
            TextMeshProUGUI text = Text("Label", background.transform, fontSize, Style.Text, TextAlignmentOptions.Center, bold: true);
            Fill(text.rectTransform);
            text.text = label;
            return button;
        }

        /// <summary>An X of two thin bars, <paramref name="size"/> pixels across, in the middle of <paramref name="parent"/> (a close button's mark).</summary>
        public void Cross(Transform parent, float size, Color color)
        {
            foreach (float angle in new[] { 45f, -45f })
            {
                Image bar = Image("Bar", parent, color);
                Place(bar.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size * 1.3f, 2));
                bar.rectTransform.localRotation = Quaternion.Euler(0, 0, angle);
            }
        }

        /// <summary>Stretches <paramref name="rect"/> over its parent, inset by <paramref name="inset"/> pixels.</summary>
        public static void Fill(RectTransform rect, float inset = 0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(inset, inset);
            rect.offsetMax = new Vector2(-inset, -inset);
        }

        /// <summary>Anchors <paramref name="rect"/> at <paramref name="anchor"/> of its parent (pivot the same), placed <paramref name="offset"/> from it at <paramref name="size"/>.</summary>
        public static void Place(RectTransform rect, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
        }

        /// <summary>The icon of <paramref name="item"/>: its own sprite, else one drawn from its shape and colour (made once).</summary>
        public Sprite IconFor(ItemDefinition item)
        {
            if (item == null)
                return null;
            if (item.Icon != null)
                return item.Icon;
            if (icons.TryGetValue(item, out Sprite icon) && icon != null)
                return icon;
            icon = ItemIconPainter.Paint(item.Shape, item.Color, IconSize, made);
            icon.name = item.DisplayName + " Icon";
            icons[item] = icon;
            return icon;
        }

        private Sprite RoundedSprite(string name, bool fill)
        {
            var texture = new Texture2D(BoxSize, BoxSize, TextureFormat.RGBA32, false)
            {
                name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave,
            };
            var pixels = new Color32[BoxSize * BoxSize];
            float half = BoxSize * 0.5f;
            for (int y = 0; y < BoxSize; y++)
                for (int x = 0; x < BoxSize; x++)
                {
                    // Signed distance to the rounded rectangle's edge (negative inside).
                    float qx = Mathf.Abs(x + 0.5f - half) - (half - BoxRadius);
                    float qy = Mathf.Abs(y + 0.5f - half) - (half - BoxRadius);
                    float outside = new Vector2(Mathf.Max(qx, 0), Mathf.Max(qy, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0) - BoxRadius;
                    float alpha = Mathf.Clamp01(0.5f - outside);
                    if (!fill)
                        alpha *= Mathf.Clamp01(outside + 2.5f);
                    pixels[y * BoxSize + x] = new Color32(255, 255, 255, (byte)(alpha * 255));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            made.Add(texture);
            var border = new Vector4(BoxRadius + 1, BoxRadius + 1, BoxRadius + 1, BoxRadius + 1);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, BoxSize, BoxSize), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
            sprite.name = name;
            sprite.hideFlags = HideFlags.DontSave;
            made.Add(sprite);
            return sprite;
        }

        public void Dispose()
        {
            foreach (var thing in made)
                GameWorld.Remove(thing);
            made.Clear();
            icons.Clear();
            box = outline = null;
        }
    }
}
