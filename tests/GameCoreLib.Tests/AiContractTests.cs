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

using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Holds the AI contract to the promises several independently written computer players rely on.
/// </summary>
/// <remarks>
/// Every rule a computer player must answer from a definition identifier exists twice: once on the
/// living object the simulation works with, and once on the definition an immutable observation
/// carries. These tests assert that the two never disagree, for every definition in the catalogs
/// rather than for a sample, because a bot that reads the wrong one fails silently.
/// </remarks>
public sealed class AiContractTests
{
    /// <summary>Verifies that the repair-bay rule is the same on both sides.</summary>
    /// <remarks>
    /// Towers, walls, and barriers are their own entity kinds and never produce or repair, so the
    /// comparison covers the regular buildings the two rules can disagree about.
    /// </remarks>
    [Fact]
    public void RepairBayRuleAgreesForEveryBuildingDefinition()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        int index = 1;
        foreach (BuildingDefinition definition in BuildingDefinitionCatalog.All
            .Where(definition => definition.Family == BuildingFamily.Normal))
        {
            Building building = AiTestScenario.AddBuilding(
                state.Map,
                definition.Id,
                ownerId: 1,
                column: 2,
                row: 2,
                entityIndex: index++);
            Assert.Equal(definition.IsRepairBay, building.IsRepairBay);
            Assert.Equal(definition.ProducesMobileUnits, building.ProducesMobileUnits);
            state.Map.RemoveEntities(entity => entity.Id == building.Id);
        }
    }

    /// <summary>Verifies that sight range resolves identically from a definition and an entity.</summary>
    /// <remarks>
    /// The radar assembly and the upgraded weapons building are the two cases where sight is not
    /// the plain combat-definition value, and they are exactly the cases a computer player would
    /// otherwise get wrong.
    /// </remarks>
    [Fact]
    public void SightRangeAgreesForEveryUnitDefinition()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        int index = 1;
        foreach (UnitDefinition definition in UnitDefinitionCatalog.All)
        {
            if (definition.Kind is not (ProductionProductKind.Infantry
                or ProductionProductKind.Vehicle))
            {
                continue;
            }

            MobileEntity unit = definition.Kind == ProductionProductKind.Infantry
                ? AiTestScenario.AddInfantry(state.Map, definition.DefinitionId, 1, 2, 2, index++)
                : AiTestScenario.AddVehicle(state.Map, definition.DefinitionId, 1, 2, 2, index++);
            Assert.Equal(
                SightRangeResolver.GetSightRangeInTiles(unit),
                SightRangeResolver.GetSightRangeInTiles(
                    definition.DefinitionId,
                    unit.PrototypeConfigurationWord,
                    upgradeLevel: 0));
            state.Map.RemoveEntities(entity => entity.Id == unit.Id);
        }
    }

    /// <summary>Verifies that the tanker pairing is answerable from definitions alone.</summary>
    [Fact]
    public void TankerPairingIsDerivableFromDefinitions()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Vehicle tanker = AiTestScenario.AddVehicle(
            state.Map,
            AiTestScenario.TankerDefinitionId,
            ownerId: 1,
            column: 2,
            row: 2,
            entityIndex: 1);
        Assert.True(tanker.IsTanker);

        BuildingDefinition[] targets = BuildingDefinitionCatalog.All
            .Where(definition => AiEconomy.IsTankerTarget(tanker.DefinitionId, definition.Id))
            .ToArray();

        Assert.Equal(2, targets.Length);
        Assert.Contains(targets, definition => definition.RequiresOilPatch);
        Assert.Contains(targets, definition => definition.AcceptsOilDeliveries);
    }

    /// <summary>Verifies that every reason a product can be blocked reaches a computer player.</summary>
    /// <remarks>
    /// The block reason is the oracle a general computer player derives prerequisites from, so a
    /// value it can never observe is a branch of its planner that can never run. The two reasons
    /// not covered here need a running match rather than a prepared state: an occupied producer
    /// reports <see cref="ProductionBlockReason.ProducerUnavailable"/>, and a definition at its
    /// count limit reports <see cref="ProductionBlockReason.BuildingCountLimitReached"/>.
    /// </remarks>
    [Fact]
    public void EveryBlockReasonIsObservable()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            [
                new PlayerProductionState(
                    1,
                    GameSpriteFaction.Remnants,
                    resources: 10000,
                    maximumTechnologyLevel: 1),
                new PlayerProductionState(2, GameSpriteFaction.Ashborn, resources: 10000),
            ],
            randomSeed: 42);
        AiWorldView world = AiTestScenario.CreateWorldView(state, playerId: 1);

        Assert.Equal(
            ProductionBlockReason.WrongFaction,
            world.Evaluate(productDefinitionId: -1).BlockReason);
        Assert.Equal(
            ProductionBlockReason.WrongFaction,
            world.Evaluate(FindProduct(GameSpriteFaction.Ashborn, 0).DefinitionId).BlockReason);
        Assert.Equal(
            ProductionBlockReason.MatchTechnologyLimit,
            world.Evaluate(FindProduct(GameSpriteFaction.Remnants, 2).DefinitionId).BlockReason);
        Assert.Equal(
            ProductionBlockReason.ProducerMissing,
            world.Evaluate(FindProduct(GameSpriteFaction.Remnants, 0).DefinitionId).BlockReason);
    }

    /// <summary>Verifies that an eligible producer is reported once the building stands.</summary>
    [Fact]
    public void AnEligibleProducerIsReportedWithoutTheLiveMap()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        ProductionDefinition product = FindProduct(GameSpriteFaction.Remnants, 0);
        AiTestScenario.AddBuilding(
            state.Map,
            product.ProducerDefinitionId,
            ownerId: 1,
            column: 6,
            row: 6,
            entityIndex: 1);
        state.ApplyTick(1, []);
        AiWorldView world = AiTestScenario.CreateWorldView(state, playerId: 1);

        Assert.Equal(
            ProductionBlockReason.None,
            world.Evaluate(product.DefinitionId).BlockReason);
        Assert.Equal(
            product.ProducerDefinitionId,
            Assert.Single(world.FindProducers(product.DefinitionId)).DefinitionId);
    }

    /// <summary>Finds one product of a faction at a required upgrade level.</summary>
    /// <param name="faction">The faction whose catalog is searched.</param>
    /// <param name="requiredUpgradeLevel">The upgrade level the product demands.</param>
    /// <returns>The first matching product, ordered by identifier.</returns>
    private static ProductionDefinition FindProduct(
        GameSpriteFaction faction,
        int requiredUpgradeLevel) =>
        ProductionDefinitionCatalog.All
            .Where(product =>
                product.Faction == faction &&
                product.RequiredUpgradeLevel == requiredUpgradeLevel)
            .OrderBy(product => product.DefinitionId)
            .First();

    /// <summary>Verifies that a group order costs one budget unit however many units it moves.</summary>
    /// <remarks>
    /// This is the rule that keeps a computer player from planning around its budget instead of
    /// around the situation: a squad order is one player action and is charged as one.
    /// </remarks>
    [Fact]
    public void GroupOrderCostsOneBudgetUnit()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Guid[] unitIds = Enumerable.Range(1, 12)
            .Select(index => AiTestScenario.AddInfantry(
                state.Map,
                AiTestScenario.InfantryDefinitionId,
                ownerId: 1,
                column: 4 + index,
                row: 4,
                entityIndex: index).Id)
            .ToArray();
        (AiCommandIssuer issuer, List<GameCommand> accepted) =
            AiTestScenario.CreateIssuer(state, commandBudget: 2);

        int moved = issuer.MoveGroup(unitIds, AiTestScenario.CellPosition(20, 20));

        Assert.Equal(unitIds.Length, moved);
        Assert.Equal(unitIds.Length, accepted.Count);
        Assert.Equal(1, issuer.RemainingBudget);
    }

    /// <summary>Verifies that a single order still costs one budget unit.</summary>
    [Fact]
    public void SingleOrderCostsOneBudgetUnit()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry unit = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 1,
            column: 5,
            row: 5,
            entityIndex: 1);
        (AiCommandIssuer issuer, _) = AiTestScenario.CreateIssuer(state, commandBudget: 2);

        Assert.True(issuer.Move(unit.Id, AiTestScenario.CellPosition(20, 20)));
        Assert.Equal(1, issuer.RemainingBudget);
    }

    /// <summary>Verifies that a group order the simulation rejects costs nothing.</summary>
    /// <remarks>
    /// A misclick costs a human no action either. Charging for a batch in which nothing was
    /// accepted would let an unreachable order drain a decision that still had work to do.
    /// </remarks>
    [Fact]
    public void RejectedGroupOrderCostsNoBudget()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        (AiCommandIssuer issuer, List<GameCommand> accepted) =
            AiTestScenario.CreateIssuer(state, commandBudget: 4);

        int stopped = issuer.StopGroup([Guid.NewGuid(), Guid.NewGuid()]);

        Assert.Equal(0, stopped);
        Assert.Empty(accepted);
        Assert.Equal(4, issuer.RemainingBudget);
    }

    /// <summary>Verifies that an exhausted budget blocks a group order entirely.</summary>
    [Fact]
    public void ExhaustedBudgetBlocksAGroupOrder()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry unit = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            ownerId: 1,
            column: 5,
            row: 5,
            entityIndex: 1);
        (AiCommandIssuer issuer, List<GameCommand> accepted) =
            AiTestScenario.CreateIssuer(state, commandBudget: 1);

        Assert.True(issuer.Move(unit.Id, AiTestScenario.CellPosition(20, 20)));
        Assert.Equal(0, issuer.MoveGroup([unit.Id], AiTestScenario.CellPosition(21, 21)));
        Assert.Single(accepted);
    }

    /// <summary>Verifies that the tanker rule is answerable before a tanker exists.</summary>
    /// <remarks>
    /// A computer player has to recognise the tanker among its producible products in order to
    /// build the first one, and the observation flag cannot answer that. The definition-level
    /// predicate therefore has to agree with the living vehicle for every unit definition, not
    /// merely for the one faction a test happens to pick.
    /// </remarks>
    [Fact]
    public void TheTankerRuleAgreesForEveryUnitDefinition()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        int index = 1;
        int tankerCount = 0;
        foreach (UnitDefinition definition in UnitDefinitionCatalog.All
            .Where(definition => definition.Kind == ProductionProductKind.Vehicle))
        {
            Vehicle vehicle = AiTestScenario.AddVehicle(
                state.Map,
                definition.DefinitionId,
                ownerId: 1,
                column: 2,
                row: 2,
                entityIndex: index++);
            Assert.Equal(vehicle.IsTanker, AiEconomy.IsTanker(definition.DefinitionId));
            tankerCount += vehicle.IsTanker ? 1 : 0;
            state.Map.RemoveEntities(entity => entity.Id == vehicle.Id);
        }

        Assert.Equal(3, tankerCount);
    }

    /// <summary>Verifies that a route's throughput is computable from the contract alone.</summary>
    /// <remarks>
    /// Deriving how many tankers a route needs, rather than fixing the number, requires the tank
    /// size and the docking rate. Both are simulation constants a computer player must not
    /// restate, so the contract republishes the simulation's own values.
    /// </remarks>
    [Fact]
    public void TheOilRouteConstantsMatchTheSimulation()
    {
        Assert.Equal(Vehicle.MaximumTankerContent, AiEconomy.MaximumTankerLoad);
        Assert.True(AiEconomy.OilLoadingPerSecond > 0);
        Assert.True(AiEconomy.MaximumTankerLoad > AiEconomy.OilLoadingPerSecond);
    }

    /// <summary>Verifies that the repair-prototype rule is the same on both sides.</summary>
    [Fact]
    public void TheRepairPrototypeRuleAgreesForEveryUnitDefinition()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        int index = 1;
        foreach (UnitDefinition definition in UnitDefinitionCatalog.All
            .Where(definition => definition.Kind is ProductionProductKind.Infantry
                or ProductionProductKind.Vehicle))
        {
            MobileEntity unit = definition.Kind == ProductionProductKind.Infantry
                ? AiTestScenario.AddInfantry(state.Map, definition.DefinitionId, 1, 2, 2, index++)
                : AiTestScenario.AddVehicle(state.Map, definition.DefinitionId, 1, 2, 2, index++);
            Assert.Equal(
                PrototypeRepairSystem.IsRepairer(unit),
                PrototypeRepairSystem.IsRepairer(
                    definition.DefinitionId,
                    unit.PrototypeConfigurationWord));
            state.Map.RemoveEntities(entity => entity.Id == unit.Id);
        }
    }

    /// <summary>
    /// Verifies that a cell converted to a position and back is the cell it started as.
    /// </summary>
    /// <remarks>
    /// A computer player scores candidates on a grid and then has to name a world position in a
    /// command. Without an exact inverse it would place a building or send a squad one tile away
    /// from the tile it decided on, which no test of the decision itself would catch.
    /// </remarks>
    [Fact]
    public void ACellSurvivesTheRoundTripThroughAWorldPosition()
    {
        for (int row = 0; row < 8; row++)
        {
            for (int column = 0; column < 8; column++)
            {
                var cell = new Point(column, row);
                FixedVector2 position = AiGeometry.GetPosition(cell);

                Assert.Equal(cell, AiGeometry.GetCell(position));
                Assert.Equal(cell, AiGeometry.GetTile(position));
            }
        }
    }

    /// <summary>
    /// Verifies that an infantry unit in the upper left quadrant of the map's corner tile, which
    /// stands a quarter tile beyond the map edge, belongs to that corner tile.
    /// </summary>
    /// <remarks>
    /// A squad that searched the corner of a map crashed its computer player, because resolving
    /// the negative position threw.
    /// </remarks>
    [Fact]
    public void AnInfantryQuadrantBeyondTheMapEdgeBelongsToTheCornerTile()
    {
        FixedVector2 position = UnitSubCell.GetWorldPosition(Point.Zero, slot: 0);

        Assert.True(position.X.RawValue < 0 && position.Y.RawValue < 0);
        Assert.Equal(Point.Zero, AiGeometry.GetTile(position));
        Assert.Equal(Point.Zero, AiGeometry.GetCell(position));
    }

    /// <summary>
    /// Verifies that a unit footprint is anchored the way the simulation anchors it.
    /// </summary>
    /// <remarks>
    /// The anchor sits inside the footprint rather than at its corner, so a computer player
    /// stamping footprints onto a grid of its own shifts every one of them by a tile if it
    /// assumes otherwise.
    /// </remarks>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AUnitFootprintIsAnchoredLikeTheSimulationAnchorsIt(int sizeInTiles)
    {
        var anchor = new Point(10, 10);

        Rectangle bounds = AiGeometry.GetFootprintBounds(anchor, sizeInTiles);

        Assert.Equal(sizeInTiles, bounds.Width);
        Assert.Equal(sizeInTiles, bounds.Height);
        Assert.True(bounds.Contains(anchor));
        Assert.Equal(anchor.X - sizeInTiles / 2, bounds.Left);
        Assert.Equal(anchor.Y - sizeInTiles / 2, bounds.Top);
    }
}
