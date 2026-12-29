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
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies that the three air transports load and unload on the ground.
/// </summary>
public sealed class AirTransportTests
{
    /// <summary>The Remnants transport aircraft.</summary>
    private const int TransportAircraftDefinitionId = 130;

    /// <summary>The Remnants fighter, which carries nobody.</summary>
    private const int FighterDefinitionId = 124;

    /// <summary>The Remnants machine gunner, which takes one place.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The number of ticks every flight in this suite is given to finish.</summary>
    private const int FlightTickBudget = 400;

    /// <summary>
    /// Verifies the capacity of the air transports against the definition table.
    /// </summary>
    /// <param name="definitionId">The air-transport definition.</param>
    [Theory]
    [InlineData(130)]
    [InlineData(131)]
    [InlineData(132)]
    public void AirTransportsOfferTenPlaces(int definitionId)
    {
        var map = CreateMap();
        MobileEntity transport = AddUnit(map, definitionId, 10, 10);

        Assert.Equal(10, TransportSystem.GetCapacity(transport));
        Assert.Equal(10, TransportSystem.GetFreeCapacity(map, transport));
    }

    /// <summary>
    /// Verifies that an aircraft without a transport definition still carries nobody.
    /// </summary>
    [Fact]
    public void OtherAircraftOfferNoPlaces()
    {
        var map = CreateMap();
        MobileEntity fighter = AddUnit(map, FighterDefinitionId, 10, 10);

        Assert.Equal(0, TransportSystem.GetCapacity(fighter));
    }

    /// <summary>
    /// Verifies that pointing a selection at an air transport is answered as a boarding order.
    /// </summary>
    [Fact]
    public void ClickingAnAirTransportOrdersBoarding()
    {
        var map = CreateMap();
        MobileEntity transport = AddUnit(map, TransportAircraftDefinitionId, 10, 10);
        MobileEntity passenger = AddUnit(map, GunnerDefinitionId, 14, 10);

        UnitActionTarget? action = UnitActionTargetResolver.Resolve(
            [passenger],
            localPlayerId: 1,
            transport,
            match: null,
            map);

        Assert.Equal(UnitActionKind.EnterTransport, action?.Kind);
        Assert.Equal(transport.Id, action?.TargetEntityId);
        Assert.Equal([passenger.Id], action?.ActorIds);
    }

