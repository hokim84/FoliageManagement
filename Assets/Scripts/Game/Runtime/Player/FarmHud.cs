using System.Collections.Generic;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// MVP farming UI rendered at the bottom-center of the screen:
    /// mode hotbar ([1] Combat / [2] Farming), crop seed selector ([Q/E] or click) when in Farming mode,
    /// hovered tile status tooltip, and an action progress bar while performing a farming animation.
    /// Clicks inside its rects do not reach the world (<see cref="Covers"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FarmHud : MonoBehaviour, IHudArea
    {
        private Player player;
        private PlayerFarming farming;
        private Rect hotbarRect, seedBarRect;
        private Texture2D white;
        private GUIStyle panelStyle, buttonStyle, activeButtonStyle, tooltipStyle, labelStyle;

        public bool Covers(Vector2 screen)
        {
            var guiPoint = new Vector2(screen.x, Screen.height - screen.y);
            return hotbarRect.Contains(guiPoint) || (player != null && player.Mode == PlayerMode.Farming && seedBarRect.Contains(guiPoint));
        }

        private void OnGUI()
        {
            if (player == null)
            {
                player = GetComponent<Player>();
                farming = GetComponent<PlayerFarming>();
            }
            if (player == null || farming == null)
                return;

            EnsureStyles();

            float width = Screen.width;
            float height = Screen.height;

            // 1. Bottom-center Mode Hotbar: [1] Combat | [2] Farming (+ Reset in Farming mode)
            bool farmingMode = player.Mode == PlayerMode.Farming;
            float barW = farmingMode ? 356f : 280f;
            const float barH = 44f, marginBottom = 14f;
            hotbarRect = new Rect((width - barW) * 0.5f, height - barH - marginBottom, barW, barH);
            GUI.Box(hotbarRect, GUIContent.none, panelStyle);

            float resetW = farmingMode ? 70f : 0f;
            float btnW = (barW - (farmingMode ? 24f : 18f) - resetW) * 0.5f;
            var combatRect = new Rect(hotbarRect.x + 6f, hotbarRect.y + 6f, btnW, barH - 12f);
            var farmRect = new Rect(combatRect.xMax + 6f, hotbarRect.y + 6f, btnW, barH - 12f);

            if (GUI.Button(combatRect, "[1] Combat", player.Mode == PlayerMode.Combat ? activeButtonStyle : buttonStyle))
                player.SetMode(PlayerMode.Combat);
            if (GUI.Button(farmRect, "[2] Farming", farmingMode ? activeButtonStyle : buttonStyle))
                player.SetMode(PlayerMode.Farming);
            if (farmingMode)
            {
                var resetRect = new Rect(farmRect.xMax + 6f, hotbarRect.y + 6f, resetW, barH - 12f);
                if (GUI.Button(resetRect, "Reset", buttonStyle))
                {
                    farming.CancelAll();
                    farming.Farm?.ResetSavedState();
                    player.Status.Show("Farm & cleared vegetation reset.", 2f);
                }
            }

            if (!farmingMode)
            {
                seedBarRect = Rect.zero;
                return;
            }

            // 2. Seed Selector Bar right above the mode hotbar
            FarmManager farm = farming.Farm;
            IReadOnlyList<CropDefinition> crops = farm != null ? farm.Crops : null;
            float nextTop = hotbarRect.y - 8f;
            if (crops != null && crops.Count > 0)
            {
                const float chipW = 112f, chipH = 46f, gap = 6f, pad = 6f;
                float totalW = crops.Count * chipW + (crops.Count - 1) * gap + pad * 2f;
                seedBarRect = new Rect((width - totalW) * 0.5f, nextTop - chipH, totalW, chipH);
                GUI.Box(seedBarRect, GUIContent.none, panelStyle);

                int selected = farming.SelectedCropIndex;
                for (int i = 0; i < crops.Count; i++)
                {
                    CropDefinition crop = crops[i];
                    var chip = new Rect(seedBarRect.x + pad + i * (chipW + gap), seedBarRect.y + pad, chipW, chipH - pad * 2f);
                    string text = $"{crop.DisplayName}\n<size=10>{crop.GrowSeconds:0}s · ×{crop.HarvestCount}</size>";
                    if (GUI.Button(chip, text, i == selected ? activeButtonStyle : buttonStyle))
                        farming.SelectCrop(i);

                    // Color swatch indicating the crop's mature color
                    var swatch = new Rect(chip.x + 4f, chip.y + 4f, 6f, chip.height - 8f);
                    DrawRect(swatch, crop.MatureColor);
                }
                nextTop = seedBarRect.y - 8f;
            }
            else
            {
                seedBarRect = Rect.zero;
            }

            // 3. Active Action Progress Bar
            if (farming.IsPerformingAction)
            {
                const float progW = 240f, progH = 22f;
                var progRect = new Rect((width - progW) * 0.5f, nextTop - progH, progW, progH);
                GUI.Box(progRect, GUIContent.none, panelStyle);
                var fillRect = new Rect(progRect.x + 3f, progRect.y + 3f, (progW - 6f) * farming.ActionProgress, progH - 6f);
                DrawRect(fillRect, new Color(0.32f, 0.85f, 0.45f, 0.9f));
                GUI.Label(progRect, ActionVerb(farming.ActiveAction) + "...", labelStyle);
                nextTop = progRect.y - 8f;
            }

            // 4. Hovered Tile Info Tooltip
            if (farming.HoveredCell.HasValue)
            {
                string tip = BuildTooltip(farming);
                const float tipW = 340f;
                float tipH = tooltipStyle.CalcHeight(new GUIContent(tip), tipW);
                var tipRect = new Rect((width - tipW) * 0.5f, nextTop - tipH, tipW, tipH);
                GUI.Box(tipRect, tip, tooltipStyle);
            }
        }

        private static string BuildTooltip(PlayerFarming farming)
        {
            IFarmTile tile = farming.HoveredTile;
            if (tile != null)
            {
                if (!tile.HasCrop)
                {
                    string water = tile.Watered ? $"Wet ({tile.Moisture * 100f:0}%)" : "Dry";
                    return $"<b>Tilled Soil</b> · {water}\n"
                        + $"LMB: Plant {farming.SelectedCrop?.DisplayName ?? "Crop"} · X / Shift+LMB: Clear";
                }
                string status = tile.IsMature
                    ? "<color=#FFE040><b>Ready to Harvest!</b></color>"
                    : $"{tile.Stage} ({tile.GrowthProgress * 100f:0}%) · {(tile.Watered ? $"Wet {tile.Moisture * 100f:0}%" : "<color=#FFAA55>Dry</color>")}";
                string lmb = tile.IsMature ? "LMB: Harvest" : (tile.Watered ? "Growing..." : "LMB: Water");
                return $"<b>{tile.Crop.DisplayName}</b> · {status}\n{lmb} · X / Shift+LMB: Pull";
            }

            if (farming.HoveredReason == FarmabilityReason.Farmable)
            {
                if (farming.HoveredAction == FarmActionKind.Clear)
                    return "<b>Wild Ground</b>\nLMB: Clear vegetation & obstacles (개간)";
                return $"<b>Farmable Ground</b>\nLMB: Plant {farming.SelectedCrop?.DisplayName ?? "Crop"} · Q/E: Change seed";
            }

            if (farming.HoveredReason == FarmabilityReason.OutsideZone)
                return "<color=#FF9070><b>Outside Farm Zone</b></color>";

            return $"<color=#FF7060><b>Cannot Farm</b> ({farming.HoveredReason})</color>";
        }

        private static string ActionVerb(FarmActionKind action)
        {
            switch (action)
            {
                case FarmActionKind.Clear: return "Clearing";
                case FarmActionKind.Plant: return "Planting";
                case FarmActionKind.Water: return "Watering";
                case FarmActionKind.Harvest: return "Harvesting";
                case FarmActionKind.Pull: return "Pulling";
                default: return "Working";
            }
        }

        private void EnsureStyles()
        {
            if (white == null)
            {
                white = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
                white.SetPixel(0, 0, Color.white);
                white.Apply();
            }
            panelStyle ??= new GUIStyle(GUI.skin.box) { padding = new RectOffset(4, 4, 4, 4) };
            buttonStyle ??= new GUIStyle(GUI.skin.button)
            {
                richText = true,
                fontSize = 12,
                alignment = TextAnchor.MiddleCenter,
            };
            if (activeButtonStyle == null)
            {
                activeButtonStyle = new GUIStyle(buttonStyle) { fontStyle = FontStyle.Bold };
                activeButtonStyle.normal.textColor = new Color(0.55f, 1f, 0.65f);
                activeButtonStyle.hover.textColor = new Color(0.75f, 1f, 0.8f);
            }
            tooltipStyle ??= new GUIStyle(GUI.skin.box)
            {
                richText = true,
                fontSize = 12,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                padding = new RectOffset(10, 10, 6, 6),
            };
            labelStyle ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
            };
        }

        private void DrawRect(Rect rect, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, white);
            GUI.color = prev;
        }

        private void OnDestroy()
        {
            if (white != null)
                Destroy(white);
        }
    }
}
