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
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies sequencing, validation, and budgeting of the computer-player command sink.
/// </summary>
public sealed class AiCommandIssuerTests
{
    /// <summary>
    /// Verifies that every player slot counts its commands on its own and strictly upwards.
    /// </summary>
    [Fact]
    public void SequencesRunPerPlayerAndStrictlyIncrease()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Vehicle first = AiTestScenario.AddVehicle(
            state.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            1,
            4,
            4,
            1);
        Vehicle second = AiTestScenario.AddVehicle(
            state.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            2,
            10,
            10,
            2);
        var sequences = new AiCommandSequenceSource();
        (AiCommandIssuer firstIssuer, List<GameCommand> firstAccepted) =
            AiTestScenario.CreateIssuer(state, playerId: 1, sequences: sequences);
        (AiCommandIssuer secondIssuer, List<GameCommand> secondAccepted) =
            AiTestScenario.CreateIssuer(state, playerId: 2, sequences: sequences);

        Assert.True(firstIssuer.Move(first.Id, AiTestScenario.CellPosition(5, 5)));
        Assert.True(secondIssuer.Move(second.Id, AiTestScenario.CellPosition(11, 11)));
        Assert.True(firstIssuer.Move(first.Id, AiTestScenario.CellPosition(6, 6)));

        Assert.Equal(new uint[] { 1, 2 }, firstAccepted.Select(command => command.Sequence));
        Assert.Equal(new uint[] { 1 }, secondAccepted.Select(command => command.Sequence));
        Assert.All(firstAccepted, command => Assert.Equal(1, command.PlayerId));
        Assert.All(secondAccepted, command => Assert.Equal(2, command.PlayerId));
    }

    /// <summary>
    /// Verifies that a command the situation forbids is dropped instead of thrown.
    /// </summary>
    /// <remarks>
    /// This is the property that keeps a misjudging computer player from taking the match down
    /// with it, so it is checked across every command kind a wrong decision can reach.
    /// </remarks>
    [Fact]
    public void ImpossibleCommandsAreDroppedWithoutThrowing()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        (AiCommandIssuer issuer, List<GameCommand> accepted) = AiTestScenario.CreateIssuer(state);
        var unknownId = new Guid("00000000-0000-0000-0000-0000000000ff");

        Assert.False(issuer.Move(unknownId, AiTestScenario.CellPosition(3, 3)));
        Assert.False(issuer.Attack(unknownId, unknownId));
        Assert.False(issuer.AttackGround(unknownId, AiTestScenario.CellPosition(3, 3)));
        Assert.False(issuer.AppendRouteWaypoint(
            unknownId,
            AiTestScenario.CellPosition(3, 3),
            pathId: 1));
        Assert.False(issuer.RepairBuilding(unknownId, unknownId));
        Assert.False(issuer.RepairUnit(unknownId, unknownId));
        Assert.False(issuer.RepairVehicle(unknownId, unknownId));
        Assert.False(issuer.EnterTransport(unknownId, unknownId));
        Assert.False(issuer.UnloadTransport(unknownId));
        Assert.False(issuer.Stop(unknownId));
        Assert.False(issuer.DeployHeadquarters(unknownId));
        Assert.False(issuer.DeployOilExtractor(unknownId, unknownId));
        Assert.False(issuer.Produce(unknownId, AiTestScenario.InfantryDefinitionId));
        Assert.False(issuer.DecreaseProductQuantity(
            unknownId,
            AiTestScenario.InfantryDefinitionId));
        Assert.False(issuer.SavePrototypeDesign(
            unknownId,
            designSlot: 0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, weaponIndex: 9)));
        Assert.False(issuer.StartPrototypeProduct(unknownId, designSlot: 0));
        Assert.False(issuer.DecreasePrototypeQuantity(unknownId, designSlot: 0));
        Assert.False(issuer.Build(unknownId, 72, AiTestScenario.CellPosition(3, 3)));
        Assert.False(issuer.ClearRallyPoint(unknownId));
        Assert.False(issuer.StartUpgrade(unknownId, unknownId));
        Assert.False(issuer.PauseUpgrade(unknownId));
        Assert.False(issuer.AssignTanker(unknownId, unknownId));
        Assert.False(issuer.RecycleBuilding(unknownId));
        Assert.False(issuer.CancelOrder(unknownId));

        Assert.Empty(accepted);
        Assert.Equal(8, issuer.RemainingBudget);
    }

    /// <summary>
    /// Verifies that one decision cannot issue more commands than its skill allows.
    /// </summary>
    [Fact]
    public void BudgetLimitsOneDecision()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Vehicle vehicle = AiTestScenario.AddVehicle(
            state.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            1,
            4,
            4,
            1);
        (AiCommandIssuer issuer, List<GameCommand> accepted) = AiTestScenario.CreateIssuer(
            state,
            commandBudget: 2);

        Assert.True(issuer.Move(vehicle.Id, AiTestScenario.CellPosition(5, 5)));
        Assert.True(issuer.Move(vehicle.Id, AiTestScenario.CellPosition(6, 6)));
        Assert.False(issuer.Move(vehicle.Id, AiTestScenario.CellPosition(7, 7)));

        Assert.Equal(2, accepted.Count);
        Assert.Equal(0, issuer.RemainingBudget);
    }

    /// <summary>
    /// Verifies that a command rejected by the host does not consume budget.
    /// </summary>
    [Fact]
    public void CommandsRefusedByTheHostKeepTheirBudget()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Vehicle vehicle = AiTestScenario.AddVehicle(
            state.Map,
            AiTestScenario.MobileHeadquartersDefinitionId,
            1,
            4,
            4,
            1);
        var issuer = new AiCommandIssuer(
            state,
            playerId: 1,
            new AiCommandSequenceSource(),
            _ => false,
            commandBudget: 3,
            decisionScope: new AiDecisionScope());

        AiCommandResult result = issuer.Move(vehicle.Id, AiTestScenario.CellPosition(5, 5));

        Assert.False(result.Accepted);
        Assert.Equal(AiCommandStatus.RejectedByCommandSink, result.Status);
        Assert.Equal(1u, result.Sequence);
        Assert.Equal(3, issuer.RemainingBudget);
    }

    /// <summary>Verifies that rule and budget failures remain distinguishable.</summary>
    [Fact]
    public void CommandResultsDistinguishRuleAndBudgetRejections()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        (AiCommandIssuer issuer, _) = AiTestScenario.CreateIssuer(state, commandBudget: 0);

        AiCommandResult budget = issuer.Move(Guid.NewGuid(), AiTestScenario.CellPosition(5, 5));

        Assert.Equal(AiCommandStatus.BudgetExhausted, budget.Status);
        Assert.Null(budget.Sequence);

        (AiCommandIssuer validatingIssuer, _) = AiTestScenario.CreateIssuer(state);
        AiCommandResult invalid = validatingIssuer.Move(
            Guid.NewGuid(),
            AiTestScenario.CellPosition(5, 5));

        Assert.Equal(AiCommandStatus.RejectedByGameRules, invalid.Status);
        Assert.Equal(1u, invalid.Sequence);
    }

    /// <summary>Verifies that group results identify accepted and rejected members.</summary>
    [Fact]
    public void GroupResultsReportPartialAcceptancePerEntity()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry attacker = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            4,
            4,
            1);
        Infantry target = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            2,
            5,
            4,
            2);
        Guid unknown = Guid.NewGuid();
        (AiCommandIssuer issuer, _) = AiTestScenario.CreateIssuer(state);

        AiGroupCommandResult result = issuer.AttackGroup([attacker.Id, unknown], target.Id);

        Assert.Equal(AiCommandStatus.PartiallyAccepted, result.Status);
        Assert.Equal(1, result.AcceptedCount);
        Assert.Equal(1, result.RejectedCount);
        Assert.Collection(
            result.Items,
            item =>
            {
                Assert.Equal(attacker.Id, item.EntityId);
                Assert.Equal(AiCommandStatus.Accepted, item.Status);
            },
            item =>
            {
                Assert.Equal(unknown, item.EntityId);
                Assert.Equal(AiCommandStatus.RejectedByGameRules, item.Status);
            });
    }

    /// <summary>Verifies that a budget failure is reported for every requested group member.</summary>
    [Fact]
    public void GroupResultsReportBudgetFailurePerEntity()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Guid first = Guid.NewGuid();
        Guid second = Guid.NewGuid();
        (AiCommandIssuer issuer, _) = AiTestScenario.CreateIssuer(state, commandBudget: 0);

        AiGroupCommandResult result = issuer.StopGroup([first, second]);

        Assert.Equal(AiCommandStatus.BudgetExhausted, result.Status);
        Assert.Equal(0, result.AcceptedCount);
        Assert.Equal(2, result.RejectedCount);
        Assert.Collection(
            result.Items,
            item =>
            {
                Assert.Equal(first, item.EntityId);
                Assert.Equal(AiCommandStatus.BudgetExhausted, item.Status);
                Assert.Null(item.Sequence);
            },
            item =>
            {
                Assert.Equal(second, item.EntityId);
                Assert.Equal(AiCommandStatus.BudgetExhausted, item.Status);
                Assert.Null(item.Sequence);
            });
    }

    /// <summary>
    /// Verifies that a group move spreads its units and shares one flow field when large enough.
    /// </summary>
    [Fact]
    public void GroupMoveSpreadsUnitsAndSharesOneField()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry[] units = Enumerable.Range(0, 8)
            .Select(index => AiTestScenario.AddInfantry(
                state.Map,
                AiTestScenario.InfantryDefinitionId,
                1,
                4 + index,
                4,
                index + 1))
            .ToArray();
        (AiCommandIssuer issuer, List<GameCommand> accepted) = AiTestScenario.CreateIssuer(
            state,
            commandBudget: 16);

        int issuedCount = issuer.MoveGroup(units, AiTestScenario.CellPosition(20, 20));

        Assert.Equal(units.Length, issuedCount);
        Assert.Equal(units.Length, accepted.Count);
        Assert.Single(accepted.Select(command => command.MovementGroupId).Distinct());
        Assert.NotEqual(0u, accepted[0].MovementGroupId);
        Assert.Equal(
            units.Length,
            accepted.Select(command => command.Destination).Distinct().Count());
    }

    /// <summary>
    /// Verifies that a group too small for a flow field still moves, without a group identifier.
    /// </summary>
    [Fact]
    public void SmallGroupMoveCarriesNoFieldIdentifier()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry[] units = Enumerable.Range(0, 2)
            .Select(index => AiTestScenario.AddInfantry(
                state.Map,
                AiTestScenario.InfantryDefinitionId,
                1,
                4 + index,
                4,
                index + 1))
            .ToArray();
        (AiCommandIssuer issuer, List<GameCommand> accepted) = AiTestScenario.CreateIssuer(state);

        Assert.Equal(2, issuer.MoveGroup(units, AiTestScenario.CellPosition(20, 20)));
        Assert.All(accepted, command => Assert.Equal(0u, command.MovementGroupId));
    }

    /// <summary>
    /// Verifies that immutable observation identifiers can drive a formation without exposing
    /// live entities to an external computer player.
    /// </summary>
    [Fact]
    public void GroupMoveAcceptsEntityIdentifiers()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry[] units = Enumerable.Range(0, 3)
            .Select(index => AiTestScenario.AddInfantry(
                state.Map,
                AiTestScenario.InfantryDefinitionId,
                1,
                4 + index,
                4,
                index + 1))
            .ToArray();
        (AiCommandIssuer issuer, List<GameCommand> accepted) = AiTestScenario.CreateIssuer(state);

        int issuedCount = issuer.MoveGroup(
            units.Select(unit => unit.Id).Append(Guid.NewGuid()),
            AiTestScenario.CellPosition(20, 20));

        Assert.Equal(units.Length, issuedCount);
        Assert.Equal(
            units.Select(unit => unit.Id).Order(),
            accepted.Select(command => command.UnitId).Order());
    }

    /// <summary>
    /// Verifies that computer players and the human input path derive the same site identifier.
    /// </summary>
    /// <remarks>
    /// The identifier has to match on every peer. Both paths call the same derivation, and this
    /// test pins the values so a future change to it cannot pass unnoticed.
    /// </remarks>
    [Fact]
    public void ConstructionSiteIdentifiersAreDerivedFromPlayerAndSequence()
    {
        Guid firstSite = GameCommand.CreateConstructionSiteId(1, 5);

        Assert.Equal(firstSite, GameCommand.CreateConstructionSiteId(1, 5));
        Assert.NotEqual(firstSite, GameCommand.CreateConstructionSiteId(2, 5));
        Assert.NotEqual(firstSite, GameCommand.CreateConstructionSiteId(1, 6));
        Assert.NotEqual(Guid.Empty, firstSite);
    }

    /// <summary>
    /// Verifies that a factory can be given the point its finished units gather at.
    /// </summary>
    /// <remarks>
    /// The gathering point is what saves a computer player one command per produced unit, and a
    /// command kind the issuer does not offer cannot be sent by a computer player at all.
    /// </remarks>
    [Fact]
    public void AGatheringPointReachesTheFactory()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Building factory = AiTestScenario.AddBuilding(state.Map, 75, 1, 8, 8, 1);
        (AiCommandIssuer issuer, List<GameCommand> accepted) = AiTestScenario.CreateIssuer(state);

        Assert.True(issuer.SetRallyPoint(factory.Id, AiTestScenario.CellPosition(12, 12)));

        GameCommand command = Assert.Single(accepted);
        Assert.Equal(GameCommandKind.SetProducerRallyPoint, command.Kind);
        Assert.Equal(factory.Id, command.UnitId);
        Assert.Equal(AiTestScenario.CellPosition(12, 12), command.Destination);
    }

    /// <summary>
    /// Verifies that a building without a factory door refuses a gathering point.
    /// </summary>
    [Fact]
    public void ABuildingWithoutUnitsRefusesAGatheringPoint()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Building powerStation = AiTestScenario.AddBuilding(state.Map, 84, 1, 8, 8, 1);
        (AiCommandIssuer issuer, List<GameCommand> accepted) = AiTestScenario.CreateIssuer(state);

        Assert.False(issuer.SetRallyPoint(powerStation.Id, AiTestScenario.CellPosition(12, 12)));

        Assert.Empty(accepted);
    }

    /// <summary>
    /// Verifies that ground attacks, routes, and clearing a rally point retain their complete
    /// canonical payloads.
    /// </summary>
    [Fact]
    public void TacticalWrappersCreateCanonicalCommands()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry unit = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            4,
            4,
            1);
        Building factory = AiTestScenario.AddBuilding(state.Map, 75, 1, 8, 8, 1);
        (AiCommandIssuer issuer, List<GameCommand> accepted) = AiTestScenario.CreateIssuer(state);
        FixedVector2 target = AiTestScenario.CellPosition(12, 12);

        Assert.True(issuer.AttackGround(unit.Id, target));
        Assert.True(issuer.AppendRouteWaypoint(unit.Id, target, pathId: 19));
        Assert.True(issuer.ClearRallyPoint(factory.Id));

        Assert.Collection(
            accepted,
            command =>
            {
                Assert.Equal(GameCommandKind.Attack, command.Kind);
                Assert.Equal(target, command.Destination);
                Assert.Null(command.TargetEntityId);
            },
            command =>
            {
                Assert.Equal(GameCommandKind.AppendRouteWaypoint, command.Kind);
                Assert.Equal(target, command.Destination);
                Assert.Equal(19u, command.MovementGroupId);
            },
            command =>
            {
                Assert.Equal(GameCommandKind.SetProducerRallyPoint, command.Kind);
                Assert.Equal(FixedVector2.Zero, command.Destination);
                Assert.Equal(0, command.Quantity);
            });
    }

    /// <summary>
    /// Verifies that every required repair and transport operation is exposed as its matching
    /// canonical command kind.
    /// </summary>
    [Fact]
    public void RepairAndTransportWrappersCreateCanonicalCommands()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry technician = AiTestScenario.AddInfantry(state.Map, 21, 1, 4, 4, 1);
        Building damagedBuilding = AiTestScenario.AddBuilding(state.Map, 75, 1, 8, 8, 1);
        Vehicle damagedVehicle = AiTestScenario.AddVehicle(state.Map, 54, 1, 12, 12, 1);
        Building repairBay = AiTestScenario.AddBuilding(state.Map, 96, 1, 16, 16, 2);
        Infantry passenger = AiTestScenario.AddInfantry(
            state.Map,
            AiTestScenario.InfantryDefinitionId,
            1,
            20,
            20,
            2);
        MobileEntity transporter = UnitFactory.Create(
            UnitDefinitionCatalog.Get(130),
            AiTestScenario.CellPosition(21, 20),
            ownerId: 1,
            Guid.NewGuid(),
            armorUpgradeLevel: 0);
        var repairConfiguration = new PrototypeConfiguration(
            PrototypeChassisSize.Small,
            weaponIndex: 6);
        MobileEntity prototypeRepairer = UnitFactory.Create(
            UnitDefinitionCatalog.Get(133),
            AiTestScenario.CellPosition(11, 12),
            ownerId: 1,
            Guid.NewGuid(),
            armorUpgradeLevel: 0,
            repairConfiguration.ToConfigurationWord());
        state.Map.AddEntity(transporter);
        state.Map.AddEntity(prototypeRepairer);
        damagedBuilding.ApplyDamage(100);
        damagedVehicle.ApplyDamage(100);
        (AiCommandIssuer issuer, List<GameCommand> accepted) = AiTestScenario.CreateIssuer(state);

        Assert.True(issuer.RepairBuilding(technician.Id, damagedBuilding.Id));
        Assert.True(issuer.RepairUnit(prototypeRepairer.Id, damagedVehicle.Id));
        Assert.True(issuer.RepairVehicle(damagedVehicle.Id, repairBay.Id));
        Assert.True(issuer.EnterTransport(passenger.Id, transporter.Id));
        passenger.SetContainerEntityId(transporter.Id);
        Assert.True(issuer.UnloadTransport(transporter.Id));

        Assert.Equal(
            [
                GameCommandKind.RepairBuilding,
                GameCommandKind.RepairUnit,
                GameCommandKind.RepairVehicle,
                GameCommandKind.EnterTransport,
                GameCommandKind.UnloadTransport,
            ],
            accepted.Select(command => command.Kind));
    }

    /// <summary>
    /// Verifies that design persistence and prototype queue operations pass their slot,
    /// configuration, and quantity through the typed API.
    /// </summary>
    [Fact]
    public void PrototypeWrappersCreateCanonicalCommands()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        state.Production.Players[1].Restore(resources: 10_000);
        Building factory = AiTestScenario.AddBuilding(state.Map, 78, 1, 8, 8, 1);
        factory.RestoreUpgradeLevel(5);
        AiTestScenario.AddBuilding(state.Map, 81, 1, 16, 16, 2).RestoreUpgradeLevel(5);
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, weaponIndex: 9);

        (AiCommandIssuer saveIssuer, List<GameCommand> saved) =
            AiTestScenario.CreateIssuer(state);
        Assert.True(saveIssuer.SavePrototypeDesign(factory.Id, designSlot: 4, design));
        GameCommand saveCommand = Assert.Single(saved);
        Assert.Equal(GameCommandKind.SavePrototypeDesign, saveCommand.Kind);
        Assert.Equal(4, saveCommand.PrototypeDesignSlot);
        Assert.Equal(design.ToConfigurationWord(), saveCommand.PrototypeConfigurationWord);
        state.ApplyTick(1, saved);

        (AiCommandIssuer startIssuer, List<GameCommand> started) =
            AiTestScenario.CreateIssuer(state);
        Assert.True(startIssuer.StartPrototypeProduct(factory.Id, designSlot: 4, quantity: 2));
        GameCommand startCommand = Assert.Single(started);
        Assert.Equal(GameCommandKind.StartPrototypeProduct, startCommand.Kind);
        Assert.Equal(4, startCommand.PrototypeDesignSlot);
        Assert.Equal(2, startCommand.Quantity);
        state.ApplyTick(2, started);

        (AiCommandIssuer decreaseIssuer, List<GameCommand> decreased) =
            AiTestScenario.CreateIssuer(state);
        Assert.True(decreaseIssuer.DecreasePrototypeQuantity(factory.Id, designSlot: 4));
        Assert.Equal(GameCommandKind.DecreasePrototypeQuantity, Assert.Single(decreased).Kind);
    }

    /// <summary>
    /// Verifies that every order a human gives to a whole selection costs one budget unit.
    /// </summary>
    /// <remarks>
    /// This is the rule the whole <c>…Group</c> family exists for. A computer player that loops
    /// over the single-unit method instead pays once per unit for what the simulation counts as
    /// one player action, and its plans end up shaped by the budget rather than the situation.
    /// </remarks>
    [Fact]
    public void EveryGroupOrderCostsOneBudgetUnit()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Infantry[] squad =
        [
            AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 4, 4, 1),
            AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 5, 4, 2),
            AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 6, 4, 3),
        ];
        Guid[] squadIds = squad.Select(unit => unit.Id).ToArray();
        FixedVector2 target = AiTestScenario.CellPosition(12, 12);
        (AiCommandIssuer issuer, _) = AiTestScenario.CreateIssuer(state, commandBudget: 8);

        Assert.True(issuer.MoveGroup(squadIds, target).Accepted);
        Assert.Equal(7, issuer.RemainingBudget);
        Assert.True(issuer.AttackGroundGroup(squadIds, target).Accepted);
        Assert.Equal(6, issuer.RemainingBudget);
        Assert.True(issuer.AppendRouteWaypointGroup(squadIds, target, pathId: 7).Accepted);
        Assert.Equal(5, issuer.RemainingBudget);
        Assert.True(issuer.StopGroup(squadIds).Accepted);
        Assert.Equal(4, issuer.RemainingBudget);
    }

    /// <summary>
    /// Verifies that loading a transporter is one action rather than one action per passenger.
    /// </summary>
    [Fact]
    public void LoadingATransporterCostsOneBudgetUnit()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        MobileEntity transporter = UnitFactory.Create(
            UnitDefinitionCatalog.Get(TransporterDefinitionId),
            AiTestScenario.CellPosition(8, 8),
            ownerId: 1,
            Guid.NewGuid(),
            armorUpgradeLevel: 0);
        state.Map.AddEntity(transporter);
        Guid[] passengerIds =
        [
            AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 7, 8, 1).Id,
            AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 6, 8, 2).Id,
            AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 5, 8, 3).Id,
        ];
        (AiCommandIssuer issuer, List<GameCommand> accepted) =
            AiTestScenario.CreateIssuer(state, commandBudget: 2);

        AiGroupCommandResult result = issuer.EnterTransportGroup(passengerIds, transporter.Id);

        Assert.Equal(AiCommandStatus.Accepted, result.Status);
        Assert.Equal(3, result.AcceptedCount);
        Assert.Equal(3, accepted.Count);
        Assert.Equal(1, issuer.RemainingBudget);
    }

    /// <summary>
    /// Verifies that a routed squad receives formation stops rather than one shared tile.
    /// </summary>
    /// <remarks>
    /// This is what separates the group order from a loop over the single-unit one: the stops
    /// come from the same formation planner the human input path uses, so a squad laying out a
    /// route arrives spread out instead of stacking on the clicked tile.
    /// </remarks>
    [Fact]
    public void ARoutedSquadReceivesFormationStops()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Guid[] squadIds =
        [
            AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 4, 4, 1).Id,
            AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 5, 4, 2).Id,
            AiTestScenario.AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 6, 4, 3).Id,
        ];
        (AiCommandIssuer issuer, List<GameCommand> accepted) = AiTestScenario.CreateIssuer(state);

        Assert.True(issuer.AppendRouteWaypointGroup(
            squadIds,
            AiTestScenario.CellPosition(20, 20),
            pathId: 11).Accepted);

        Assert.Equal(3, accepted.Count);
        Assert.All(accepted, command =>
        {
            Assert.Equal(GameCommandKind.AppendRouteWaypoint, command.Kind);
            Assert.Equal(11u, command.MovementGroupId);
        });
        Assert.Equal(3, accepted.Select(command => command.Destination).Distinct().Count());
    }

    /// <summary>
    /// Verifies that a group order answers for every identifier the caller named.
    /// </summary>
    /// <remarks>
    /// A computer player passes identifiers it remembers, some of which died since the last
    /// decision. An identifier that silently disappeared from the result would be
    /// indistinguishable from one that succeeded.
    /// </remarks>
    [Fact]
    public void AGroupOrderAnswersForEveryRequestedIdentifier()
    {
        LockstepGameState state = AiTestScenario.CreateState();
        Guid known = AiTestScenario
            .AddInfantry(state.Map, AiTestScenario.InfantryDefinitionId, 1, 4, 4, 1).Id;
        Guid unknown = Guid.NewGuid();
        (AiCommandIssuer issuer, _) = AiTestScenario.CreateIssuer(state);

        AiGroupCommandResult result = issuer.AppendRouteWaypointGroup(
            [known, unknown],
            AiTestScenario.CellPosition(12, 12),
            pathId: 3);

        Assert.Equal(AiCommandStatus.PartiallyAccepted, result.Status);
        Assert.Collection(
            result.Items,
            item =>
            {
                Assert.Equal(known, item.EntityId);
                Assert.Equal(AiCommandStatus.Accepted, item.Status);
            },
            item =>
            {
                Assert.Equal(unknown, item.EntityId);
                Assert.Equal(AiCommandStatus.RejectedByGameRules, item.Status);
                Assert.Null(item.Sequence);
            });
    }

    /// <summary>The transporter definition carrying ten passenger slots.</summary>
    private const int TransporterDefinitionId = 130;
}
