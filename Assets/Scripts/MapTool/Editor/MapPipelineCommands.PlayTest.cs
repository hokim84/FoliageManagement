using System;
using Unity.Pipeline.Commands;
using UnityEngine;
using PWTA.Game;

namespace PWTA.MapTool
{
    public static partial class MapPipelineCommands
    {
        [CliCommand("map_add_play_tester",
            "Add (or move) the play-mode tester: a Player Spawn Point where the player prefab comes in when Play starts " +
            "(a player placed in the scene is removed). The character moves on the baked navigation grid. " +
            "In Play mode WASD moves it, the mouse aims, a left click shoots, Ctrl+left click routes it with A*, R reloads, G shows the grid. " +
            "A middle click (or F) at the cursor sets off a shock wave that bends trees, bushes and grass. " +
            "Without x/z the point goes at the navigation entrance. A missing grid is baked when Play starts.",
            Effect = CommandEffect.Idempotent)]
        public static object AddPlayTester(
            [CliArg("x", "Start world X; negative uses the navigation entrance")] float x = -1,
            [CliArg("z", "Start world Z; negative uses the navigation entrance")] float z = -1)
        {
            var map = Active(out _);
            Vector2? start = x >= 0 && z >= 0 ? new Vector2(x, z) : (Vector2?)null;
            var point = MapPlayTestAuthoring.Place(map, start, out int removedPlayers);
            var navigation = map.GetComponent<MapNavigation>();
            Vector3 position = point.transform.position;
            return new
            {
                mapId = map.MapId,
                position = new { position.x, position.y, position.z },
                yaw = point.transform.eulerAngles.y,
                playerPrefab = point.Prefab != null ? point.Prefab.name : null,
                removedPlacedPlayers = removedPlayers,
                needsNavigationBake = navigation == null || navigation.Grid == null
            };
        }
    }
}
