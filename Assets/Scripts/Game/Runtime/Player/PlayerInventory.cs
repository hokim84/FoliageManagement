using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The <see cref="Player"/>'s backpack: what its magnet catches (<see cref="IItemReceiver"/>: items it has no room
    /// for stay on the ground) and what it takes from wrecks. Tab or I shows and hides it; it also shows while a wreck is
    /// open. Esc closes both windows (<see cref="CloseWindows"/>, called by <see cref="Player"/> before anything else
    /// sees the key). The inventory window (<see cref="InventoryScreen"/>) draws it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerInventory : MonoBehaviour, IItemReceiver, IPlayerCommandHandler
    {
        [SerializeField, Min(1), Tooltip("Slots of the backpack.")]
        private int backpackSlots = 20;

        private Inventory backpack;
        private PlayerLooting looting;
        private bool backpackShown;

        public Inventory Backpack => backpack ??= new Inventory(backpackSlots);
        public int BackpackSlots => backpackSlots;
        /// <summary>True while the backpack window is wanted: shown by hand (Tab/I) or with an open wreck.</summary>
        public bool BackpackShown => backpackShown || (Looting != null && Looting.IsOpen);
        private PlayerLooting Looting => looting != null ? looting : looting = GetComponent<PlayerLooting>();

        public void ShowBackpack(bool show) => backpackShown = show;

        /// <summary>Closes the backpack and any open wreck; true if one of them was open.</summary>
        public bool CloseWindows()
        {
            bool open = BackpackShown;
            backpackShown = false;
            Looting?.Close();
            return open;
        }

        public bool CanAccept(ItemDefinition item, int count) => Backpack.CanAccept(item, count);

        public int Receive(ItemDefinition item, int count) => Mathf.Max(0, count) - Backpack.Add(item, count);

        public void Handle(in PlayerCommands commands, Ray? cursorRay)
        {
            if (commands.toggleInventory)
            {
                // With a wreck open, the key closes both windows.
                if (Looting != null && Looting.IsOpen)
                    CloseWindows();
                else
                    backpackShown = !backpackShown;
            }
        }
    }
}
