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
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies deterministic multiplayer building-recycling commands.
/// </summary>
public sealed class BuildingRecyclingCommandTests
{
    /// <summary>
    /// Runs reverse construction from an operational building until it disappears.
    /// </summary>
    [Fact]
    public void CommandRecyclesOwnedBuildingUntilItDisappears()
    {
        (LockstepGameState state, StructureEntity structure) = CreateOperationalBuilding();
        GameCommand command = GameCommand.RecycleBuilding(1, 1, structure.Id);
        int duration = BuildingDefinitionCatalog.Get(structure.DefinitionId).ConstructionDurationTicks;

        Assert.True(state.IsCommandValid(command));
        state.ApplyTick(1, [command]);

        Assert.Equal(StructureState.Recycling, structure.State);
        Assert.True(structure.ConstructionProgress < Fixed64.FromRaw(Fixed64.OneRaw));
        Assert.True(structure.HitPoints < structure.MaximumHitPoints);
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        StructureEntity restoredStructure = Assert.Single(
            restored.Map.Entities.OfType<StructureEntity>(),
            candidate => candidate.Id == structure.Id);
        Assert.Equal(75, structure.RecyclingRefund);
        Assert.Equal(structure.RecyclingRefund, restoredStructure.RecyclingRefund);

        for (int tick = 2; tick < duration; tick++)
        {
            state.ApplyTick(tick, []);
            restored.ApplyTick(tick, []);
        }

        Assert.Equal(5000, state.Production.Players[1].Resources);
        Assert.Contains(structure, state.Map.Entities);

        state.ApplyTick(duration, []);
        restored.ApplyTick(duration, []);

        Assert.DoesNotContain(structure, state.Map.Entities);
        Assert.Equal(5075, state.Production.Players[1].Resources);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Rejects foreign, already recycling, and non-canonical recycling commands.
    /// </summary>
    [Fact]
    public void CommandRequiresOwnedAvailableBuildingAndCanonicalPayload()
    {
        (LockstepGameState state, StructureEntity structure) = CreateOperationalBuilding();

        Assert.False(state.IsCommandValid(GameCommand.RecycleBuilding(2, 1, structure.Id)));

        var nonCanonical = new GameCommand(
            playerId: 1,
            sequence: 2,
            GameCommandKind.RecycleBuilding,
            structure.Id,
            FixedVector2.FromPixels(1, 0),
            definitionId: structure.DefinitionId,
            targetEntityId: Guid.NewGuid(),
            quantity: 1);
        Assert.False(state.IsCommandValid(nonCanonical));

        structure.EnterState(StructureState.Recycling, Fixed64.FromRaw(Fixed64.OneRaw));
        Assert.False(state.IsCommandValid(GameCommand.RecycleBuilding(1, 3, structure.Id)));
    }

    /// <summary>
    /// Starts reverse construction at a construction site's current partial progress.
    /// </summary>
    [Fact]
    public void CommandRecyclesPartiallyConstructedBuildingFromCurrentProgress()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 42);
        state.AttachGameplayMap(new GameMap(12, 12));
        var system = new BuildingSystem(state.Map);
        StructureEntity structure = system.StartDirectConstruction(
            Guid.NewGuid(),
            definitionId: 116,
            FixedVector2.FromPixels(
                4 * MapTile.WidthInPixels,
                4 * MapTile.HeightInPixels),
            ownerId: 1);
        int duration = BuildingDefinitionCatalog.Get(structure.DefinitionId).ConstructionDurationTicks;
        for (int tick = 0; tick < duration / 2; tick++)
        {
            system.AdvanceTick();
        }

        Fixed64 partialProgress = structure.ConstructionProgress;
        int partialHitPoints = structure.HitPoints;
        GameCommand command = GameCommand.RecycleBuilding(1, 1, structure.Id);
        Assert.True(state.IsCommandValid(command));

        state.ApplyTick(1, [command]);

        Assert.Equal(StructureState.Recycling, structure.State);
        Assert.True(structure.ConstructionProgress < partialProgress);
        Assert.True(structure.HitPoints < partialHitPoints);
        for (int tick = 2; tick <= duration / 2; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.DoesNotContain(structure, state.Map.Entities);
    }

