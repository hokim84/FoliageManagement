using UnityEngine;

namespace PWTA.Game
{
    /// <summary>
    /// A component on the player's object that acts on its own commands (the HUD hides itself on H, the body switches its
    /// lamp on L, the debug tools draw the grid on G). <see cref="Player.Step"/> hands every frame's commands to each one
    /// before it moves, so a new tool is a new component, not a change to the player.
    /// </summary>
    public interface IPlayerCommandHandler
    {
        /// <param name="cursorRay">The ray under the cursor, when there is a cursor over the world.</param>
        void Handle(in PlayerCommands commands, Ray? cursorRay);
    }
}
