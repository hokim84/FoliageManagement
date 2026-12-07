using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PWTA.Game
{
    /// <summary>The see-through copy of a dragged stack that follows the pointer (it never blocks the drop under it).</summary>
    public sealed class DragGhost
    {
        private readonly RectTransform canvas, rect;
        private readonly Image icon;
        private readonly TextMeshProUGUI count;

        public DragGhost(UiKit kit, RectTransform canvasRect)
        {
            canvas = canvasRect;
            float size = kit.Style.SlotSize * 0.9f;
            Image back = kit.Image("Drag Ghost", canvasRect, new Color(0.1f, 0.1f, 0.11f, 0.55f), kit.Box);
            rect = back.rectTransform;
            UiKit.Place(rect, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * size);
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            var group = back.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.alpha = 0.9f;
            icon = kit.Image("Icon", rect, Color.white);
            icon.preserveAspect = true;
            UiKit.Fill(icon.rectTransform, size * 0.14f);
            count = kit.Text("Count", rect, 14, kit.Style.Text, TextAlignmentOptions.BottomRight, bold: true);
            UiKit.Fill(count.rectTransform, 5);
            back.gameObject.SetActive(false);
        }

        public void Show(ItemStack stack, Sprite sprite, Vector2 screen)
        {
            icon.sprite = sprite;
            count.text = stack.Count > 1 ? stack.Count.ToString() : "";
            rect.SetAsLastSibling();
            rect.gameObject.SetActive(true);
            MoveTo(screen);
        }

        public void MoveTo(Vector2 screen)
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screen, null, out Vector2 local))
                rect.anchoredPosition = local + canvas.rect.size * canvas.pivot;
        }

        public void Hide()
        {
            // Leaving Play can close the loot window after the UI is already gone.
            if (rect != null)
                rect.gameObject.SetActive(false);
        }
    }
}
