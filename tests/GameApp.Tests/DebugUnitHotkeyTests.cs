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

using GameApp.Multiplayer;
using GameApp.UI;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the modifier bit mask used by the debug unit hotkeys.
/// </summary>
public sealed class DebugUnitHotkeyTests
{
    /// <summary>
    /// Verifies every Shift, Control, and Alt combination maps to its distinct three-bit value.
    /// </summary>
    [Theory]
    [MemberData(nameof(ModifierCombinations))]
    public void ModifierCombinationsMapToVariant(Keys[] modifiers, int expectedVariant)
    {
        var keyboard = new KeyboardEdge(
            new KeyboardState(modifiers),
            new KeyboardState());

        Assert.Equal(expectedVariant, MatchScreenController.GetDebugUnitVariant(keyboard));
    }

    /// <summary>
    /// Provides every debug modifier combination and its expected bit mask.
    /// </summary>
    public static TheoryData<Keys[], int> ModifierCombinations => new()
    {
        { [], 0 },
        { [Keys.LeftShift], 1 },
        { [Keys.LeftControl], 2 },
        { [Keys.LeftShift, Keys.LeftControl], 3 },
        { [Keys.LeftAlt], 4 },
        { [Keys.LeftShift, Keys.LeftAlt], 5 },
        { [Keys.LeftControl, Keys.LeftAlt], 6 },
        { [Keys.LeftShift, Keys.LeftControl, Keys.LeftAlt], 7 },
    };
}
