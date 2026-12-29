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

using GameApp.Networking;
using GameCoreLib.Actions;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies command identity, ordering, and current-state checks at the player facade boundary.</summary>
public sealed class LocalMatchCommandsTests
{
    /// <summary>Submits resolved tower orders through the same facade as mobile attacks.</summary>
    /// <param name="groundAttack">Whether to target a point instead of an enemy.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TowerActionsBecomeAttackCommands(bool groundAttack)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 7);
        var tower = (Tower)StructureFactory.Create(BuildingDefinitionCatalog.Get(103),
            FixedVector2.FromPixels(160, 160), ownerId: 1);
        var enemy = new Infantry(FixedVector2.FromPixels(352, 160), 100, 2, 6,
            UnitDefinitionCatalog.Get(6).SpriteId);
        state.Map.AddEntity(tower);
        state.Map.AddEntity(enemy);
        var submitted = new List<GameCommand>();
        var commands = new MatchCommands(new LocalMatchCommands(() => state, submitted.Add), playerId: 1);
        UnitActionTarget? action = groundAttack
            ? UnitActionTargetResolver.ResolveGroundAttack([tower], 1, enemy.Position)
            : UnitActionTargetResolver.Resolve([tower], 1, enemy);

        commands.SubmitUnitAction(Assert.IsType<UnitActionTarget>(action));

        GameCommand expected = groundAttack
            ? GameCommand.AttackGround(1, 1, tower.Id, enemy.Position)
            : GameCommand.Attack(1, 1, tower.Id, enemy.Id);
        Assert.Equal(expected, Assert.Single(submitted));
    }

    /// <summary>Shares the next sequence between construction identifiers and a subsequent movement group.</summary>
    [Fact]
    public void ConstructionAndGroupMovementUseOneSequenceAcrossFacadeHandles()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 7);
        var submitted = new List<GameCommand>();
        var local = new LocalMatchCommands(() => state, submitted.Add);
        var first = new MatchCommands(local, playerId: 2);
        var second = new MatchCommands(local, playerId: 2);
        ProductionDefinition building = ProductionDefinitionCatalog.All.First(product => product.RequiresPlacement);
        Guid producerId = Guid.NewGuid();
        var position = FixedVector2.FromPixels(320, 320);
        UnitMoveTarget[] targets = Enumerable.Range(0, 8)
            .Select(index => new UnitMoveTarget(Guid.NewGuid(), FixedVector2.FromPixels(320 + index * 32, 320)))
            .ToArray();

        first.SubmitProduct(producerId, building.DefinitionId, position);
        second.SubmitMoves(targets);

        Assert.Equal(GameCommand.StartProduct(
            2, 1, producerId, building.DefinitionId, 1, position,
            GameCommand.CreateConstructionSiteId(2, 1)), submitted[0]);
        Assert.Equal(targets.Select(target => target.UnitId), submitted.Skip(1).Select(command => command.UnitId));
        Assert.Equal(Enumerable.Range(1, 9).Select(value => (uint)value), submitted.Select(command => command.Sequence));
        Assert.All(submitted.Skip(1), command => Assert.Equal(2u, command.MovementGroupId));
    }

    /// <summary>Orders stop commands by entity identity independently of selection enumeration order.</summary>
    [Fact]
    public void MovementStopsAreDeterministicallyOrdered()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 7);
        var submitted = new List<GameCommand>();
        var commands = new MatchCommands(new LocalMatchCommands(() => state, submitted.Add), playerId: 1);
        Guid first = new("00000000-0000-0000-0000-000000000001");
        Guid second = new("00000000-0000-0000-0000-000000000002");

        commands.SubmitMovementStops([second, first]);

        Assert.Equal(new[] { GameCommand.StopMovement(1, 1, first), GameCommand.StopMovement(1, 2, second) }, submitted);
    }

    /// <summary>Carries the queue actions of the sidebar in the canonical shape of the simulation.</summary>
    [Fact]
    public void SidebarQueueActionsBecomeCanonicalCommands()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 7);
        var submitted = new List<GameCommand>();
        var commands = new MatchCommands(new LocalMatchCommands(() => state, submitted.Add), playerId: 1);
        Guid producerId = new("00000000-0000-0000-0000-000000000001");
        Guid orderId = new("00000000-0000-0000-0000-000000000002");

        commands.SubmitContinuousProduct(producerId, productDefinitionId: 6);
        commands.SubmitContinuousPrototypeProduct(producerId, designSlot: 3);
        commands.SubmitProductionCancel(orderId);

        Assert.Equal(new[]
        {
            GameCommand.StartProduct(1, 1, producerId, 6, ProductionSystem.ContinuousProductionCount),
            GameCommand.StartPrototypeProduct(1, 2, producerId, 3, ProductionSystem.ContinuousProductionCount),
            GameCommand.CancelProduction(1, 3, orderId),
        }, submitted);
    }

    /// <summary>Stays silent while no match is running.</summary>
    [Fact]
    public void SidebarQueueActionsNeedARunningMatch()
    {
        var submitted = new List<GameCommand>();
        var commands = new MatchCommands(new LocalMatchCommands(() => null, submitted.Add), playerId: 1);

        commands.SubmitContinuousProduct(Guid.NewGuid(), productDefinitionId: 6);
        commands.SubmitContinuousPrototypeProduct(Guid.NewGuid(), designSlot: 0);
        commands.SubmitProductionCancel(Guid.NewGuid());

        Assert.Empty(submitted);
    }

    /// <summary>Reads state replacements and leaves the sequence untouched while commands are unavailable.</summary>
    [Fact]
    public void ExistingFacadeUsesCurrentStateAndDebugMode()
    {
        LockstepGameState? state = null;
        var submitted = new List<GameCommand>();
        var commands = new MatchCommands(new LocalMatchCommands(() => state, submitted.Add), playerId: 1);
        Guid unitId = Guid.NewGuid();

        commands.SubmitMovementStops([unitId]);
        state = LockstepGameState.CreateInitialState(2, randomSeed: 7);
        commands.SubmitDebugBuildingUpgrades();
        Assert.Empty(submitted);

        commands.SubmitMovementStops([unitId]);
        state = LockstepGameState.CreateInitialState(2, randomSeed: 7, debugMode: true);
        commands.SubmitDebugBuildingUpgrades();

        Assert.Equal(new[]
        {
            GameCommand.StopMovement(1, 1, unitId),
            GameCommand.DebugUpgradeAllBuildings(1, 2),
        }, submitted);
    }
}
