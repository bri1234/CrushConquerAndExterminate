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

using GameCoreLib.Actions;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies deterministic identifiers and entity lookup boundaries during command execution.</summary>
public sealed class GameCommandExecutorTests
{
    /// <summary>Checks the complete construction identifier, including every reserved byte.</summary>
    [Theory]
    [InlineData(1, 0u, "00000001-0000-0000-c100-00000000007e")]
    [InlineData(2, 0x10203040u, "00000002-3040-1020-c100-00000000007e")]
    public void ConstructionSiteIdentifierHasCanonicalBytes(int playerId, uint sequence, string expected)
    {
        Assert.Equal(new Guid(expected), GameCommand.CreateConstructionSiteId(playerId, sequence));
    }

    /// <summary>Checks the complete identifier of an order created through a real production command.</summary>
    [Theory]
    [InlineData(1u, "00000001-0001-0000-0100-00000000005a")]
    [InlineData(0x10203040u, "00000001-3040-1020-0100-00000000005a")]
    public void ProductionOrderIdentifierHasCanonicalBytes(uint sequence, string expected)
    {
        var (state, executor, _, building) = CreateFixture();

        executor.ApplyCommand(GameCommand.StartProduct(1, sequence, building.Id, definitionId: 6));

        Assert.Equal(new Guid(expected), Assert.Single(state.Production.Orders).Id);
    }

    /// <summary>Preserves the required-entity failure for missing, mistyped, and foreign actors.</summary>
    [Theory]
    [InlineData(GameCommandKind.RepairBuilding)]
    [InlineData(GameCommandKind.RepairUnit)]
    [InlineData(GameCommandKind.EnterTransport)]
    [InlineData(GameCommandKind.AppendRouteWaypoint)]
    [InlineData(GameCommandKind.UnloadTransport)]
    [InlineData(GameCommandKind.RepairVehicle)]
    [InlineData(GameCommandKind.AssignTankerTarget)]
    [InlineData(GameCommandKind.DeployOilExtractor)]
    public void RequiredActorsRetainLookupFailures(GameCommandKind kind)
    {
        var (_, executor, vehicle, building) = CreateFixture();
        foreach (Guid id in new[] { Guid.Empty, building.Id })
        {
            Assert.Throws<InvalidOperationException>(() =>
                executor.ApplyCommand(CreateCommand(kind, id, building.Id)));
        }

        vehicle.OwnerId = 2;
        Assert.Throws<InvalidOperationException>(() =>
            executor.ApplyCommand(CreateCommand(kind, vehicle.Id, building.Id)));
    }

    /// <summary>Preserves required-target failures for absent identifiers and incompatible types.</summary>
    [Theory]
    [InlineData(GameCommandKind.RepairBuilding)]
    [InlineData(GameCommandKind.RepairVehicle)]
    [InlineData(GameCommandKind.RepairUnit)]
    [InlineData(GameCommandKind.EnterTransport)]
    [InlineData(GameCommandKind.AssignTankerTarget)]
    [InlineData(GameCommandKind.DeployOilExtractor)]
    public void RequiredTargetsRetainLookupFailures(GameCommandKind kind)
    {
        var (_, executor, vehicle, building) = CreateFixture();
        foreach (Guid? target in new Guid?[] { null, Guid.Empty })
        {
            Assert.Throws<InvalidOperationException>(() =>
                executor.ApplyCommand(CreateCommand(kind, vehicle.Id, target)));
        }

        // Unit repair accepts every entity family, so it has no incompatible target type.
        if (kind != GameCommandKind.RepairUnit)
        {
            Guid wrongType = kind == GameCommandKind.EnterTransport ? building.Id : vehicle.Id;
            Assert.Throws<InvalidOperationException>(() =>
                executor.ApplyCommand(CreateCommand(kind, vehicle.Id, wrongType)));
        }
    }

    /// <summary>Preserves command-specific invalid-data errors for missing, mistyped, or foreign actors.</summary>
    [Theory]
    [InlineData(GameCommandKind.Move, "A move command references a unit not owned by its player.")]
    [InlineData(GameCommandKind.StopMovement, "A stop command references a unit not owned by its player.")]
    [InlineData(GameCommandKind.SetProducerRallyPoint,
        "A gathering-point command references no owned unit-producing building.")]
    public void InvalidActorsRetainCommandSpecificErrors(GameCommandKind kind, string expectedMessage)
    {
        var (_, executor, vehicle, building) = CreateFixture();
        bool needsBuilding = kind == GameCommandKind.SetProducerRallyPoint;
        GameEntity actor = needsBuilding ? building : vehicle;
        Guid wrongType = needsBuilding ? vehicle.Id : building.Id;
        actor.OwnerId = 2;

        foreach (Guid id in new[] { Guid.Empty, wrongType, actor.Id })
        {
            InvalidDataException exception = Assert.Throws<InvalidDataException>(() =>
                executor.ApplyCommand(CreateCommand(kind, id)));
            Assert.Equal(expectedMessage, exception.Message);
        }
    }

    /// <summary>Ignores absent attack references while retaining attacks on an enemy entity.</summary>
    [Fact]
    public void AttackLookupRetainsIgnoredReferencesAndEnemyTargets()
    {
        var (_, executor, vehicle, building) = CreateFixture();
        FixedVector2 originalDestination = vehicle.Destination;
        executor.ApplyCommand(CreateCommand(GameCommandKind.Attack, Guid.Empty, building.Id));
        executor.ApplyCommand(CreateCommand(GameCommandKind.Attack, building.Id, vehicle.Id));
        executor.ApplyCommand(CreateCommand(GameCommandKind.Attack, vehicle.Id, Guid.Empty));
        vehicle.OwnerId = 2;
        executor.ApplyCommand(CreateCommand(GameCommandKind.Attack, vehicle.Id, building.Id));
        Assert.Null(vehicle.PendingActionKind);
        Assert.Equal(originalDestination, vehicle.Destination);

        vehicle.OwnerId = 1;
        building.OwnerId = 2;
        executor.ApplyCommand(CreateCommand(GameCommandKind.Attack, vehicle.Id, building.Id));
        Assert.Equal(UnitActionKind.Attack, vehicle.PendingActionKind);
        Assert.Equal(building.Id, vehicle.TargetEntityId);
        Assert.Equal(building.Position, vehicle.Destination);
    }

    /// <summary>Creates an owned command payload without running the separate validation layer.</summary>
    private static GameCommand CreateCommand(GameCommandKind kind, Guid actorId, Guid? targetId = null) =>
        new(1, 1, kind, actorId, FixedVector2.FromPixels(240, 240),
            definitionId: 0, targetEntityId: targetId, quantity: 1);

    /// <summary>Creates indexed actors and the production system used by the executor.</summary>
    private static (LockstepGameState State, GameCommandExecutor Executor, Vehicle Vehicle, Building Building)
        CreateFixture()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 42);
        var vehicle = new Vehicle(FixedVector2.FromPixels(100, 100), 100, 1, 51, 237);
        vehicle.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000051"));
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(75);
        var building = new Building(FixedVector2.FromPixels(320, 320),
            definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId);
        building.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000075"));
        state.Map.AddEntity(vehicle);
        state.Map.AddEntity(building);
        return (state, new GameCommandExecutor(state.Map, state.Production, state.Match), vehicle, building);
    }
}
