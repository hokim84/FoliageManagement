using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PWTA.Game
{
    /// <summary>
    /// One inventory window: a rounded panel with a header (title and how many slots are used) over a grid of
    /// <see cref="ItemSlotView"/>s showing the <see cref="Inventory"/> it is bound to, and an optional footer row for
    /// buttons. It redraws when its inventory changes and fades in and out (<see cref="SetShown"/>). Dropping an item on
    /// it outside a slot puts the item wherever it fits.
    /// </summary>
    public sealed class InventoryPanelView : MonoBehaviour, IDropHandler
    {
        private UiKit kit;
        private ISlotListener listener;
        private CanvasGroup group;
        private RectTransform grid;
        private TextMeshProUGUI titleText;
        private ItemSlotView[] slots = new ItemSlotView[0];
        private int columns;
        private float footerHeight;
        private string title = "";
        private bool shown;

        public Inventory Inventory { get; private set; }
        public RectTransform Rect => (RectTransform)transform;
        /// <summary>The header's right end (for a close button).</summary>
        public RectTransform HeaderRight { get; private set; }
        /// <summary>The row under the grid (empty unless the window was made with a footer).</summary>
        public RectTransform Footer { get; private set; }
        public bool Shown => shown;
        /// <summary>Said when an item does not fit in this window.</summary>
        public string FullMessage { get; internal set; } = "자리가 없습니다.";
        /// <summary>True while any of it is on screen (it may be fading out).</summary>
        public bool Visible => group != null && group.alpha > 0.01f;
        public int SlotCount => slots.Length;
        public ItemSlotView Slot(int index) => slots[index];

        /// <summary>A window under <paramref name="parent"/>, <paramref name="columns"/> slots wide, with a footer row when <paramref name="footer"/> is above 0.</summary>
        internal static InventoryPanelView Create(UiKit kit, Transform parent, string name, int columns, ISlotListener listener, float footer = 0)
        {
            InventoryStyle style = kit.Style;
            Image background = kit.Image(name, parent, style.Panel, kit.Box, raycast: true);
            var panel = background.gameObject.AddComponent<InventoryPanelView>();
            panel.kit = kit;
            panel.listener = listener;
            panel.columns = Mathf.Max(1, columns);
            panel.footerHeight = footer;
            panel.group = background.gameObject.AddComponent<CanvasGroup>();
            panel.group.alpha = 0;
            panel.group.blocksRaycasts = false;

            Image header = kit.Image("Header", background.transform, style.Header, kit.Box);
            RectTransform headerRect = header.rectTransform;
            headerRect.anchorMin = new Vector2(0, 1);
            headerRect.anchorMax = Vector2.one;
            headerRect.pivot = new Vector2(0.5f, 1);
            headerRect.offsetMin = new Vector2(4, -style.HeaderHeight - 4);
            headerRect.offsetMax = new Vector2(-4, -4);
            panel.titleText = kit.Text("Title", headerRect, 16, style.Text, bold: true);
            UiKit.Fill(panel.titleText.rectTransform);
            panel.titleText.rectTransform.offsetMin = new Vector2(12, 0);
            panel.titleText.rectTransform.offsetMax = new Vector2(-40, 0);
            panel.HeaderRight = kit.Rect("Header Right", headerRect);
            UiKit.Place(panel.HeaderRight, new Vector2(1, 0.5f), new Vector2(-4, 0), new Vector2(style.HeaderHeight - 6, style.HeaderHeight - 6));

            panel.grid = kit.Rect("Grid", background.transform);
            UiKit.Place(panel.grid, new Vector2(0, 1), new Vector2(style.Padding, -style.HeaderHeight - 4 - style.Padding * 0.6f), Vector2.zero);
            panel.Footer = kit.Rect("Footer", background.transform);
            panel.Footer.anchorMin = Vector2.zero;
            panel.Footer.anchorMax = new Vector2(1, 0);
            panel.Footer.pivot = new Vector2(0.5f, 0);
            panel.Footer.offsetMin = new Vector2(style.Padding, style.Padding * 0.7f);
            panel.Footer.offsetMax = new Vector2(-style.Padding, style.Padding * 0.7f + Mathf.Max(0, footer));
            return panel;
        }

        /// <summary>Shows <paramref name="inventory"/> under <paramref name="heading"/> (the grid grows or shrinks to its slots).</summary>
        internal void Bind(Inventory inventory, string heading)
        {
            if (Inventory != null)
                Inventory.Changed -= Refresh;
            Inventory = inventory;
            title = heading ?? "";
            int capacity = inventory != null ? inventory.Capacity : 0;
            if (capacity != slots.Length)
                Rebuild(capacity);
            if (Inventory != null)
                Inventory.Changed += Refresh;
            Refresh();
        }

        /// <summary>Fades the window in, or hides it at once.</summary>
        internal void SetShown(bool show)
        {
            if (!show && shown && group != null)
            {
                group.alpha = 0;
                group.blocksRaycasts = group.interactable = false;
            }
            shown = show;
        }

        /// <summary>True when <paramref name="screen"/> is on the shown window.</summary>
        public bool Covers(Vector2 screen) => shown && RectTransformUtility.RectangleContainsScreenPoint(Rect, screen, null);

        private void Rebuild(int capacity)
        {
            foreach (var slot in slots)
                if (slot != null)
                    Destroy(slot.gameObject);
            InventoryStyle style = kit.Style;
            float step = style.SlotSize + style.SlotSpacing;
            slots = new ItemSlotView[capacity];
            for (int i = 0; i < capacity; i++)
            {
                RectTransform cell = kit.Rect($"Slot {i + 1}", grid);
                UiKit.Place(cell, new Vector2(0, 1), new Vector2(i % columns * step, -(i / columns) * step), Vector2.one * style.SlotSize);
                slots[i] = cell.gameObject.AddComponent<ItemSlotView>();
                slots[i].Build(kit, this, i, listener);
            }
            int rows = Mathf.Max(1, (capacity + columns - 1) / columns);
            int across = Mathf.Min(columns, Mathf.Max(1, capacity));
            Rect.sizeDelta = new Vector2(
                style.Padding * 2 + across * step - style.SlotSpacing,
                style.HeaderHeight + 4 + style.Padding * 1.6f + rows * step - style.SlotSpacing
                    + (footerHeight > 0 ? footerHeight + style.Padding * 0.7f : style.Padding * 0.4f));
        }

        private void Refresh()
        {
            int used = Inventory != null ? Inventory.UsedSlots : 0;
            int capacity = Inventory != null ? Inventory.Capacity : 0;
            string dim = ColorUtility.ToHtmlStringRGB(kit.Style.DimText);
            titleText.text = $"{title} <color=#{dim}><size=14>({used}/{capacity})</size></color>";
            for (int i = 0; i < slots.Length; i++)
            {
                ItemStack stack = Inventory != null ? Inventory[i] : ItemStack.Empty;
                slots[i].Show(stack, kit.IconFor(stack.Item));
            }
        }

        private void Update()
        {
            if (group == null)
                return;
            float target = shown ? 1 : 0;
            group.alpha = Mathf.MoveTowards(group.alpha, target, Time.unscaledDeltaTime / Mathf.Max(0.01f, kit.Style.FadeSeconds));
            group.blocksRaycasts = shown;
            group.interactable = shown;
            float scale = Mathf.Lerp(0.97f, 1, group.alpha);
            transform.localScale = new Vector3(scale, scale, 1);
        }

        public void OnDrop(PointerEventData eventData) => listener?.DroppedOnPanel(this);

        private void OnDestroy()
        {
            if (Inventory != null)
                Inventory.Changed -= Refresh;
        }
    }
}
