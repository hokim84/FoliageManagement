using System;
using TMPro;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>Colours, sizes and the font of the inventory windows. Set on the player's <see cref="InventoryScreen"/>.</summary>
    [Serializable]
    public sealed class InventoryStyle
    {
        [Header("Layout (pixels at 1920 x 1080)")]
        [SerializeField, Min(32)] private float slotSize = 72;
        [SerializeField, Min(0)] private float slotSpacing = 6;
        [SerializeField, Min(0)] private float padding = 14;
        [SerializeField, Min(20)] private float headerHeight = 34;
        [SerializeField, Min(0), Tooltip("Gap between the windows and the screen's edge.")] private float screenMargin = 36;
        [SerializeField, Min(0.01f), Tooltip("Seconds a window takes to fade in or out.")] private float fadeSeconds = 0.12f;
        [SerializeField, Min(0), Tooltip("Seconds the pointer rests on a slot before its tooltip shows.")] private float tooltipDelay = 0.3f;

        [Header("Colours")]
        [SerializeField] private Color panel = new Color(0.07f, 0.08f, 0.09f, 0.82f);
        [SerializeField] private Color header = new Color(0.16f, 0.17f, 0.19f, 0.92f);
        [SerializeField] private Color slot = new Color(0.2f, 0.21f, 0.23f, 0.72f);
        [SerializeField] private Color slotBorder = new Color(1f, 1f, 1f, 0.14f);
        [SerializeField] private Color slotHover = new Color(1f, 0.84f, 0.45f, 0.95f);
        [SerializeField] private Color dropTarget = new Color(0.45f, 0.85f, 1f, 0.95f);
        [SerializeField] private Color refused = new Color(1f, 0.3f, 0.25f, 1f);
        [SerializeField] private Color text = new Color(0.93f, 0.92f, 0.88f, 1f);
        [SerializeField] private Color dimText = new Color(0.66f, 0.66f, 0.63f, 1f);
        [SerializeField] private Color accent = new Color(1f, 0.78f, 0.34f, 1f);
        [SerializeField] private Color button = new Color(0.3f, 0.27f, 0.18f, 0.95f);

        [Header("Text")]
        [SerializeField, Tooltip("Empty: TextMesh Pro's default font (Noto Sans KR in this project).")]
        private TMP_FontAsset font;

        public float SlotSize => slotSize;
        public float SlotSpacing => slotSpacing;
        public float Padding => padding;
        public float HeaderHeight => headerHeight;
        public float ScreenMargin => screenMargin;
        public float FadeSeconds => fadeSeconds;
        public float TooltipDelay => tooltipDelay;
        public Color Panel => panel;
        public Color Header => header;
        public Color Slot => slot;
        public Color SlotBorder => slotBorder;
        public Color SlotHover => slotHover;
        public Color DropTarget => dropTarget;
        public Color Refused => refused;
        public Color Text => text;
        public Color DimText => dimText;
        public Color Accent => accent;
        public Color Button => button;
        public TMP_FontAsset Font => font != null ? font : TMP_Settings.defaultFontAsset;
    }
}
