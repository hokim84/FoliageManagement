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
        // Mode switching and farming.
        public bool selectCombat, selectFarming;
        public bool prevCrop, nextCrop;
        /// <summary>Left click pressed (without Ctrl/Shift): context farming action in Farming mode.</summary>
        public bool farmPrimary;
        /// <summary>Shift+left click or X key: pull/uproot crop or clear tilled tile in Farming mode.</summary>
        public bool farmSecondary;
        /// <summary>Left click pressed (without Ctrl) off the HUD: opens the wreck under the cursor.</summary>
        public bool interact;
        /// <summary>Shows or hides the backpack (Tab or I).</summary>
        public bool toggleInventory;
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
            bool shift = false;
            if (keyboard != null)
            {
                commands.reload = keyboard.rKey.wasPressedThisFrame;
                commands.roll = keyboard.spaceKey.wasPressedThisFrame;
                commands.reset = keyboard.backspaceKey.wasPressedThisFrame;
                shift = keyboard.shiftKey.isPressed;
                commands.toggleGrid = keyboard.gKey.wasPressedThisFrame && !shift;
                commands.cycleGridMode = keyboard.gKey.wasPressedThisFrame && shift;
                commands.toggleHud = keyboard.backquoteKey.wasPressedThisFrame;
                commands.cancelRoute = keyboard.escapeKey.wasPressedThisFrame;
                commands.selectCombat = keyboard.digit1Key.wasPressedThisFrame;
                commands.selectFarming = keyboard.digit2Key.wasPressedThisFrame;
                commands.prevCrop = keyboard.qKey.wasPressedThisFrame;
                commands.nextCrop = keyboard.eKey.wasPressedThisFrame;
                commands.farmSecondary = keyboard.xKey.wasPressedThisFrame;
                commands.move.x = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1 : 0);
                commands.move.y = (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1 : 0);
                commands.run = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
                commands.shockwaveAtCursor = keyboard.fKey.wasPressedThisFrame;
                commands.toggleInventory = keyboard.tabKey.wasPressedThisFrame || keyboard.iKey.wasPressedThisFrame;
                ctrl = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
            }
            if (mouse != null)
            {
                Vector2 point = mouse.position.ReadValue();
                bool free = overHud == null || !overHud(point);
                if (free)
                    commands.cursor = point;
                bool leftPressed = free && mouse.leftButton.wasPressedThisFrame;
                commands.routeToCursor = leftPressed && ctrl;
                commands.fire = free && !ctrl && mouse.leftButton.isPressed;
                commands.farmPrimary = leftPressed && !ctrl && !shift;
                commands.interact = leftPressed && !ctrl;
                commands.farmSecondary |= leftPressed && !ctrl && shift;
                commands.shockwaveAtCursor |= free && mouse.middleButton.wasPressedThisFrame;
            }
            else
                commands.shockwaveAtCursor = false;
            return commands;
        }
    }
}