    /// <summary>
    /// Cancels a production-managed construction order when its site starts recycling.
    /// </summary>
    [Fact]
    public void CommandDetachesAndCancelsActiveConstructionOrder()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 42);
        state.AttachGameplayMap(new GameMap(12, 12));
        StructureEntity headquarters = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(72),
            FixedVector2.FromPixels(
                2 * MapTile.WidthInPixels,
                2 * MapTile.HeightInPixels),
            ownerId: 1);
        state.Map.AddEntity(headquarters);
        Guid siteId = Guid.NewGuid();
        state.Production.StartProduct(
            Guid.NewGuid(),
            playerId: 1,
            headquarters.Id,
            productDefinitionId: 75,
            quantity: 1,
            placementPosition: FixedVector2.FromPixels(
                5 * MapTile.WidthInPixels,
                2 * MapTile.HeightInPixels),
            constructionSiteId: siteId);
        StructureEntity site = Assert.Single(
            state.Map.Entities.OfType<StructureEntity>(),
            structure => structure.Id == siteId);

        while (state.Production.Players[1].Resources == 5000 && state.CurrentTick < 20)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.True(site.IsProductionManaged);
        Assert.True(site.ConstructionProgress > Fixed64.Zero);
        Assert.True(state.Production.Players[1].Resources < 5000);

        GameCommand command = GameCommand.RecycleBuilding(1, 1, site.Id);
        Assert.True(state.IsCommandValid(command));
        state.ApplyTick(state.CurrentTick + 1, [command]);

        Assert.Equal(StructureState.Recycling, site.State);
        Assert.False(site.IsProductionManaged);
        Assert.Empty(state.Production.Orders);
        Assert.Equal(5000, state.Production.Players[1].Resources);

        int remainingTicks = BuildingDefinitionCatalog.Get(site.DefinitionId).ConstructionDurationTicks;
        while (state.Map.Entities.Contains(site) && remainingTicks-- > 0)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
        }

        Assert.DoesNotContain(site, state.Map.Entities);
        Assert.Equal(5000, state.Production.Players[1].Resources);
    }

    /// <summary>Reduces the credit in proportion to damage using the fixed-point rounding.</summary>
    [Fact]
    public void DamagedBuildingCreditsReducedValueAfterRecyclingFinishes()
    {
        (LockstepGameState state, StructureEntity structure) = CreateOperationalBuilding();
        var buildings = new BuildingSystem(state.Map);
        buildings.ApplyDamage(structure.Id, structure.MaximumHitPoints / 2);
        int duration = BuildingDefinitionCatalog.Get(structure.DefinitionId).ConstructionDurationTicks;

        state.ApplyTick(1, [GameCommand.RecycleBuilding(1, 1, structure.Id)]);

        Assert.Equal(37, structure.RecyclingRefund);
        Assert.Equal(5000, state.Production.Players[1].Resources);
        for (int tick = 2; tick <= duration; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.Equal(5037, state.Production.Players[1].Resources);
    }

    /// <summary>
    /// Uses mobile source prices for deployed-only buildings and deducts free power-station tankers.
    /// </summary>
    /// <param name="definitionId">The operational building definition.</param>
    /// <param name="expectedRefund">The expected full-health credit.</param>
    [Theory]
    [InlineData(87, 750)]
    [InlineData(84, 750)]
    public void RefundCalculatorHandlesOriginalBuildingPriceSpecialCases(
        int definitionId,
        int expectedRefund)
    {
        StructureEntity structure = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(definitionId),
            FixedVector2.Zero,
            ownerId: 1);

        Assert.Equal(expectedRefund, BuildingRecyclingRefundCalculator.Calculate(structure));
    }

    /// <summary>
    /// Creates a lockstep state containing one intact operational wall.
    /// </summary>
    /// <returns>The state and its owned operational structure.</returns>
    private static (LockstepGameState State, StructureEntity Structure) CreateOperationalBuilding()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 42);
        state.AttachGameplayMap(new GameMap(12, 12));
        var system = new BuildingSystem(state.Map);
        StructureEntity structure = system.StartDirectConstruction(
            new Guid("00000000-0000-0000-0000-000000000116"),
            definitionId: 116,
            FixedVector2.FromPixels(
                4 * MapTile.WidthInPixels,
                4 * MapTile.HeightInPixels),
            ownerId: 1);
        int constructionDuration = BuildingDefinitionCatalog.Get(
            structure.DefinitionId).ConstructionDurationTicks;
        for (int tick = 0; tick < constructionDuration; tick++)
        {
            system.AdvanceTick();
        }

        return (state, structure);
    }
}
