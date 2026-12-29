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
/// Verifies modifier-selected unit deployment in debug-enabled lockstep matches.
/// </summary>
public sealed class DebugUnitSpawnTests
{
    /// <summary>
    /// Verifies all eight variant indices select different definitions while retaining the basic unit first.
    /// </summary>
    [Theory]
    [InlineData(ProductionProductKind.Infantry, 6)]
    [InlineData(ProductionProductKind.Vehicle, 51)]
    [InlineData(ProductionProductKind.Aircraft, 124)]
    public void ModifierVariantsAreDistinct(ProductionProductKind kind, int basicDefinitionId)
    {
        int[] definitionIds = Enumerable.Range(0, DebugUnitSpawnCatalog.VariantCount)
            .Select(index => DebugUnitSpawnCatalog.GetProduct(
                GameSpriteFaction.Remnants,
                kind,
                index).DefinitionId)
            .ToArray();

        Assert.Equal(basicDefinitionId, definitionIds[0]);
        Assert.Equal(DebugUnitSpawnCatalog.VariantCount, definitionIds.Distinct().Count());
    }

    /// <summary>
    /// Verifies Shift and Control together address the first cross-faction aircraft variant.
    /// </summary>
    [Fact]
    public void ShiftControlSelectsAnotherAircraft()
    {
        ProductionDefinition product = DebugUnitSpawnCatalog.GetProduct(
            GameSpriteFaction.Remnants,
            ProductionProductKind.Aircraft,
            variantIndex: 3);

        Assert.Equal(125, product.DefinitionId);
        Assert.Equal(GameSpriteFaction.Ashborn, product.Faction);
    }

    /// <summary>
    /// Verifies a valid debug command immediately deploys a unit without economy side effects.
    /// </summary>
    [Theory]
    [InlineData(75, 6, typeof(Infantry))]
    [InlineData(78, 51, typeof(Vehicle))]
    [InlineData(78, 124, typeof(Aircraft))]
    public void DebugCommandDeploysCompletedUnit(
        int producerDefinitionId,
        int unitDefinitionId,
        Type expectedType)
    {
        LockstepGameState state = CreateState(debugMode: true);
        Building producer = AddBuilding(state.Map, producerDefinitionId, ownerId: 1);
        int resources = state.Production.Players[1].Resources;
        GameCommand command = GameCommand.DebugSpawnUnit(
            playerId: 1,
            sequence: 1,
            producer.Id,
            unitDefinitionId);

        Assert.True(state.IsCommandValid(command));
        state.ApplyTick(1, [command]);

        MobileEntity unit = Assert.Single(state.Map.Entities.OfType<MobileEntity>());
        Assert.IsType(expectedType, unit);
        Assert.Equal(unitDefinitionId, unit.DefinitionId);
        Assert.Equal(1, unit.OwnerId);
        Assert.Equal(resources, state.Production.Players[1].Resources);
        Assert.Empty(state.Production.Orders);
    }

    /// <summary>
    /// Verifies debug deployment is rejected outside debug mode and for an incompatible producer.
    /// </summary>
    [Fact]
    public void DebugCommandRequiresDebugModeAndMatchingProducer()
    {
        LockstepGameState normalState = CreateState(debugMode: false);
        Building normalBarracks = AddBuilding(normalState.Map, 75, ownerId: 1);
        Assert.False(normalState.IsCommandValid(
            GameCommand.DebugSpawnUnit(1, 1, normalBarracks.Id, definitionId: 6)));

        LockstepGameState debugState = CreateState(debugMode: true);
        Building debugBarracks = AddBuilding(debugState.Map, 75, ownerId: 1);
        Assert.False(debugState.IsCommandValid(
            GameCommand.DebugSpawnUnit(1, 1, debugBarracks.Id, definitionId: 124)));
    }

    /// <summary>
    /// Verifies the canonical snapshot retains the debug command permission.
    /// </summary>
    [Fact]
    public void DebugModeRoundTripsInSnapshot()
    {
        LockstepGameState source = CreateState(debugMode: true);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(source));

        Assert.True(restored.DebugMode);
        Assert.Equal(GameStateHasher.Compute(source), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Creates one deterministic Remnants state with the requested debug permission.
    /// </summary>
    private static LockstepGameState CreateState(bool debugMode)
    {
        PlayerProductionState player = new(
            playerId: 1,
            GameSpriteFaction.Remnants,
            resources: 1234);
        return LockstepGameState.CreateInitialState(
            [player],
            randomSeed: 42,
            debugMode: debugMode);
    }

    /// <summary>
    /// Adds one operational production building away from the map boundary.
    /// </summary>
    private static Building AddBuilding(GameMap map, int definitionId, int ownerId)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(
            FixedVector2.FromPixels(
                5 * MapTile.WidthInPixels,
                5 * MapTile.HeightInPixels),
            definition.MaximumHitPoints,
            ownerId,
            definition.Id,
            definition.SpriteId);
        building.RestorePersistentState(
            new Guid(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)definitionId));
        map.AddEntity(building);
        return building;
    }
}
