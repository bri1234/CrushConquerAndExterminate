/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace GameApp.Application;

/// <summary>Tracks edge transitions between completed frames, including recovery frames.</summary>
internal sealed class ApplicationInput
{
    internal MouseState PreviousMouse { get; private set; }
    private KeyboardState _previousKeyboard;
    private GamePadState _previousPad;

    /// <summary>Compares a keyboard sample with the last completed frame.</summary>
    internal KeyboardEdge KeysSinceLastFrame(KeyboardState keyboard) => new(keyboard, _previousKeyboard);

    /// <summary>Tests the gamepad back button once per press.</summary>
    internal bool BackPressed(GamePadState pad) =>
        pad.Buttons.Back == ButtonState.Pressed && _previousPad.Buttons.Back == ButtonState.Released;

    /// <summary>Tests the primary button once per press.</summary>
    internal bool LeftClicked(MouseState mouse) =>
        mouse.LeftButton == ButtonState.Pressed && PreviousMouse.LeftButton == ButtonState.Released;

    /// <summary>Tests the secondary button once per press.</summary>
    internal bool RightClicked(MouseState mouse) =>
        mouse.RightButton == ButtonState.Pressed && PreviousMouse.RightButton == ButtonState.Released;

    /// <summary>Stores input only after all frame consumers have seen the previous samples.</summary>
    internal void Remember(MouseState mouse, KeyboardState keyboard, GamePadState pad)
    {
        PreviousMouse = mouse;
        _previousKeyboard = keyboard;
        _previousPad = pad;
    }

    /// <summary>Consumes held buttons after a failed frame.</summary>
    internal void CaptureCurrentInputState() =>
        Remember(Mouse.GetState(), Keyboard.GetState(), GamePad.GetState(PlayerIndex.One));
}
