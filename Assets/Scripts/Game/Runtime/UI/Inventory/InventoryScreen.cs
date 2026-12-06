using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PWTA.Game
{
    /// <summary>
    /// The player's inventory windows (uGUI, made in code when Play starts): the backpack on the left
    /// (<see cref="PlayerInventory"/>, Tab or I) and the open wreck's loot on the right (<see cref="PlayerLooting"/>), with
    /// a "take all" button, a tooltip, a drag ghost, short messages and a hint by the cursor over a wreck. The game keeps
    /// running while they are open; clicks on them do not reach the world (<see cref="IHudArea"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InventoryScreen : MonoBehaviour, IHudArea
    {
        private const float MessageSeconds = 1.8f;

        [SerializeField] private InventoryStyle style = new InventoryStyle();

        private PlayerInventory inventory;
        private PlayerLooting looting;
        private GameObject root, ownEventSystem;
        private RectTransform canvasRect;
        private UiKit kit;
        private InventoryPanelView backpackPanel, lootPanel;
        private InventoryInteraction interaction;
        private TextMeshProUGUI valueText, message, hint;
        private RectTransform hintBox;
        private float messageLeft;

        public InventoryStyle Style => style;
        public bool Built => root != null;
        public InventoryPanelView Backpack => backpackPanel;
        public InventoryPanelView Loot => lootPanel;

        /// <summary>The backpack window in screen pixels (origin top left, like IMGUI) while it is open; null when closed.</summary>
        public Rect? BackpackScreenRect
        {
            get
            {
                if (!Built || !backpackPanel.Shown)
                    return null;
                var corners = new Vector3[4];
                backpackPanel.Rect.GetWorldCorners(corners);
                return Rect.MinMaxRect(corners[0].x, Screen.height - corners[1].y, corners[2].x, Screen.height - corners[0].y);
            }
        }

        private void Start()
        {
            if (!Application.isPlaying)
                return;
            inventory = GetComponent<PlayerInventory>();
            looting = GetComponent<PlayerLooting>();
            if (inventory == null || looting == null)
                return;
            Build();
            looting.Opened += OnLootOpened;
            looting.Closed += OnLootClosed;
        }

        public bool Covers(Vector2 screen) =>
            Built && (interaction.Dragging || backpackPanel.Covers(screen) || lootPanel.Covers(screen));

        /// <summary>Shows <paramref name="text"/> for a moment over the windows.</summary>
        public void Say(string text)
        {
            if (!Built)
                return;
            message.text = text;
            messageLeft = MessageSeconds;
        }

        private void Build()
        {
            kit = new UiKit(style);
            root = new GameObject("Inventory UI", typeof(RectTransform)) { layer = 5 };
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();
            canvasRect = (RectTransform)root.transform;
            if (EventSystem.current == null)
                ownEventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var tooltip = new ItemTooltipView(kit, canvasRect);
            var ghost = new DragGhost(kit, canvasRect);
            interaction = new InventoryInteraction(kit, ghost, tooltip, Opposite, Say);
            BuildBackpack();
            BuildLoot();
            BuildHint();
            message = kit.Text("Message", canvasRect, 18, style.Text, TextAlignmentOptions.Center, bold: true);
            UiKit.Place(message.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -96), new Vector2(700, 36));
            message.outlineWidth = 0.18f;
            message.outlineColor = new Color32(0, 0, 0, 200);
            // The tooltip and ghost draw over the windows.
            ghost.Hide();
            tooltip.Hide();
            canvasRect.Find("Tooltip")?.SetAsLastSibling();
            canvasRect.Find("Drag Ghost")?.SetAsLastSibling();
        }

        private void BuildBackpack()
        {
            backpackPanel = InventoryPanelView.Create(kit, canvasRect, "Backpack", 5, interaction, footer: 22);
            backpackPanel.FullMessage = "배낭이 가득 찼습니다.";
            // Top left, where the debug panel (~) sits when it is shown; that panel moves aside while this is open.
            UiKit.Place(backpackPanel.Rect, new Vector2(0, 1), new Vector2(style.ScreenMargin, -style.ScreenMargin), Vector2.zero);
            backpackPanel.Bind(inventory.Backpack, "배낭");
            valueText = kit.Text("Value", backpackPanel.Footer, 13, style.DimText);
            UiKit.Fill(valueText.rectTransform);
            TextMeshProUGUI keys = kit.Text("Keys", backpackPanel.Footer, 12, style.DimText, TextAlignmentOptions.MidlineRight);
            UiKit.Fill(keys.rectTransform);
            keys.text = "Tab·Esc 닫기 · 우클릭 옮기기";
            inventory.Backpack.Changed += RefreshValue;
            RefreshValue();
        }

        private void BuildLoot()
        {
            lootPanel = InventoryPanelView.Create(kit, canvasRect, "Loot", 4, interaction, footer: 38);
            UiKit.Place(lootPanel.Rect, new Vector2(1, 1), new Vector2(-style.ScreenMargin, -150), Vector2.zero);
            lootPanel.Bind(new Inventory(0), "");
            TextMeshProUGUI heading = kit.Text("Heading", lootPanel.Rect, 30, style.Text, TextAlignmentOptions.BottomLeft, bold: true);
            UiKit.Place(heading.rectTransform, new Vector2(0, 1), new Vector2(4, 6), new Vector2(320, 44));
            heading.rectTransform.pivot = new Vector2(0, 0);
            heading.text = "전리품";
            heading.outlineWidth = 0.15f;
            heading.outlineColor = new Color32(0, 0, 0, 180);
            Button close = kit.Button("Close", lootPanel.HeaderRight, "", new Color(1, 1, 1, 0.08f), () => looting.Close());
            UiKit.Fill((RectTransform)close.transform);
            kit.Cross(close.transform, 12, style.Text);
            Button takeAll = kit.Button("Take All", lootPanel.Footer, "모두 가져오기", style.Button, TakeAll);
            UiKit.Fill((RectTransform)takeAll.transform);
        }

        private void BuildHint()
        {
            Image box = kit.Image("Loot Hint", canvasRect, new Color(0.05f, 0.05f, 0.06f, 0.78f), kit.Box);
            hintBox = box.rectTransform;
            hintBox.anchorMin = hintBox.anchorMax = Vector2.zero;
            hintBox.pivot = new Vector2(0, 1);
            var layout = box.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 5, 5);
            layout.childControlWidth = layout.childControlHeight = true;
            var fitter = box.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            hint = kit.Text("Text", hintBox, 14, style.Text);
            box.gameObject.SetActive(false);
        }

        private void RefreshValue()
        {
            int value = 0;
            Inventory backpack = inventory.Backpack;
            for (int i = 0; i < backpack.Capacity; i++)
                if (!backpack[i].IsEmpty)
                    value += backpack[i].Item.Value * backpack[i].Count;
            valueText.text = $"가치 <color=#{ColorUtility.ToHtmlStringRGB(style.Accent)}>{value:N0}</color>";
        }

        private InventoryPanelView Opposite(InventoryPanelView panel)
        {
            if (panel == backpackPanel)
                return lootPanel.Shown ? lootPanel : null;
            return panel == lootPanel ? backpackPanel : null;
        }

        private void TakeAll()
        {
            ILootable open = looting.Current;
            if (open == null)
                return;
            open.Contents.TakeAllInto(inventory.Backpack);
            if (!open.Contents.IsEmpty)
                Say(backpackPanel.FullMessage);
        }

        private void OnLootOpened(ILootable lootable)
        {
            interaction.Cancel();
            lootPanel.Bind(lootable.Contents, lootable.Title);
        }

        private void OnLootClosed() => interaction.Cancel();

        private void Update()
        {
            if (!Built)
                return;
            bool wasShown = backpackPanel.Shown;
            backpackPanel.SetShown(inventory.BackpackShown);
            lootPanel.SetShown(looting.IsOpen);
            if (wasShown && !backpackPanel.Shown)
                interaction.Cancel();
            Vector2? pointer = Mouse.current != null ? Mouse.current.position.ReadValue() : (Vector2?)null;
            interaction.Tick(Time.unscaledDeltaTime, pointer);
            ShowHint(pointer);
            messageLeft = Mathf.Max(0, messageLeft - Time.unscaledDeltaTime);
            message.alpha = Mathf.Clamp01(messageLeft / 0.3f);
        }

        // "Click: search" by the cursor while it is on a wreck that is not open yet.
        private void ShowHint(Vector2? pointer)
        {
            ILootable target = looting.Hovered;
            bool show = target != null && target != looting.Current && pointer.HasValue && !Covers(pointer.Value);
            if (hintBox.gameObject.activeSelf != show)
                hintBox.gameObject.SetActive(show);
            if (!show)
                return;
            hint.text = $"<color=#{ColorUtility.ToHtmlStringRGB(style.Accent)}><b>클릭</b></color>  {target.Title} 뒤지기";
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, pointer.Value, null, out Vector2 local))
                hintBox.anchoredPosition = local + canvasRect.rect.size * canvasRect.pivot + new Vector2(22, -14);
        }

        private void OnDestroy()
        {
            if (looting != null)
            {
                looting.Opened -= OnLootOpened;
                looting.Closed -= OnLootClosed;
            }
            if (inventory != null && Built)
                inventory.Backpack.Changed -= RefreshValue;
            GameWorld.Remove(root);
            GameWorld.Remove(ownEventSystem);
            kit?.Dispose();
        }
    }
}
