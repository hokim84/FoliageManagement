using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PWTA.Game
{
    /// <summary>What the inventory windows do with their slots' and panels' pointer events (<see cref="InventoryInteraction"/>).</summary>
    public interface ISlotListener
    {
        void Entered(ItemSlotView slot);
        void Exited(ItemSlotView slot);
        void Clicked(ItemSlotView slot, PointerEventData pointer);
        void BeganDrag(ItemSlotView slot, PointerEventData pointer);
        void Dragged(PointerEventData pointer);
        void Dropped(ItemSlotView slot);
        /// <summary>Dropped on a window outside its slots: the item goes wherever it fits there.</summary>
        void DroppedOnPanel(InventoryPanelView panel);
        void EndedDrag();
    }

    /// <summary>
    /// One slot of an inventory window: its item's icon, name and count over a rounded box whose edge lights up on hover
    /// (gold), as a drop target (blue) and flashes red when a move is refused. It only shows its slot and passes pointer
    /// events on to its <see cref="ISlotListener"/>.
    /// </summary>
    public sealed class ItemSlotView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler
    {
        private const float FlashSeconds = 0.45f;

        private InventoryStyle style;
        private ISlotListener listener;
        private Image border, icon;
        private TextMeshProUGUI label, count;
        private CanvasGroup content;
        private bool hovered, dropTarget, lifted;
        private float flash;

        public InventoryPanelView Panel { get; private set; }
        public int Index { get; private set; }
        public Inventory Inventory => Panel != null ? Panel.Inventory : null;
        public ItemStack Stack => Inventory != null && Index < Inventory.Capacity ? Inventory[Index] : ItemStack.Empty;

        /// <summary>Builds the slot's parts (called once by its window).</summary>
        internal void Build(UiKit kit, InventoryPanelView panel, int index, ISlotListener events)
        {
            style = kit.Style;
            Panel = panel;
            Index = index;
            listener = events;
            UiKit.Fill(kit.Image("Back", transform, style.Slot, kit.Box, raycast: true).rectTransform);
            var holder = kit.Rect("Content", transform);
            UiKit.Fill(holder);
            content = holder.gameObject.AddComponent<CanvasGroup>();
            content.blocksRaycasts = false;
            icon = kit.Image("Icon", holder, Color.white);
            icon.preserveAspect = true;
            UiKit.Fill(icon.rectTransform, style.SlotSize * 0.16f);
            icon.rectTransform.offsetMin += new Vector2(0, style.SlotSize * 0.06f);
            label = kit.Text("Name", holder, 12, style.Text, TextAlignmentOptions.Bottom);
            UiKit.Fill(label.rectTransform, 3);
            count = kit.Text("Count", holder, 14, style.Text, TextAlignmentOptions.TopRight, bold: true);
            UiKit.Fill(count.rectTransform, 5);
            border = kit.Image("Edge", transform, style.SlotBorder, kit.Outline);
            UiKit.Fill(border.rectTransform);
            Show(ItemStack.Empty, null);
        }

        /// <summary>Shows <paramref name="stack"/> with <paramref name="sprite"/> as its icon.</summary>
        internal void Show(ItemStack stack, Sprite sprite)
        {
            bool has = !stack.IsEmpty;
            icon.enabled = has;
            icon.sprite = sprite;
            label.text = has ? stack.Item.DisplayName : "";
            count.text = has && stack.Count > 1 ? stack.Count.ToString() : "";
        }

        internal void SetHovered(bool on) { hovered = on; Paint(); }
        internal void SetDropTarget(bool on) { dropTarget = on; Paint(); }

        /// <summary>Dims the slot's item while it is being dragged out.</summary>
        internal void SetLifted(bool on)
        {
            lifted = on;
            if (content != null)
                content.alpha = on ? 0.35f : 1;
        }

        /// <summary>Flashes the edge red: the move was refused.</summary>
        internal void Refuse()
        {
            flash = FlashSeconds;
            Paint();
        }

        private void Update()
        {
            if (flash <= 0)
                return;
            flash = Mathf.Max(0, flash - Time.unscaledDeltaTime);
            Paint();
        }

        private void Paint()
        {
            if (border == null)
                return;
            Color edge = dropTarget ? style.DropTarget : hovered ? style.SlotHover : style.SlotBorder;
            border.color = flash > 0 ? Color.Lerp(edge, style.Refused, flash / FlashSeconds) : edge;
        }

        private void OnDisable()
        {
            hovered = dropTarget = false;
            flash = 0;
            if (lifted)
                SetLifted(false);
            Paint();
        }

        public void OnPointerEnter(PointerEventData eventData) => listener?.Entered(this);
        public void OnPointerExit(PointerEventData eventData) => listener?.Exited(this);
        public void OnPointerClick(PointerEventData eventData) => listener?.Clicked(this, eventData);
        public void OnBeginDrag(PointerEventData eventData) => listener?.BeganDrag(this, eventData);
        public void OnDrag(PointerEventData eventData) => listener?.Dragged(eventData);
        public void OnEndDrag(PointerEventData eventData) => listener?.EndedDrag();
        public void OnDrop(PointerEventData eventData) => listener?.Dropped(this);
    }
}
