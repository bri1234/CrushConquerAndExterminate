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
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies that lobby rules determine the active entities in a multiplayer map.
/// </summary>
public sealed class MultiplayerMapRulesTests
{
    /// <summary>
    /// Excludes the outer two tile rows and columns from the visible world bounds.
    /// </summary>
    [Fact]
    public void VisibleWorldBoundsExcludeTwoTileBorder()
    {
        var level = new GameLevel(new GameMap(10, 8));

        Rectangle bounds = MultiplayerMapRules.GetVisibleWorldBounds(level);

        Assert.Equal(new Rectangle(64, 64, 192, 128), bounds);
    }

    /// <summary>
    /// Removes technology bunkers while retaining unrelated map entities when bunkers are disabled.
    /// </summary>
    [Fact]
    public void DisabledBunkersAreRemovedFromActiveMap()
    {
        GameLevel level = CreateLevelWithBunkerAndOilPatch();

        MultiplayerMapRules.ApplyTechBunkerRule(level, bunkersEnabled: false);

        Assert.DoesNotContain(level.Map.Entities, static entity => entity is TechBunker);
        Assert.Contains(level.Map.Entities, static entity => entity is OilPatch);
    }

    /// <summary>
    /// Retains technology bunkers in the active map when the lobby option is enabled.
    /// </summary>
    [Fact]
    public void EnabledBunkersRemainInActiveMap()
    {
        GameLevel level = CreateLevelWithBunkerAndOilPatch();

        MultiplayerMapRules.ApplyTechBunkerRule(level, bunkersEnabled: true);

        Assert.Contains(level.Map.Entities, static entity => entity is TechBunker);
        Assert.Contains(level.Map.Entities, static entity => entity is OilPatch);
    }

    /// <summary>
    /// Creates a minimal level containing one optional bunker and one unrelated entity.
    /// </summary>
    /// <returns>The populated level.</returns>
    private static GameLevel CreateLevelWithBunkerAndOilPatch()
    {
        var level = new GameLevel(new GameMap(1, 1));
        level.Map.AddEntity(new TechBunker(FixedVector2.Zero, 0, 252));
        level.Map.AddEntity(new OilPatch(FixedVector2.Zero, 0, 16));
        return level;
    }
}
