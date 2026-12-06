using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace PWTA.Game
{
    /// <summary>
    /// How the inventory windows respond to the pointer:
    /// <list type="bullet">
    /// <item>drag a slot onto another to move, stack or swap (Shift+drag: half the stack), onto a window to put it wherever it fits;</item>
    /// <item>right click, double click or Shift+click sends a stack to the other window (loot to backpack and back);</item>
    /// <item>a refused move flashes the slot red and says why;</item>
    /// <item>resting on a slot shows its item's tooltip.</item>
    /// </list>
    /// Its only state is the drag in progress and the slot under the pointer.
    /// </summary>
    public sealed class InventoryInteraction : ISlotListener
    {
        private readonly UiKit kit;
        private readonly DragGhost ghost;
        private readonly ItemTooltipView tooltip;
        private readonly Func<InventoryPanelView, InventoryPanelView> opposite;
        private readonly Action<string> notify;
        private ItemSlotView dragFrom, hovered;
        private int dragAmount;
        private float hoverTime;

        public InventoryInteraction(UiKit kit, DragGhost ghost, ItemTooltipView tooltip,
            Func<InventoryPanelView, InventoryPanelView> opposite, Action<string> notify)
        {
            this.kit = kit;
            this.ghost = ghost;
            this.tooltip = tooltip;
            this.opposite = opposite;
            this.notify = notify;
        }

        /// <summary>True while a stack is being dragged.</summary>
        public bool Dragging => dragFrom != null;

        /// <summary>Times the tooltip and keeps it by the pointer (each frame).</summary>
        public void Tick(float dt, Vector2? pointer)
        {
            ItemStack stack = hovered != null && hovered.isActiveAndEnabled && hovered.Panel.Shown ? hovered.Stack : ItemStack.Empty;
            if (Dragging || stack.IsEmpty || !pointer.HasValue)
            {
                hoverTime = 0;
                tooltip.Hide();
                return;
            }
            hoverTime += dt;
            if (hoverTime >= kit.Style.TooltipDelay)
                tooltip.Show(stack, pointer.Value);
        }

        /// <summary>Drops any drag (a window closed under it).</summary>
        public void Cancel()
        {
            if (dragFrom != null)
                dragFrom.SetLifted(false);
            if (hovered != null)
                hovered.SetDropTarget(false);
            dragFrom = null;
            ghost.Hide();
        }

        public void Entered(ItemSlotView slot)
        {
            hovered = slot;
            hoverTime = 0;
            slot.SetHovered(true);
            if (Dragging && slot != dragFrom)
                slot.SetDropTarget(true);
        }

        public void Exited(ItemSlotView slot)
        {
            slot.SetHovered(false);
            slot.SetDropTarget(false);
            if (hovered == slot)
                hovered = null;
        }

        public void Clicked(ItemSlotView slot, PointerEventData pointer)
        {
            if (Dragging || pointer.dragging || slot.Stack.IsEmpty)
                return;
            bool quick = pointer.button == PointerEventData.InputButton.Right
                || (pointer.button == PointerEventData.InputButton.Left && (pointer.clickCount >= 2 || Shift));
            if (quick)
                QuickMove(slot);
        }

        public void BeganDrag(ItemSlotView slot, PointerEventData pointer)
        {
            ItemStack stack = slot.Stack;
            if (pointer.button != PointerEventData.InputButton.Left || stack.IsEmpty)
                return;
            dragFrom = slot;
            dragAmount = Shift && stack.Count > 1 ? (stack.Count + 1) / 2 : stack.Count;
            slot.SetLifted(true);
            tooltip.Hide();
            ghost.Show(stack.With(dragAmount), kit.IconFor(stack.Item), pointer.position);
        }

        public void Dragged(PointerEventData pointer)
        {
            if (Dragging)
                ghost.MoveTo(pointer.position);
        }

        public void Dropped(ItemSlotView slot)
        {
            if (!Dragging || slot == dragFrom)
                return;
            slot.SetDropTarget(false);
            if (!dragFrom.Inventory.MoveTo(dragFrom.Index, slot.Inventory, slot.Index, dragAmount))
                Refused(slot, slot.Panel);
        }

        public void DroppedOnPanel(InventoryPanelView panel)
        {
            if (!Dragging || panel == dragFrom.Panel)
                return;
            if (dragFrom.Inventory.QuickMoveTo(dragFrom.Index, panel.Inventory, dragAmount) < dragAmount)
                Refused(dragFrom, panel);
        }

        public void EndedDrag() => Cancel();

        private void QuickMove(ItemSlotView slot)
        {
            InventoryPanelView target = opposite(slot.Panel);
            if (target == null || target.Inventory == null)
                return;
            int before = slot.Stack.Count;
            if (slot.Inventory.QuickMoveTo(slot.Index, target.Inventory) < before)
                Refused(slot, target);
        }

        // Some or all of it did not fit in the window it went to.
        private void Refused(ItemSlotView slot, InventoryPanelView into)
        {
            slot.Refuse();
            notify?.Invoke(into.FullMessage);
        }

        private static bool Shift => Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
    }
}
