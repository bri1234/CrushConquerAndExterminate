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
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies research-building lookup and the Insert key edge used by the match hotkey.
/// </summary>
public sealed class ResearchBuildingHotkeyTests
{
    /// <summary>
    /// Finds each faction-specific research-building definition for its owner.
    /// </summary>
    [Theory]
    [InlineData(99)]
    [InlineData(100)]
    [InlineData(101)]
    public void FindsFactionResearchBuilding(int definitionId)
    {
        Building researchBuilding = CreateBuilding(definitionId, ownerId: 1);

        Assert.Same(
            researchBuilding,
            MultiplayerGameController.FindResearchBuilding([researchBuilding], ownerId: 1));
    }

    /// <summary>
    /// Ignores research buildings belonging to another player.
    /// </summary>
    [Fact]
    public void IgnoresForeignResearchBuilding()
    {
        Building researchBuilding = CreateBuilding(99, ownerId: 2);

        Assert.Null(MultiplayerGameController.FindResearchBuilding([researchBuilding], ownerId: 1));
    }

    /// <summary>
    /// Ignores a destroyed research building.
    /// </summary>
    [Fact]
    public void IgnoresDestroyedResearchBuilding()
    {
        Building researchBuilding = CreateBuilding(99, ownerId: 1);
        researchBuilding.ApplyDamage(researchBuilding.MaximumHitPoints);

        Assert.Null(MultiplayerGameController.FindResearchBuilding([researchBuilding], ownerId: 1));
    }

    /// <summary>
    /// Treats a newly pressed Insert key as a single hotkey event.
    /// </summary>
    [Fact]
    public void InsertIsHandledOnlyOnNewPress()
    {
        var firstPress = new KeyboardEdge(
            new KeyboardState(Keys.Insert),
            new KeyboardState());
        var heldPress = new KeyboardEdge(
            new KeyboardState(Keys.Insert),
            new KeyboardState(Keys.Insert));

        Assert.True(firstPress.IsNewPress(Keys.Insert));
        Assert.False(heldPress.IsNewPress(Keys.Insert));
    }

    /// <summary>
    /// Creates a building from the requested stable definition.
    /// </summary>
    /// <param name="definitionId">The research-building definition identifier.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <returns>The created building.</returns>
    private static Building CreateBuilding(int definitionId, int ownerId)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        return new Building(
            FixedVector2.FromPixels(32, 32),
            definition.MaximumHitPoints,
            ownerId,
            definition.Id,
            definition.SpriteId);
    }
}
