using System.Collections.Generic;
using System.Text;
using PWTA.MapTool;
using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// The debug panel at the top left (hidden until ~ shows it; beside the backpack window when that is open): controls, the <see cref="Player"/>'s position and speed, what its world's managers
    /// count (monsters, shots, kills, items, turrets), the gun, the ground (<see cref="GroundProbe"/>) and grid cell under
    /// the body, the route and the latest status line. It only shows what others know. Clicks on the panel do not reach the world (<see cref="Covers"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GameHud : MonoBehaviour, IPlayerCommandHandler, IHudArea
    {
        [SerializeField] private bool showHud;

        private Player player;
        private PlayerDebugTools tools;
        private InventoryScreen inventoryScreen;
        private Rect rect;
        // The terrain under the body, read for the map the player stands on (made again when that map changes).
        private GroundProbe ground;
        private MapTerrainRoot groundMap;
        private readonly StringBuilder text = new StringBuilder();
        private readonly List<int> occupantScratch = new List<int>();
        private GUIStyle style;

        public bool Visible => showHud;

        public void Handle(in PlayerCommands commands, Ray? cursorRay)
        {
            if (commands.toggleHud)
                showHud = !showHud;
        }

        /// <summary>True when the panel covers <paramref name="screen"/> (a mouse position, origin bottom left).</summary>
        public bool Covers(Vector2 screen) => showHud && rect.Contains(new Vector2(screen.x, Screen.height - screen.y));

        private void OnGUI()
        {
            if (!showHud)
                return;
            if (player == null)
            {
                player = GetComponent<Player>();
                tools = GetComponent<PlayerDebugTools>();
                inventoryScreen = GetComponent<InventoryScreen>();
            }
            text.Clear();
            text.AppendLine("<b>Map play tester</b>");
            text.AppendLine("Mouse: facing · WASD/arrows move (camera-relative), Shift run");
            text.AppendLine("Left click (hold): shoot at the cursor · Ctrl+left click: grid A* route · Right drag: orbit · Wheel: zoom");
            string mode = tools != null ? tools.GridMode.ToString() : "-";
            text.AppendLine($"1 Combat · 2 Farming (Q/E seeds, LMB act, X/Shift+LMB pull) · Space roll · R reload");
            text.AppendLine($"Backspace reset · G grid overlay ({mode}, Shift+G next) · Esc close inventory / cancel route · ~ hide");
            text.AppendLine("Middle click / F: shock wave on foliage · walk up to a low wall to take cover");
            Vector3 p = player.transform.position;
            text.AppendLine($"Position {p.x:0.0}, {p.y:0.00}, {p.z:0.0}   Speed {Mathf.Abs(player.Speed):0.0} m/s");
            if (player.Cover != null)
                text.AppendLine(CoverLine(player.Cover));
            GameWorld world = player.World;
            if (world != null)
            {
                ITarget aimed = player.Aim.Target;
                text.AppendLine($"Monsters {world.Monsters.AliveCount}/{world.Monsters.All.Count} · shots {world.Projectiles.Shots}, "
                    + $"hits {world.Projectiles.Hits}, kills {world.Monsters.Kills}"
                    + (!Targets.IsGone(aimed) ? $" · aiming at {aimed.Body.name} ({aimed.Health:0.#}/{aimed.MaxHealth:0.#})" : ""));
                text.AppendLine(ItemSummary(world.Items, player.Collector));
                if (world.Farm != null)
                    text.AppendLine($"Mode: {player.Mode} · Farm: {world.Farm.TileCount} plots, {world.Farm.PlantedCount} planted, "
                        + $"{world.Farm.MatureCount} mature, {world.Farm.HarvestedCount} harvested");
            }
            Gun gun = player.Gun;
            GunDefinition held = gun.Definition;
            string ammo = !held.UsesMagazine ? "" : gun.Reloading ? $" · reloading {gun.ReloadProgress * 100:0}%"
                : $" · {gun.Ammo}/{held.MagazineSize}";
            text.AppendLine($"Gun: {held.name}{ammo} · {held.RoundsPerMinute:0} rpm · {held.Weight:0.#} kg");
            AimSway sway = player.Sway;
            if (sway != null)
                text.AppendLine($"Aim: sway {sway.Spread * Screen.height:0} px · kick {sway.KickOffset.magnitude * Screen.height:0} px"
                    + (sway.Braced ? " · braced" : ""));
            if (world != null)
                foreach (var turret in world.Turrets.All)
                {
                    if (turret == null)
                        continue;
                    ITarget target = turret.Target;
                    string tracking = !Targets.IsGone(target)
                        ? $"{target.Body.name} at {Vector2.Distance(new Vector2(target.Body.position.x, target.Body.position.z), new Vector2(turret.transform.position.x, turret.transform.position.z)):0} m"
                        : "no target";
                    text.AppendLine($"{turret.name} ({turret.Gun.Definition.name}): {tracking} · shots {turret.Shots}, kills {turret.Kills}");
                }
            GroundProbe probe = GroundFor(player.Motor?.Map);
            if (probe != null)
                text.AppendLine(probe.Sample(p).ToString());
            MapNavigationGrid grid = player.Motor?.Grid;
            if (grid != null && grid.TryGetCell(p, out int cx, out int cz))
            {
                text.AppendLine(MapNavDebug.Describe(grid, grid.GetView(player.Motor.Profile), cx, cz, occupantScratch));
                var objects = grid.Objects;
                if (objects != null && objects.TryFindNearest(p, MapNavKind.All, 3, out int nearest))
                {
                    var record = objects.Get(nearest);
                    text.AppendLine($"Nearest {record.kind} '{record.label}' {objects.Distance(nearest, new Vector2(p.x, p.z)):0.0} m");
                }
            }
            RouteFollower route = player.Route;
            if (route != null && route.Active)
                text.AppendLine($"Route: {route.Remaining(p):0.0} m left, waypoint {route.Index + 1}/{route.Points.Count}");
            if (player.Status.Visible)
                text.AppendLine(player.Status.Text);
            style ??= new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft, richText = true, fontSize = 13, wordWrap = true, padding = new RectOffset(10, 10, 8, 8),
            };
            string content = text.ToString();
            float height = style.CalcHeight(new GUIContent(content), 420);
            // The backpack window has the top left corner while it is open: the panel moves to its right.
            float left = inventoryScreen != null && inventoryScreen.BackpackScreenRect is Rect backpack
                ? backpack.xMax + 10 : 10;
            rect = new Rect(left, 10, 420, height);
            GUI.Box(rect, content, style);
        }

        private GroundProbe GroundFor(MapTerrainRoot map)
        {
            if (map != groundMap)
            {
                groundMap = map;
                ground = GroundProbe.ForMap(map);
            }
            return ground;
        }

        private static string CoverLine(PlayerCover cover)
        {
            if (!cover.InCover)
                return "Cover: none";
            return cover.Crouched ? $"Cover: crouched, wall {cover.Spot.Distance:0.0} m" : "Cover: up to shoot";
        }

        private static string ItemSummary(ItemManager items, ItemCollector collector)
        {
            var line = new StringBuilder("Items: ");
            if (items.PickedUp == 0)
                line.Append("none yet");
            else
            {
                bool first = true;
                foreach (var pair in items.Collected)
                {
                    line.Append(first ? "" : ", ").Append(pair.Key.name).Append(" ×").Append(pair.Value);
                    first = false;
                }
                line.Append($" (value {items.TotalValue})");
            }
            return line.Append($" · on the ground {items.ItemsOnGround} · magnet {(collector != null ? collector.Radius : 0):0.#} m").ToString();
        }
    }
}
