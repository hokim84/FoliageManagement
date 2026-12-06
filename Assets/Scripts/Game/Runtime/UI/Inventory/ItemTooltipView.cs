using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PWTA.Game
{
    /// <summary>A small box by the pointer naming the item under it: name, description, how many (of how many a slot holds) and its value.</summary>
    public sealed class ItemTooltipView
    {
        private const float Width = 240, Offset = 18;

        private readonly RectTransform canvas, rect;
        private readonly TextMeshProUGUI title, body;
        private readonly string dim;
        private ItemStack shown;

        public ItemTooltipView(UiKit kit, RectTransform canvasRect)
        {
            canvas = canvasRect;
            InventoryStyle style = kit.Style;
            dim = ColorUtility.ToHtmlStringRGB(style.DimText);
            Image back = kit.Image("Tooltip", canvasRect, new Color(0.05f, 0.055f, 0.06f, 0.94f), kit.Box);
            rect = back.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0, 1);
            var layout = back.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 10, 10);
            layout.spacing = 4;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = back.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            rect.sizeDelta = new Vector2(Width, 0);
            title = kit.Text("Title", rect, 16, style.Accent, bold: true);
            body = kit.Text("Body", rect, 13, style.Text, TextAlignmentOptions.TopLeft);
            body.textWrappingMode = TextWrappingModes.Normal;
            body.overflowMode = TextOverflowModes.Overflow;
            var group = back.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            back.gameObject.SetActive(false);
        }

        /// <summary>Shows <paramref name="stack"/> by the screen point <paramref name="pointer"/>, kept on screen.</summary>
        public void Show(ItemStack stack, Vector2 pointer)
        {
            if (stack.IsEmpty)
            {
                Hide();
                return;
            }
            if (!rect.gameObject.activeSelf || shown.Item != stack.Item || shown.Count != stack.Count)
            {
                shown = stack;
                ItemDefinition item = stack.Item;
                title.text = item.DisplayName;
                string about = string.IsNullOrWhiteSpace(item.Description) ? "" : item.Description + "\n";
                body.text = $"{about}<color=#{dim}>수량</color> {stack.Count} / {item.MaxStack}    <color=#{dim}>가치</color> {item.Value * stack.Count}";
                rect.gameObject.SetActive(true);
                rect.SetAsLastSibling();
                LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
            }
            Place(pointer);
        }

        public void Hide()
        {
            if (rect.gameObject.activeSelf)
                rect.gameObject.SetActive(false);
            shown = ItemStack.Empty;
        }

        // Down and right of the pointer, flipped to the other side near the screen's edges.
        private void Place(Vector2 pointer)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, pointer, null, out Vector2 local))
                return;
            Vector2 size = canvas.rect.size;
            Vector2 point = local + size * canvas.pivot; // from the canvas's bottom left
            Vector2 box = rect.rect.size;
            float x = point.x + Offset + box.x > size.x ? point.x - Offset - box.x : point.x + Offset;
            float y = point.y - Offset - box.y < 0 ? point.y + Offset + box.y : point.y - Offset;
            rect.anchoredPosition = new Vector2(x, y);
        }
    }
}
