using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PWTA.Game
{
    /// <summary>
    /// One frame of what the player asked for. <see cref="PlayerInput.Read"/> fills it from the keyboard and mouse; tests
    /// and AI fill it themselves and hand it to <see cref="Player.Step"/>, no devices needed.
    /// </summary>
    public struct PlayerCommands
    {
        /// <summary>WASD: x right, y forward, relative to the camera.</summary>
        public Vector2 move;
        public bool run;
        /// <summary>Starts a dive roll (Space).</summary>
        public bool roll;
        /// <summary>Hold to shoot (the gun keeps its rate of fire).</summary>
        public bool fire;
        /// <summary>Reload the gun now (R); an empty magazine reloads by itself.</summary>
        public bool reload;
        /// <summary>Back to the start (Backspace).</summary>
        public bool reset;
        public bool cancelRoute;
        /// <summary>Screen point of the cursor, when there is one and it is not over the HUD.</summary>
        public Vector2? cursor;
        /// <summary>Plan a route to where the cursor points (Ctrl+click).</summary>
        public bool routeToCursor;
        // Debug tools.
        public bool shockwaveAtCursor, toggleGrid, cycleGridMode, toggleHud;
    }

    /// <summary>Reads the keyboard and mouse into <see cref="PlayerCommands"/>.</summary>
    public static class PlayerInput
    {
        /// <param name="overHud">True for screen points the HUD covers: clicks there do not reach the world.</param>
        public static PlayerCommands Read(Func<Vector2, bool> overHud = null)
        {
            var commands = new PlayerCommands();
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            bool ctrl = false;
            if (keyboard != null)
            {
                commands.reload = keyboard.rKey.wasPressedThisFrame;
                commands.roll = keyboard.spaceKey.wasPressedThisFrame;
                commands.reset = keyboard.backspaceKey.wasPressedThisFrame;
                bool shift = keyboard.shiftKey.isPressed;
                commands.toggleGrid = keyboard.gKey.wasPressedThisFrame && !shift;
                commands.cycleGridMode = keyboard.gKey.wasPressedThisFrame && shift;
                commands.toggleHud = keyboard.hKey.wasPressedThisFrame;
                commands.cancelRoute = keyboard.escapeKey.wasPressedThisFrame;
                commands.move.x = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1 : 0);
                commands.move.y = (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1 : 0);
                commands.run = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                commands.shockwaveAtCursor = keyboard.fKey.wasPressedThisFrame;
                ctrl = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
            }
            if (mouse != null)
            {
                Vector2 point = mouse.position.ReadValue();
                bool free = overHud == null || !overHud(point);
                if (free)
                    commands.cursor = point;
                commands.routeToCursor = free && ctrl && mouse.leftButton.wasPressedThisFrame;
                commands.fire = free && !ctrl && mouse.leftButton.isPressed;
                commands.shockwaveAtCursor |= free && mouse.middleButton.wasPressedThisFrame;
            }
            else
                commands.shockwaveAtCursor = false;
            return commands;
        }
    }
}
