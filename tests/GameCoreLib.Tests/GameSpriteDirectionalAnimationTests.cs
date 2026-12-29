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

using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies directional animation bank behavior.
/// </summary>
public sealed class GameSpriteDirectionalAnimationTests
{
    /// <summary>
    /// Preserves unavailable source slots as null values.
    /// </summary>
    [Fact]
    public void AnalysisImportPreservesNullSlots()
    {
        int?[] slots = [null, null, null, null, null, null, 1, null, null, null, 2, null, null, null, null, null];
        var bank = new GameSpriteDirectionalAnimationBank(
            GameSpriteDirectionalAnimationState.Parked,
            slots);

        Assert.Null(bank.GetAnimationIndex(0x00));
        Assert.Equal(1, bank.GetAnimationIndex(0x60));
        Assert.Equal(2, bank.GetAnimationIndex(0xA0));
    }

    /// <summary>Applies the exact boundary rounding formulas.</summary>
    [Fact]
    public void DirectionBanksRoundAnglesAtOriginalBoundaries()
    {
        var bank8 = new GameSpriteDirectionalAnimationBank(
            GameSpriteDirectionalAnimationState.Move,
            Enumerable.Range(0, 8).Select(index => (int?)index));
        var bank16 = new GameSpriteDirectionalAnimationBank(
            GameSpriteDirectionalAnimationState.IdleOrTurn,
            Enumerable.Range(0, 16).Select(index => (int?)index));

        Assert.Equal(0, bank8.GetAnimationIndex(0x0F));
        Assert.Equal(1, bank8.GetAnimationIndex(0x10));
        Assert.Equal(0, bank16.GetAnimationIndex(0x07));
        Assert.Equal(1, bank16.GetAnimationIndex(0x08));
        Assert.Equal(0, bank16.GetAnimationIndex(0xF8));
    }
}
