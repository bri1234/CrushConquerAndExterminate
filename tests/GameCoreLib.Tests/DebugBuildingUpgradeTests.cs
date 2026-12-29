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

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies immediate, free building upgrades in debug-enabled matches.
/// </summary>
public sealed class DebugBuildingUpgradeTests
{
    /// <summary>
    /// Verifies all owned technology reaches the match limit without affecting an opponent.
    /// </summary>
    [Fact]
    public void DebugCommandUpgradesAllOwnedBuildingsWithoutCost()
    {
        LockstepGameState state = CreateState(debugMode: true);
        Building research = AddBuilding(state.Map, definitionId: 99, ownerId: 1, id: 1);
        Building factory = AddBuilding(state.Map, definitionId: 78, ownerId: 1, id: 2);
        Building weapons = AddBuilding(state.Map, definitionId: 81, ownerId: 1, id: 3);
        Building opponentFactory = AddBuilding(state.Map, definitionId: 78, ownerId: 2, id: 4);
        factory.RestoreUpgradeLevel(2);

        PlayerProductionState player = state.Production.Players[1];
        int initialResources = player.Resources;
        state.Production.StartBuildingUpgrade(
            new Guid("00000000-0000-0000-0000-000000000099"),
            player.PlayerId,
            research.Id,
            factory.Id);
        for (int tick = 0; tick < 10 && player.Resources == initialResources; tick++)
        {
            state.Production.AdvanceTick();
        }

        Assert.True(player.Resources < initialResources);

        GameCommand command = GameCommand.DebugUpgradeAllBuildings(
            playerId: 1,
            sequence: 1);
        Assert.True(state.IsCommandValid(command));

        state.ApplyTick(1, [command]);

        Assert.Equal(player.MaximumTechnologyLevel, research.UpgradeLevel);
        Assert.Equal(player.MaximumTechnologyLevel, factory.UpgradeLevel);
        Assert.Equal(player.MaximumTechnologyLevel, weapons.UpgradeLevel);
        Assert.Equal(0, opponentFactory.UpgradeLevel);
        Assert.Equal(initialResources, player.Resources);
        Assert.Empty(state.Production.Orders);
    }

    /// <summary>
    /// Verifies the unitless upgrade command is rejected unless debug mode is enabled.
    /// </summary>
    [Fact]
    public void DebugCommandRequiresDebugMode()
    {
        LockstepGameState state = CreateState(debugMode: false);

        Assert.False(state.IsCommandValid(GameCommand.DebugUpgradeAllBuildings(1, 1)));
    }

    /// <summary>
    /// Creates a two-player match whose maximum technology level is four.
    /// </summary>
    private static LockstepGameState CreateState(bool debugMode)
    {
        PlayerProductionState[] players =
        [
            new(1, GameSpriteFaction.Remnants, resources: 1234, maximumTechnologyLevel: 4),
            new(2, GameSpriteFaction.Ashborn, resources: 1234, maximumTechnologyLevel: 4),
        ];
        return LockstepGameState.CreateInitialState(players, randomSeed: 42, debugMode: debugMode);
    }

    /// <summary>
    /// Adds one operational building with a deterministic identifier.
    /// </summary>
    private static Building AddBuilding(GameMap map, int definitionId, int ownerId, byte id)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(
            FixedVector2.FromPixels(
                (5 + id) * MapTile.WidthInPixels,
                5 * MapTile.HeightInPixels),
            definition.MaximumHitPoints,
            ownerId,
            definition.Id,
            definition.SpriteId);
        building.RestorePersistentState(
            new Guid(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, id));
        map.AddEntity(building);
        return building;
    }
}