    /// <summary>
    /// Verifies that nobody boards an air transport while it is off the ground.
    /// </summary>
    [Fact]
    public void PassengerDoesNotBoardAnAirborneAirTransport()
    {
        LockstepGameState state = CreateState();
        Aircraft transport = AddAirTransport(state.Map, 10, 10);
        MobileEntity passenger = AddUnit(state.Map, GunnerDefinitionId, 11, 13);

        state.ApplyTick(1, [new GameCommand(1, 1, transport.Id, CellPosition(24, 10))]);
        for (int tick = 2; tick <= FlightTickBudget && !transport.IsAirborne; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Assert.True(transport.IsAirborne);
        int boardingTick = state.CurrentTick + 1;
        state.ApplyTick(
            boardingTick,
            [GameCommand.EnterTransport(1, 2, passenger.Id, transport.Id)]);
        for (int tick = boardingTick + 1; tick <= boardingTick + 30; tick++)
        {
            state.ApplyTick(tick, []);
            Assert.False(passenger.IsLoaded);
        }

        Assert.True(transport.IsAirborne);
        Assert.Equal(UnitActionKind.EnterTransport, passenger.PendingActionKind);
    }

    /// <summary>
    /// Verifies that the waiting passenger boards once its air transport has touched down.
    /// </summary>
    [Fact]
    public void PassengerBoardsTheLandedAirTransport()
    {
        LockstepGameState state = CreateState();
        Aircraft transport = AddAirTransport(state.Map, 10, 10);
        MobileEntity passenger = AddUnit(state.Map, GunnerDefinitionId, 14, 10);

        state.ApplyTick(
            1,
            [
                new GameCommand(1, 1, transport.Id, CellPosition(20, 16)),
                GameCommand.EnterTransport(1, 2, passenger.Id, transport.Id),
            ]);
        RunUntil(state, () => passenger.IsLoaded);

        Assert.True(passenger.IsLoaded);
        Assert.Equal(AircraftFlightState.Parked, transport.FlightState);
        Assert.Equal(9, TransportSystem.GetFreeCapacity(state.Map, transport));
    }

    /// <summary>
    /// Verifies that an unload order brings a flying air transport down before it empties.
    /// </summary>
    [Fact]
    public void UnloadOrderLandsTheAirTransportFirst()
    {
        LockstepGameState state = CreateState();
        Aircraft transport = AddAirTransport(state.Map, 10, 10);
        MobileEntity passenger = AddUnit(state.Map, GunnerDefinitionId, 14, 10);
        state.ApplyTick(1, [GameCommand.EnterTransport(1, 1, passenger.Id, transport.Id)]);
        RunUntil(state, () => passenger.IsLoaded);

        state.ApplyTick(
            state.CurrentTick + 1,
            [new GameCommand(1, 2, transport.Id, CellPosition(26, 22))]);
        RunUntil(state, () => transport.IsAirborne);
        state.ApplyTick(
            state.CurrentTick + 1,
            [GameCommand.UnloadTransport(1, 3, transport.Id)]);

        Assert.True(transport.IsUnloadRequested);
        Assert.True(passenger.IsLoaded);

        RunUntil(state, () => !passenger.IsLoaded);

        Assert.Equal(AircraftFlightState.Parked, transport.FlightState);
        Assert.False(transport.IsUnloadRequested);
        Assert.Equal(10, TransportSystem.GetFreeCapacity(state.Map, transport));
        Assert.NotEqual(CellPosition(26, 22), transport.Position);
    }

    /// <summary>
    /// Verifies that a new movement order replaces a pending unload.
    /// </summary>
    [Fact]
    public void MoveOrderDropsThePendingUnload()
    {
        LockstepGameState state = CreateState();
        Aircraft transport = AddAirTransport(state.Map, 10, 10);
        MobileEntity passenger = AddUnit(state.Map, GunnerDefinitionId, 14, 10);
        state.ApplyTick(1, [GameCommand.EnterTransport(1, 1, passenger.Id, transport.Id)]);
        RunUntil(state, () => passenger.IsLoaded);
        state.ApplyTick(
            state.CurrentTick + 1,
            [new GameCommand(1, 2, transport.Id, CellPosition(26, 22))]);
        RunUntil(state, () => transport.IsAirborne);
        state.ApplyTick(
            state.CurrentTick + 1,
            [GameCommand.UnloadTransport(1, 3, transport.Id)]);
        Assert.True(transport.IsUnloadRequested);

        state.ApplyTick(
            state.CurrentTick + 1,
            [new GameCommand(1, 4, transport.Id, CellPosition(30, 10))]);

        Assert.False(transport.IsUnloadRequested);
        RunUntil(state, () => transport.FlightState == AircraftFlightState.Parked);
        Assert.True(passenger.IsLoaded);
    }

    /// <summary>
    /// Verifies that the passengers die with an air transport shot down in flight.
    /// </summary>
    [Fact]
    public void PassengersDieWithTheirAirTransport()
    {
        LockstepGameState state = CreateState();
        Aircraft transport = AddAirTransport(state.Map, 10, 10);
        MobileEntity passenger = AddUnit(state.Map, GunnerDefinitionId, 14, 10);
        state.ApplyTick(1, [GameCommand.EnterTransport(1, 1, passenger.Id, transport.Id)]);
        RunUntil(state, () => passenger.IsLoaded);
        state.ApplyTick(
            state.CurrentTick + 1,
            [new GameCommand(1, 2, transport.Id, CellPosition(26, 22))]);
        RunUntil(state, () => transport.IsAirborne);

        new DamageResolver(state.Map).Apply(transport, transport.HitPoints);

        Assert.True(transport.IsDestroyed);
        Assert.True(passenger.IsDestroyed);
        Assert.Null(passenger.ContainerEntityId);
    }

    /// <summary>
    /// Verifies that a pending unload survives a snapshot with the same hash.
    /// </summary>
    [Fact]
    public void PendingUnloadSurvivesASnapshotRoundTrip()
    {
        LockstepGameState state = CreateState();
        Aircraft transport = AddAirTransport(state.Map, 10, 10);
        MobileEntity passenger = AddUnit(state.Map, GunnerDefinitionId, 14, 10);
        state.ApplyTick(1, [GameCommand.EnterTransport(1, 1, passenger.Id, transport.Id)]);
        RunUntil(state, () => passenger.IsLoaded);
        state.ApplyTick(
            state.CurrentTick + 1,
            [new GameCommand(1, 2, transport.Id, CellPosition(26, 22))]);
        RunUntil(state, () => transport.IsAirborne);
        state.ApplyTick(
            state.CurrentTick + 1,
            [GameCommand.UnloadTransport(1, 3, transport.Id)]);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        MobileEntity restoredTransport = restored.Map.Entities
            .OfType<MobileEntity>()
            .Single(unit => unit.Id == transport.Id);

        Assert.True(restoredTransport.IsUnloadRequested);
        Assert.Single(TransportSystem.GetPassengers(restored.Map, restoredTransport));
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>Creates a lockstep state on an empty open map.</summary>
    /// <returns>The prepared state.</returns>
    private static LockstepGameState CreateState()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 42);
        state.AttachGameplayMap(CreateMap());
        return state;
    }

    /// <summary>Creates an empty open map.</summary>
    /// <returns>The prepared map.</returns>
    private static GameMap CreateMap()
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(20260903);
        return map;
    }

    /// <summary>Advances ticks until a condition holds or the budget runs out.</summary>
    /// <param name="state">The advanced state.</param>
    /// <param name="condition">The condition awaited after each tick.</param>
    private static void RunUntil(LockstepGameState state, Func<bool> condition)
    {
        int lastTick = state.CurrentTick + FlightTickBudget;
        while (state.CurrentTick < lastTick)
        {
            state.ApplyTick(state.CurrentTick + 1, []);
            if (condition())
            {
                return;
            }
        }

        Assert.Fail($"The awaited state was not reached within {FlightTickBudget} ticks.");
    }

    /// <summary>Adds one parked air transport at a tile position.</summary>
    /// <param name="map">The map receiving the aircraft.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added aircraft.</returns>
    private static Aircraft AddAirTransport(GameMap map, int tileX, int tileY) =>
        (Aircraft)AddUnit(map, TransportAircraftDefinitionId, tileX, tileY);

    /// <summary>Adds one produced unit of player one at a tile position.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added unit.</returns>
    private static MobileEntity AddUnit(GameMap map, int definitionId, int tileX, int tileY)
    {
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            CellPosition(tileX, tileY),
            ownerId: 1,
            Guid.NewGuid(),
            armorUpgradeLevel: 0);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Converts a tile-grid cell to its exact world position.</summary>
    /// <param name="tileX">The cell column.</param>
    /// <param name="tileY">The cell row.</param>
    /// <returns>The world position of the cell anchor.</returns>
    private static FixedVector2 CellPosition(int tileX, int tileY) =>
        FixedVector2.FromPixels(
            tileX * MapTile.WidthInPixels,
            tileY * MapTile.HeightInPixels);
}
