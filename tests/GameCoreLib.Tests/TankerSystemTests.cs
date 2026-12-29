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

using GameCoreLib.Economy;
using GameCoreLib.Buildings;
using GameCoreLib.Docking;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies autonomous tanker target selection, docking, transfer, and persistence.
/// </summary>
public sealed class TankerSystemTests
{
    /// <summary>A dormant level tanker starts its autonomous shuttle only after activation.</summary>
    [Fact]
    public void DormantTankerWaitsBeforeSelectingOilExtractor()
    {
        var map = new GameMap(48, 48);
        Vehicle tanker = CreateTanker(48, TilePosition(20, 20), ownerId: 1, idValue: 1);
        Building extractor = CreateBuilding(87, TilePosition(25, 20), ownerId: 1, idValue: 2);
        tanker.SetDormant(100);
        map.AddEntity(tanker);
        map.AddEntity(extractor);
        TankerSystem system = CreateSystem(map);
        system.AdvanceTick();
        Assert.Equal(TankerState.Idle, tanker.TankerState);
        Assert.Null(tanker.TankerTargetEntityId);
        Assert.Equal(tanker.Position, tanker.Destination);

        tanker.Activate();
        system.AdvanceTick();
        Assert.Equal(TankerState.TravellingToOilExtractor, tanker.TankerState);
        Assert.Equal(extractor.Id, tanker.TankerTargetEntityId);
    }

    /// <summary>An explicit route never replaces an exhausted source with a strategically different one.</summary>
    [Fact]
    public void ExplicitRouteDoesNotSelectReplacementSourceAndSurvivesArchive()
    {
        var map = new GameMap(48, 48);
        var tanker = CreateTanker(48, TilePosition(20, 20), 1, 1);
        var selected = CreateBuilding(87, TilePosition(6, 6), 1, 2);
        var alternative = CreateBuilding(87, TilePosition(30, 20), 1, 3);
        var station = CreateBuilding(84, TilePosition(20, 30), 1, 4);
        map.AddEntity(tanker);
        map.AddEntity(selected);
        map.AddEntity(alternative);
        map.AddEntity(station);
        tanker.AssignManualTankerTarget(station.Id, true);
        tanker.AssignManualTankerTarget(selected.Id, false);
        tanker.SetExplicitTankerRoute(true);
        var restored = Assert.IsType<Vehicle>(GameLevelArchiveData.CreateEntity(GameLevelArchiveData.CreateEntityDocument(tanker)));
        Assert.Equal(TankerControlMode.ExplicitRoute, restored.TankerControlMode);
        Assert.Equal(selected.Id, restored.AutomaticOilExtractorId);
        Assert.Equal(station.Id, restored.AutomaticPowerStationId);
        selected.RestoreOilState(0, false);
        tanker.ResetTankerAutomation();
        CreateSystem(map).AdvanceTick();
        Assert.Equal(TankerControlMode.ExplicitRoute, tanker.TankerControlMode);
        Assert.Null(tanker.AutomaticOilExtractorId);
        Assert.NotEqual(alternative.Id, tanker.TankerTargetEntityId);
    }

    /// <summary>
    /// Selects the nearest reachable operational faction-compatible oil extractor.
    /// </summary>
    [Fact]
    public void EmptyTankerSelectsNearestCompatibleOilExtractor()
    {
        var map = new GameMap(48, 48);
        Vehicle tanker = CreateTanker(48, TilePosition(20, 20), ownerId: 1, idValue: 1);
        Building far = CreateBuilding(87, TilePosition(6, 6), ownerId: 1, idValue: 2);
        Building near = CreateBuilding(87, TilePosition(25, 20), ownerId: 1, idValue: 3);
        Building enemy = CreateBuilding(87, TilePosition(35, 35), ownerId: 2, idValue: 4);
        Building wrongFaction = CreateBuilding(88, TilePosition(35, 5), ownerId: 1, idValue: 5);
        map.AddEntity(tanker);
        map.AddEntity(far);
        map.AddEntity(near);
        map.AddEntity(enemy);
        map.AddEntity(wrongFaction);

        CreateSystem(map).AdvanceTick();

        Assert.Equal(TankerState.TravellingToOilExtractor, tanker.TankerState);
        Assert.Equal(near.Id, tanker.TankerTargetEntityId);
        Assert.NotEqual(tanker.Position, tanker.Destination);
    }

    /// <summary>
    /// Sends both tankers to the only extractor instead of leaving the second one without work.
    /// </summary>
    [Fact]
    public void TwoTankersShareTheOnlyStructure()
    {
        var map = new GameMap(40, 40);
        Vehicle first = CreateTanker(48, TilePosition(8, 20), ownerId: 1, idValue: 1);
        Vehicle second = CreateTanker(48, TilePosition(20, 20), ownerId: 1, idValue: 2);
        Building extractor = CreateBuilding(87, TilePosition(14, 14), ownerId: 1, idValue: 3);
        map.AddEntity(first);
        map.AddEntity(second);
        map.AddEntity(extractor);

        CreateSystem(map).AdvanceTick();

        Assert.Equal(extractor.Id, first.TankerTargetEntityId);
        Assert.Equal(extractor.Id, second.TankerTargetEntityId);
        Assert.Equal(TankerState.TravellingToOilExtractor, first.TankerState);
        Assert.Equal(TankerState.TravellingToOilExtractor, second.TankerState);
    }

    /// <summary>
    /// Spreads tankers over the available extractors through the assigned-tanker penalty.
    /// </summary>
    [Fact]
    public void ThirdTankerPrefersTheLessLoadedStructure()
    {
        var map = new GameMap(48, 48);
        Vehicle first = CreateTanker(48, TilePosition(10, 20), ownerId: 1, idValue: 1);
        Vehicle second = CreateTanker(48, TilePosition(10, 22), ownerId: 1, idValue: 2);
        Vehicle third = CreateTanker(48, TilePosition(10, 24), ownerId: 1, idValue: 3);
        Building nearExtractor = CreateBuilding(87, TilePosition(16, 22), ownerId: 1, idValue: 4);
        Building farExtractor = CreateBuilding(87, TilePosition(22, 22), ownerId: 1, idValue: 5);
        map.AddEntity(first);
        map.AddEntity(second);
        map.AddEntity(third);
        map.AddEntity(nearExtractor);
        map.AddEntity(farExtractor);

        CreateSystem(map).AdvanceTick();

        Assert.Equal(nearExtractor.Id, first.AutomaticOilExtractorId);
        Assert.Equal(nearExtractor.Id, second.AutomaticOilExtractorId);
        Assert.Equal(farExtractor.Id, third.AutomaticOilExtractorId);
    }

    /// <summary>
    /// A player-selected structure replaces the matching half of the shuttle and keeps automation.
    /// </summary>
    [Fact]
    public void PlayerSelectedStructureBecomesShuttleHalf()
    {
        var map = new GameMap(48, 48);
        Vehicle tanker = CreateTanker(48, TilePosition(20, 20), ownerId: 1, idValue: 1);
        Building near = CreateBuilding(87, TilePosition(25, 20), ownerId: 1, idValue: 2);
        Building far = CreateBuilding(87, TilePosition(6, 6), ownerId: 1, idValue: 3);
        map.AddEntity(tanker);
        map.AddEntity(near);
        map.AddEntity(far);
        tanker.AssignManualTankerTarget(far.Id, powerStation: false);

        CreateSystem(map).AdvanceTick();

        Assert.Equal(TankerControlMode.Automatic, tanker.TankerControlMode);
        Assert.Equal(far.Id, tanker.TankerTargetEntityId);
        Assert.Equal(far.Id, tanker.AutomaticOilExtractorId);
    }

    /// <summary>
    /// Serves two tankers at one extractor one after another without blocking its entrance.
    /// </summary>
    [Fact]
    public void QueuedTankersDockOneAfterAnother()
    {
        var map = new GameMap(48, 48);
        Building extractor = CreateBuilding(87, TilePosition(24, 24), ownerId: 1, idValue: 10);
        Building powerStation = CreateBuilding(84, TilePosition(24, 34), ownerId: 1, idValue: 11);
        map.AddEntity(extractor);
        map.AddEntity(powerStation);
        Vehicle probe = CreateTanker(48, TilePosition(2, 2), ownerId: 1, idValue: 99);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            probe,
            extractor,
            out DockingPositions positions));
        Point approachCell = UnitNavigationGrid.GetCell(positions.ApproachPosition);
        Point dockCell = UnitNavigationGrid.GetCell(positions.DockPosition);

        Vehicle first = CreateTanker(48, TilePosition(20, 28), ownerId: 1, idValue: 1);
        Vehicle second = CreateTanker(48, TilePosition(18, 28), ownerId: 1, idValue: 2);
        map.AddEntity(first);
        map.AddEntity(second);
        TankerSystem system = CreateSystem(map);
        var movement = new UnitMovementSystem(map);

        bool firstLoaded = false;
        bool secondWaited = false;
        for (int tick = 0; tick < 2000 && second.TankerState != TankerState.Loading; tick++)
        {
            movement.AdvanceTick();
            system.AdvanceTick();

            Assert.False(
                first.IsDockingAtStructure && second.IsDockingAtStructure,
                "Two tankers must never occupy one structure at the same time.");
            firstLoaded |= first.TankerState == TankerState.Loading;
            secondWaited |= second.TankerState == TankerState.WaitingForOilExtractor;
            AssertEntranceIsFree(first, approachCell, dockCell);
            AssertEntranceIsFree(second, approachCell, dockCell);
        }

        Assert.True(firstLoaded, "The first tanker must dock before the second one.");
        Assert.True(secondWaited, "The second tanker must wait for the occupied extractor.");
        Assert.Equal(TankerState.Loading, second.TankerState);
    }

    /// <summary>
    /// Orders the queue of one structure by arrival and not by entity identifier.
    /// </summary>
    [Fact]
    public void QueuePromotesTheTankerThatArrivedFirst()
    {
        var map = new GameMap(48, 48);
        Building extractor = CreateBuilding(87, TilePosition(24, 24), ownerId: 1, idValue: 10);
        map.AddEntity(extractor);
        Vehicle occupant = CreateTanker(48, TilePosition(4, 4), ownerId: 1, idValue: 9);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            occupant,
            extractor,
            out DockingPositions positions));

        // The docked tanker owns the entrance while both other tankers arrive next to it.
        Vehicle docked = CreateTanker(48, positions.DockPosition, ownerId: 1, idValue: 3);
        docked.AssignTankerRoute(TankerState.BackingIntoOilExtractor, extractor.Id, positions.DockPosition);
        map.AddEntity(docked);

        Vehicle late = CreateTanker(48, TilePosition(25, 26), ownerId: 1, idValue: 1);
        Vehicle early = CreateTanker(48, TilePosition(22, 26), ownerId: 1, idValue: 2);
        early.AssignTankerShuttle(extractor.Id, powerStationId: null);
        late.AssignTankerShuttle(extractor.Id, powerStationId: null);
        map.AddEntity(early);
        TankerSystem system = CreateSystem(map);

        // The early tanker joins the queue before the late one, although its identifier sorts
        // after it. The first tick starts its approach, the second one queues it.
        system.AdvanceTick();
        system.AdvanceTick();
        Assert.Equal(TankerState.WaitingForOilExtractor, early.TankerState);
        map.AddEntity(late);
        system.AdvanceTick();
        system.AdvanceTick();

        Assert.Equal(TankerState.WaitingForOilExtractor, late.TankerState);
        Assert.True(early.TankerQueueTicket < late.TankerQueueTicket);
    }

    /// <summary>
    /// Keeps the entrance with the tanker that reached the docking area first.
    /// </summary>
    /// <remarks>
    /// The later tanker has the smaller identifier on purpose: without the arrival ticket the
    /// rebuilt docking state would hand it the entrance every tick.
    /// </remarks>
    [Fact]
    public void EntranceStaysWithTheTankerThatArrivedFirst()
    {
        var map = new GameMap(48, 48);
        Building extractor = CreateBuilding(87, TilePosition(24, 24), ownerId: 1, idValue: 10);
        map.AddEntity(extractor);
        Vehicle early = CreateTanker(48, TilePosition(24, 26), ownerId: 1, idValue: 2);
        map.AddEntity(early);
        TankerSystem system = CreateSystem(map);

        system.AdvanceTick();
        system.AdvanceTick();
        Assert.Equal(TankerState.TravellingToOilExtractor, early.TankerState);
        Assert.True(early.TankerQueueTicket > 0);

        Vehicle late = CreateTanker(48, TilePosition(23, 27), ownerId: 1, idValue: 1);
        map.AddEntity(late);
        system.AdvanceTick();
        system.AdvanceTick();

        Assert.Equal(TankerState.WaitingForOilExtractor, late.TankerState);
        Assert.False(early.IsWaitingForStructure);
        Assert.True(early.TankerQueueTicket < late.TankerQueueTicket);
    }

    /// <summary>
    /// Delivers a partly filled tank once no extractor holds oil any more.
    /// </summary>
    [Fact]
    public void PartlyFilledTankerDeliversWhenEveryExtractorIsDry()
    {
        var map = new GameMap(48, 48);
        Vehicle tanker = CreateTanker(48, TilePosition(20, 20), ownerId: 1, idValue: 1);
        Building extractor = CreateBuilding(87, TilePosition(24, 20), ownerId: 1, idValue: 2);
        Building powerStation = CreateBuilding(84, TilePosition(20, 32), ownerId: 1, idValue: 3);
        map.AddEntity(tanker);
        map.AddEntity(extractor);
        map.AddEntity(powerStation);
        extractor.RestoreOilState(oilContent: 0, isOilUnlimited: false);
        tanker.RestoreTankContent(40);
        tanker.AssignTankerShuttle(extractor.Id, powerStation.Id);

        CreateSystem(map).AdvanceTick();

        Assert.Null(tanker.AutomaticOilExtractorId);
        Assert.Equal(TankerState.TravellingToPowerStation, tanker.TankerState);
        Assert.Equal(powerStation.Id, tanker.TankerTargetEntityId);
    }

    /// <summary>
    /// Forgets a recycled shuttle half while the tanker is busy on its other leg.
    /// </summary>
    /// <remarks>
    /// A recycled structure keeps its entity while its construction phases play in reverse, so
    /// it stops being usable long before it disappears. The shuttle used to be revised only
    /// when a tanker went idle, which left the dead reference in the state for the whole
    /// sequence and made the host reject its own snapshot on every tick.
    /// </remarks>
    [Fact]
    public void ARecycledShuttleHalfIsForgottenWhileTheTankerIsBusy()
    {
        var map = new GameMap(48, 48);
        Vehicle tanker = CreateTanker(48, TilePosition(20, 20), ownerId: 1, idValue: 1);
        Building extractor = CreateBuilding(87, TilePosition(24, 20), ownerId: 1, idValue: 2);
        Building powerStation = CreateBuilding(84, TilePosition(20, 32), ownerId: 1, idValue: 3);
        map.AddEntity(tanker);
        map.AddEntity(extractor);
        map.AddEntity(powerStation);
        tanker.AssignTankerShuttle(extractor.Id, powerStation.Id);
        TankerSystem system = CreateSystem(map);

        system.AdvanceTick();

        Assert.Equal(TankerState.TravellingToOilExtractor, tanker.TankerState);
        Assert.Equal(extractor.Id, tanker.TankerTargetEntityId);

        powerStation.EnterRecyclingState(stateElapsedTicks: 0, recyclingRefund: 0);
        system.AdvanceTick();

        Assert.Null(tanker.AutomaticPowerStationId);
        Assert.Equal(extractor.Id, tanker.AutomaticOilExtractorId);
        Assert.Equal(extractor.Id, tanker.TankerTargetEntityId);
    }

    /// <summary>
    /// Keeps the state serialisable while a shuttle half is being recycled.
    /// </summary>
    [Fact]
    public void ARecycledShuttleHalfLeavesTheStateSerialisable()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 20260829);
        var map = new GameMap(48, 48);
        state.AttachGameplayMap(map);
        Vehicle tanker = CreateTanker(48, TilePosition(20, 20), ownerId: 1, idValue: 1);
        Building extractor = CreateBuilding(87, TilePosition(24, 20), ownerId: 1, idValue: 2);
        Building powerStation = CreateBuilding(84, TilePosition(20, 32), ownerId: 1, idValue: 3);
        map.AddEntity(tanker);
        map.AddEntity(extractor);
        map.AddEntity(powerStation);
        tanker.AssignTankerShuttle(extractor.Id, powerStation.Id);

        state.ApplyTick(1, []);
        powerStation.EnterRecyclingState(stateElapsedTicks: 0, recyclingRefund: 0);
        state.ApplyTick(2, []);

        // This is the host path that threw: hashing serialises, and serialising validates.
        Assert.NotEqual(0UL, GameStateHasher.Compute(state));
        Assert.Null(tanker.AutomaticPowerStationId);
    }

    /// <summary>
    /// Replaces an exhausted extractor while the power station of the shuttle stays untouched.
    /// </summary>
    [Fact]
    public void ExhaustedExtractorIsReplacedAndPowerStationIsKept()
    {
        var map = new GameMap(48, 48);
        Vehicle tanker = CreateTanker(48, TilePosition(20, 20), ownerId: 1, idValue: 1);
        Building exhausted = CreateBuilding(87, TilePosition(24, 20), ownerId: 1, idValue: 2);
        Building stocked = CreateBuilding(87, TilePosition(32, 20), ownerId: 1, idValue: 3);
        Building powerStation = CreateBuilding(84, TilePosition(20, 32), ownerId: 1, idValue: 4);
        map.AddEntity(tanker);
        map.AddEntity(exhausted);
        map.AddEntity(stocked);
        map.AddEntity(powerStation);
        exhausted.RestoreOilState(oilContent: 0, isOilUnlimited: false);
        tanker.AssignTankerShuttle(exhausted.Id, powerStation.Id);

        CreateSystem(map).AdvanceTick();

        Assert.Equal(stocked.Id, tanker.AutomaticOilExtractorId);
        Assert.Equal(powerStation.Id, tanker.AutomaticPowerStationId);
        Assert.Equal(stocked.Id, tanker.TankerTargetEntityId);
    }

    /// <summary>
    /// A movement command takes a queued tanker out of the queue and lets the next one move up.
    /// </summary>
    [Fact]
    public void MovementCommandReleasesAQueuedTanker()
    {
        var map = new GameMap(48, 48);
        Building extractor = CreateBuilding(87, TilePosition(24, 24), ownerId: 1, idValue: 10);
        map.AddEntity(extractor);
        Vehicle probe = CreateTanker(48, TilePosition(4, 4), ownerId: 1, idValue: 9);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            probe,
            extractor,
            out DockingPositions positions));
        Vehicle docked = CreateTanker(48, positions.DockPosition, ownerId: 1, idValue: 3);
        docked.AssignTankerRoute(TankerState.BackingIntoOilExtractor, extractor.Id, positions.DockPosition);
        Vehicle waiting = CreateTanker(48, TilePosition(22, 26), ownerId: 1, idValue: 1);
        waiting.AssignTankerShuttle(extractor.Id, powerStationId: null);
        map.AddEntity(docked);
        map.AddEntity(waiting);
        TankerSystem system = CreateSystem(map);

        system.AdvanceTick();
        system.AdvanceTick();
        Assert.Equal(TankerState.WaitingForOilExtractor, waiting.TankerState);
        Assert.True(waiting.TankerQueueTicket > 0);

        waiting.AssignManualTankerDestination(TilePosition(4, 4));
        system.AdvanceTick();

        Assert.Equal(TankerControlMode.ManualPosition, waiting.TankerControlMode);
        Assert.Equal(0, waiting.TankerQueueTicket);
        Assert.Null(waiting.AutomaticOilExtractorId);
    }

    /// <summary>
    /// Keeps three tankers delivering at two structures and stays snapshot-deterministic.
    /// </summary>
    [Fact]
    public void SeveralTankersKeepDeliveringDeterministically()
    {
        PlayerProductionState player = CreatePlayer(resources: 0);
        LockstepGameState state = LockstepGameState.CreateInitialState([player], randomSeed: 7);
        state.Map.AddEntity(CreateBuilding(87, TilePosition(16, 16), ownerId: 1, idValue: 10));
        state.Map.AddEntity(CreateBuilding(87, TilePosition(16, 26), ownerId: 1, idValue: 11));
        state.Map.AddEntity(CreateBuilding(84, TilePosition(28, 16), ownerId: 1, idValue: 12));
        for (int index = 0; index < 3; index++)
        {
            state.Map.AddEntity(CreateTanker(
                48,
                TilePosition(22, 20 + index * 2),
                ownerId: 1,
                idValue: index + 1));
        }

        for (int tick = 1; tick <= 1400; tick++)
        {
            state.ApplyTick(tick, []);
        }

        Vehicle[] tankers = state.Map.Entities.OfType<Vehicle>()
            .OrderBy(tanker => tanker.Id)
            .ToArray();
        Assert.Equal(3, tankers.Length);
        Assert.True(player.Resources > 0, "The tankers must have delivered oil.");
        Assert.All(tankers, tanker => Assert.NotNull(tanker.AutomaticPowerStationId));
        Assert.All(tankers, tanker => Assert.NotNull(tanker.AutomaticOilExtractorId));

        // At most one tanker may sit inside a structure at any time.
        Assert.All(
            tankers.Where(tanker => tanker.IsDockingAtStructure)
                .GroupBy(tanker => tanker.TankerTargetEntityId),
            group => Assert.Single(group));

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        for (int tick = 1401; tick <= 1500; tick++)
        {
            state.ApplyTick(tick, []);
            restored.ApplyTick(tick, []);
        }

        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Retains the queue ticket and the assigned shuttle across a document round trip.
    /// </summary>
    [Fact]
    public void QueueTicketAndShuttleRoundTripThroughEntityDocument()
    {
        Vehicle source = CreateTanker(48, TilePosition(4, 4), ownerId: 1, idValue: 1);
        Guid extractorId = CreateId(2);
        Guid powerStationId = CreateId(3);
        source.AssignTankerShuttle(extractorId, powerStationId);
        source.AssignTankerWaitingRoute(
            powerStation: false,
            extractorId,
            TilePosition(6, 6),
            queueTicket: 42);

        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(source);
        Vehicle restored = Assert.IsType<Vehicle>(GameLevelArchiveData.CreateEntity(document));

        Assert.Equal(TankerState.WaitingForOilExtractor, restored.TankerState);
        Assert.Equal(extractorId, restored.TankerTargetEntityId);
        Assert.Equal(extractorId, restored.AutomaticOilExtractorId);
        Assert.Equal(powerStationId, restored.AutomaticPowerStationId);
        Assert.Equal(42, restored.TankerQueueTicket);
    }

    /// <summary>Loads one oil unit per tick until the 400-unit capacity is reached.</summary>
    [Fact]
    public void DockedTankerLoadsUntilFullAndConsumesExtractorOil()
    {
        var map = new GameMap(40, 40);
        Building extractor = CreateBuilding(87, TilePosition(16, 16), ownerId: 1, idValue: 2);
        Vehicle tanker = CreateDockedTanker(
            map,
            extractor,
            TankerState.BackingIntoOilExtractor,
            tankContent: 0,
            idValue: 1);
        map.AddEntity(tanker);
        int initialOil = extractor.OilContent;
        TankerSystem system = CreateSystem(map);

        system.AdvanceTick();
        Assert.Equal(TankerState.Loading, tanker.TankerState);
        for (int tick = 0; tick < Vehicle.MaximumTankerContent; tick++)
        {
            system.AdvanceTick();
        }

        Assert.Equal(Vehicle.MaximumTankerContent, tanker.TankContent);
        Assert.Equal(initialOil - Vehicle.MaximumTankerContent, extractor.OilContent);
        Assert.Equal(TankerState.LeavingOilExtractor, tanker.TankerState);

        AdvanceUntilIdle(map, system, tanker);

        Assert.Equal(TankerState.Idle, tanker.TankerState);
        Assert.Null(tanker.TankerTargetEntityId);
    }

    /// <summary>
    /// Applies the conversion factor exactly once for every delivered oil unit.
    /// </summary>
    /// <param name="upgradeLevel">The power-station upgrade level.</param>
    /// <param name="expectedResources">The resources produced from a full tanker.</param>
    [Theory]
    [InlineData(0, 400)]
    [InlineData(1, 420)]
    [InlineData(2, 440)]
    [InlineData(3, 460)]
    [InlineData(4, 480)]
    [InlineData(5, 500)]
    public void PowerStationTechnologyControlsDeliveredResources(
        int upgradeLevel,
        int expectedResources)
    {
        var map = new GameMap(40, 40);
        Building powerStation = CreateBuilding(84, TilePosition(16, 16), ownerId: 1, idValue: 2);
        powerStation.RestoreUpgradeLevel(upgradeLevel);
        Vehicle tanker = CreateDockedTanker(
            map,
            powerStation,
            TankerState.BackingIntoPowerStation,
            Vehicle.MaximumTankerContent,
            idValue: 1);
        map.AddEntity(tanker);
        PlayerProductionState player = CreatePlayer(resources: 0);
        var system = new TankerSystem(
            map,
            new Dictionary<int, PlayerProductionState> { [player.PlayerId] = player },
            currentTick: 0);

        system.AdvanceTick();
        Assert.Equal(TankerState.Unloading, tanker.TankerState);
        for (int tick = 0; tick < Vehicle.MaximumTankerContent; tick++)
        {
            system.AdvanceTick();
        }

        Assert.Equal(0, tanker.TankContent);
        Assert.Equal(expectedResources, player.Resources);
        Assert.Equal(TankerState.LeavingPowerStation, tanker.TankerState);

        AdvanceUntilIdle(map, system, tanker);

        Assert.Equal(TankerState.Idle, tanker.TankerState);
    }

    /// <summary>
    /// Drives the tanker towards the docking point while its body points the opposite way.
    /// </summary>
    [Fact]
    public void FinalDockingMovementRunsBackwards()
    {
        var map = new GameMap(40, 40);
        Building extractor = CreateBuilding(87, TilePosition(16, 16), ownerId: 1, idValue: 2);
        Vehicle probe = CreateTanker(48, TilePosition(2, 2), ownerId: 1, idValue: 9);
        map.AddEntity(extractor);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            probe,
            extractor,
            out DockingPositions positions));
        Vehicle tanker = CreateTanker(48, positions.ApproachPosition, ownerId: 1, idValue: 1);
        tanker.AssignTankerRoute(
            TankerState.TravellingToOilExtractor,
            extractor.Id,
            positions.ApproachPosition);
        map.AddEntity(tanker);
        TankerSystem system = CreateSystem(map);

        TurnForDocking(system, tanker);
        byte facingAfterAlignment = tanker.BodyAngle;
        long distanceBefore = SquaredDistance(tanker.Position, positions.DockPosition);
        new UnitMovementSystem(map).AdvanceTick();

        byte towardsDock = KkndDirectionAngle.FromVector(
            positions.DockPosition.X.RawValue - positions.ApproachPosition.X.RawValue,
            positions.DockPosition.Y.RawValue - positions.ApproachPosition.Y.RawValue,
            fallback: 0);
        int reversedDirection = KkndDirectionAngle.ToEightDirection((byte)((towardsDock + 0x80) & 0xFF));

        Assert.Equal(TankerState.BackingIntoOilExtractor, tanker.TankerState);
        Assert.Equal(KkndDirectionAngle.FromEightDirection(reversedDirection), facingAfterAlignment);
        Assert.Equal(reversedDirection, tanker.Direction);
        Assert.True(SquaredDistance(tanker.Position, positions.DockPosition) < distanceBefore);
    }

    /// <summary>
    /// Gets the squared pixel distance between two deterministic positions.
    /// </summary>
    /// <param name="first">The first position.</param>
    /// <param name="second">The second position.</param>
    /// <returns>The squared distance in whole pixels.</returns>
    private static long SquaredDistance(FixedVector2 first, FixedVector2 second)
    {
        long deltaX = (first.X.RawValue - second.X.RawValue) / Fixed64.OneRaw;
        long deltaY = (first.Y.RawValue - second.Y.RawValue) / Fixed64.OneRaw;
        return checked(deltaX * deltaX + deltaY * deltaY);
    }

    /// <summary>
    /// Drives a full visit at the Power Unit from approach to docking, unloading, and exit.
    /// </summary>
    /// <remarks>
    /// The docking point of a power station lies on the blocking cells of its own footprint, so
    /// this covers that the scripted docking move reaches it and the tanker gets back out.
    /// </remarks>
    [Fact]
    public void TankerCompletesAFullVisitAtThePowerStation()
    {
        var map = new GameMap(40, 40);
        Building powerStation = CreateBuilding(86, TilePosition(16, 16), ownerId: 1, idValue: 2);
        Vehicle tanker = CreateTanker(50, TilePosition(6, 16), ownerId: 1, idValue: 1);
        tanker.RestoreTankContent(Vehicle.MaximumTankerContent);
        map.AddEntity(powerStation);
        map.AddEntity(tanker);
        PlayerProductionState player = CreatePlayer(resources: 0);
        var system = new TankerSystem(
            map,
            new Dictionary<int, PlayerProductionState> { [player.PlayerId] = player },
            currentTick: 0);
        var movement = new UnitMovementSystem(map);

        Assert.True(new DockingPositionResolver(map).TryResolve(
            tanker,
            powerStation,
            out DockingPositions positions));

        bool reachedDock = false;
        bool finished = false;
        for (int tick = 0; tick < 4000 && !finished; tick++)
        {
            movement.AdvanceTick();
            system.AdvanceTick();
            reachedDock |= tanker.Position == positions.DockPosition;
            finished = reachedDock && tanker.TankerState == TankerState.Idle;
        }

        Assert.True(reachedDock, "The tanker never reached the docking point.");
        Assert.True(finished, "The tanker never left the power station.");
        Assert.Equal(positions.ApproachPosition, tanker.Position);
        Assert.Equal(0, tanker.TankContent);
        Assert.True(player.Resources > 0);
    }

    /// <summary>Reproduces the approach cells and pixel-exact visual docking points.</summary>
    /// <param name="tankerDefinitionId">The faction tanker definition.</param>
    /// <param name="structureDefinitionId">The compatible structure definition.</param>
    /// <param name="expectedApproachColumn">The expected approach cell column.</param>
    /// <param name="expectedApproachRow">The expected approach cell row.</param>
    /// <param name="expectedDockX">The expected docking position in world pixels.</param>
    /// <param name="expectedDockY">The expected docking position in world pixels.</param>
    [Theory]
    [InlineData(48, 84, 14, 18, 484, 563)]
    [InlineData(49, 85, 15, 18, 508, 571)]
    [InlineData(50, 86, 14, 17, 486, 518)]
    [InlineData(48, 87, 14, 17, 498, 539)]
    [InlineData(49, 88, 15, 17, 496, 552)]
    [InlineData(50, 89, 15, 17, 516, 537)]
    public void DockingPositionsMatchTheOriginalTables(
        int tankerDefinitionId,
        int structureDefinitionId,
        int expectedApproachColumn,
        int expectedApproachRow,
        int expectedDockX,
        int expectedDockY)
    {
        var map = new GameMap(40, 40);
        Building structure = CreateBuilding(
            structureDefinitionId,
            TilePosition(16, 16),
            ownerId: 1,
            idValue: 2);
        Vehicle tanker = CreateTanker(
            tankerDefinitionId,
            TilePosition(2, 2),
            ownerId: 1,
            idValue: 1);
        map.AddEntity(structure);

        Assert.True(new DockingPositionResolver(map).TryResolve(
            tanker,
            structure,
            out DockingPositions positions));

        Assert.Equal(
            new Point(expectedApproachColumn, expectedApproachRow),
            UnitNavigationGrid.GetCell(positions.ApproachPosition));
        Vehicle dockedTanker = CreateTanker(
            tankerDefinitionId,
            positions.DockPosition,
            ownerId: 1,
            idValue: 3);
        FixedVector2 expectedVisualDock = FixedVector2.FromPixels(expectedDockX, expectedDockY);
        Assert.Equal(
            UnitNavigationGrid.GetContainingCell(expectedVisualDock),
            UnitNavigationGrid.GetCell(positions.DockPosition));
        Assert.Equal(
            expectedVisualDock,
            MobileEntityVisualAnchorResolver.ResolveGroundAnchor(dockedTanker));
    }

    /// <summary>
    /// Does not begin loading until the scripted route reaches the docking point.
    /// </summary>
    [Fact]
    public void TankerStartsLoadingOnlyAfterDrivingInsideExtractor()
    {
        var map = new GameMap(40, 40);
        Building extractor = CreateBuilding(87, TilePosition(16, 16), ownerId: 1, idValue: 2);
        Vehicle probe = CreateTanker(48, TilePosition(2, 2), ownerId: 1, idValue: 9);
        map.AddEntity(extractor);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            probe,
            extractor,
            out DockingPositions positions));
        Vehicle tanker = CreateTanker(48, positions.ApproachPosition, ownerId: 1, idValue: 1);
        tanker.AssignTankerRoute(
            TankerState.TravellingToOilExtractor,
            extractor.Id,
            positions.ApproachPosition);
        map.AddEntity(tanker);
        TankerSystem system = CreateSystem(map);

        TurnForDocking(system, tanker);
        Assert.Equal(TankerState.BackingIntoOilExtractor, tanker.TankerState);
        Assert.Equal(positions.DockPosition, tanker.Destination);

        // The Drill Rig docking point lies north-east of its approach cell, so the rearward
        // eight-way facing is south-west.
        Assert.Equal(0xA0, tanker.BodyAngle);
        Assert.Equal(5, tanker.Direction);
        Assert.NotEqual(TankerState.Loading, tanker.TankerState);

        for (int tick = 0; tick < 300 && tanker.TankerState != TankerState.Loading; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
        }

        Assert.Equal(positions.DockPosition, tanker.Position);
        Assert.Equal(TankerState.Loading, tanker.TankerState);
        Assert.Equal(0xA0, tanker.BodyAngle);
        Assert.Equal(5, tanker.Direction);
    }

    /// <summary>
    /// Keeps the approach body angle while backing into the Power Unit.
    /// </summary>
    [Fact]
    public void TankerKeepsAlignedFacingUntilUnloadingStarts()
    {
        var map = new GameMap(40, 40);
        Building powerStation = CreateBuilding(86, TilePosition(16, 16), ownerId: 1, idValue: 2);
        Vehicle probe = CreateTanker(50, TilePosition(2, 2), ownerId: 1, idValue: 9);
        map.AddEntity(powerStation);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            probe,
            powerStation,
            out DockingPositions positions));
        Vehicle tanker = CreateTanker(50, positions.ApproachPosition, ownerId: 1, idValue: 1);
        tanker.RestoreTankContent(Vehicle.MaximumTankerContent);
        tanker.AssignTankerRoute(
            TankerState.TravellingToPowerStation,
            powerStation.Id,
            positions.ApproachPosition);
        map.AddEntity(tanker);
        TankerSystem system = CreateSystem(map);

        TurnForDocking(system, tanker);
        Assert.Equal(TankerState.BackingIntoPowerStation, tanker.TankerState);
        Assert.Equal(0xA0, tanker.BodyAngle);
        Assert.Equal(5, tanker.Direction);

        for (int tick = 0; tick < 300 && tanker.TankerState != TankerState.Unloading; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
        }

        Assert.Equal(positions.DockPosition, tanker.Position);
        Assert.Equal(TankerState.Unloading, tanker.TankerState);
        Assert.Equal(0xA0, tanker.BodyAngle);
        Assert.Equal(5, tanker.Direction);
    }

    /// <summary>
    /// Drives a tanker back outside when its target becomes unavailable during transfer.
    /// </summary>
    [Fact]
    public void TankerLeavesBuildingWhenTargetBecomesInoperable()
    {
        var map = new GameMap(40, 40);
        Building extractor = CreateBuilding(87, TilePosition(16, 16), ownerId: 1, idValue: 2);
        Vehicle tanker = CreateDockedTanker(
            map,
            extractor,
            TankerState.BackingIntoOilExtractor,
            tankContent: 0,
            idValue: 1);
        map.AddEntity(tanker);
        TankerSystem system = CreateSystem(map);
        system.AdvanceTick();
        Assert.Equal(TankerState.Loading, tanker.TankerState);

        extractor.EnterState(StructureState.Recycling, extractor.ConstructionProgress);
        system.AdvanceTick();

        Assert.Equal(TankerState.LeavingOilExtractor, tanker.TankerState);
        AdvanceUntilIdle(map, system, tanker);
        Assert.Equal(TankerState.Idle, tanker.TankerState);
        Assert.Null(tanker.TankerTargetEntityId);
    }

    /// <summary>
    /// Accepts commands that can be deferred until the tanker safely leaves its structure.
    /// </summary>
    [Fact]
    public void DockingTankerAcceptsDeferredMovementAndStructureCommands()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 7);
        Building extractor = CreateBuilding(87, TilePosition(16, 16), ownerId: 1, idValue: 2);
        Vehicle tanker = CreateDockedTanker(
            state.Map,
            extractor,
            TankerState.BackingIntoOilExtractor,
            tankContent: 0,
            idValue: 1);
        state.Map.AddEntity(tanker);
        new TankerSystem(state.Map, state.Production.Players, currentTick: 0).AdvanceTick();

        Assert.Equal(TankerState.Loading, tanker.TankerState);
        Assert.True(state.IsCommandValid(new GameCommand(
            playerId: 1,
            sequence: 1,
            tanker.Id,
            TilePosition(4, 4))));
        Assert.False(state.IsCommandValid(GameCommand.StopMovement(
            playerId: 1,
            sequence: 2,
            tanker.Id)));
        Assert.True(state.IsCommandValid(GameCommand.AssignTankerTarget(
            playerId: 1,
            sequence: 3,
            tanker.Id,
            extractor.Id)));
    }

    /// <summary>
    /// Interrupts loading, leaves the drill rig safely, and travels to the selected power station.
    /// </summary>
    [Fact]
    public void PowerStationCommandDuringLoadingInterruptsAndStartsUnloading()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 7);
        Building extractor = CreateBuilding(87, TilePosition(16, 16), ownerId: 1, idValue: 2);
        Building powerStation = CreateBuilding(84, TilePosition(28, 16), ownerId: 1, idValue: 3);
        Vehicle tanker = CreateDockedTanker(
            state.Map,
            extractor,
            TankerState.BackingIntoOilExtractor,
            tankContent: 40,
            idValue: 1);
        state.Map.AddEntity(powerStation);
        state.Map.AddEntity(tanker);
        new TankerSystem(state.Map, state.Production.Players, currentTick: 0).AdvanceTick();
        GameCommand command = GameCommand.AssignTankerTarget(
            playerId: 1,
            sequence: 1,
            tanker.Id,
            powerStation.Id);

        Assert.Equal(TankerState.Loading, tanker.TankerState);
        Assert.True(state.IsCommandValid(command));

        state.ApplyTick(1, [command]);

        Assert.Equal(TankerState.LeavingOilExtractor, tanker.TankerState);
        Assert.Equal(extractor.Id, tanker.TankerTargetEntityId);
        Assert.Equal(powerStation.Id, tanker.PendingTankerTargetEntityId);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        Vehicle restoredTanker = Assert.Single(restored.Map.Entities.OfType<Vehicle>());
        for (int tick = 2; tick <= 1200 && tanker.TankerState != TankerState.Unloading; tick++)
        {
            state.ApplyTick(tick, []);
            restored.ApplyTick(tick, []);
        }

        Assert.Equal(TankerState.Unloading, tanker.TankerState);
        Assert.Equal(powerStation.Id, tanker.TankerTargetEntityId);
        Assert.Null(tanker.PendingTankerTargetEntityId);
        Assert.Equal(tanker.TankerState, restoredTanker.TankerState);
        Assert.Equal(tanker.Position, restoredTanker.Position);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Leaves the serviced structure before following a movement command issued during transfer.
    /// </summary>
    /// <param name="unloading">Whether the tanker starts inside a power station instead of an extractor.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MovementDuringTransferLeavesStructureThenApproachesSelectedPosition(bool unloading)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 7);
        Building target = CreateBuilding(
            unloading ? 84 : 87,
            TilePosition(16, 16),
            ownerId: 1,
            idValue: 2);
        Vehicle tanker = CreateDockedTanker(
            state.Map,
            target,
            unloading
                ? TankerState.BackingIntoPowerStation
                : TankerState.BackingIntoOilExtractor,
            unloading ? Vehicle.MaximumTankerContent : 0,
            idValue: 1);
        state.Map.AddEntity(tanker);
        new TankerSystem(state.Map, state.Production.Players, currentTick: 0).AdvanceTick();
        FixedVector2 destination = TilePosition(4, 4);
        var move = new GameCommand(
            playerId: 1,
            sequence: 1,
            tanker.Id,
            destination);

        Assert.Equal(unloading ? TankerState.Unloading : TankerState.Loading, tanker.TankerState);
        Assert.True(state.IsCommandValid(move));

        state.ApplyTick(1, [move]);

        Assert.Equal(
            unloading ? TankerState.LeavingPowerStation : TankerState.LeavingOilExtractor,
            tanker.TankerState);
        Assert.Equal(destination, tanker.PendingTankerDestination);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        Vehicle restoredTanker = Assert.Single(restored.Map.Entities.OfType<Vehicle>());
        for (int tick = 2; tick <= 1200 && tanker.TankerState != TankerState.Parked; tick++)
        {
            state.ApplyTick(tick, []);
            restored.ApplyTick(tick, []);
        }

        Assert.Equal(TankerState.Parked, tanker.TankerState);
        Assert.Equal(TankerControlMode.ManualPosition, tanker.TankerControlMode);
        Assert.Equal(destination, tanker.Position);
        Assert.Null(tanker.TankerTargetEntityId);
        Assert.Null(tanker.PendingTankerDestination);
        Assert.Equal(tanker.Position, restoredTanker.Position);
        Assert.Equal(tanker.TankerState, restoredTanker.TankerState);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Retains target, conversion factor, and fractional progress in a tanker entity document.
    /// </summary>
    [Fact]
    public void ActiveUnloadingStateRoundTripsThroughEntityDocument()
    {
        Vehicle source = CreateTanker(50, TilePosition(4, 4), ownerId: 1, idValue: 1);
        Guid targetId = CreateId(2);
        source.RestoreTankContent(Vehicle.MaximumTankerContent);
        source.AssignTankerRoute(
            TankerState.BackingIntoPowerStation,
            targetId,
            source.Position);
        int factor = UpgradeEffectResolver.GetOilConversionFactor(1);
        source.BeginTankerUnloading(factor);
        Assert.Equal(32, source.UnloadResources());

        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(source);
        Vehicle restored = Assert.IsType<Vehicle>(GameLevelArchiveData.CreateEntity(document));

        Assert.Equal(TankerState.Unloading, restored.TankerState);
        Assert.Equal(targetId, restored.TankerTargetEntityId);
        Assert.Equal(369, restored.TankContent);
        Assert.Equal(factor, restored.TankerOilConversionFactor);
        Assert.Equal(source.TankerConversionRemainder, restored.TankerConversionRemainder);
    }

    /// <summary>
    /// Retains a mid-unloading economy and tanker state in canonical lockstep snapshots.
    /// </summary>
    [Fact]
    public void MidUnloadSnapshotContinuesWithIdenticalResources()
    {
        PlayerProductionState player = CreatePlayer(resources: 0);
        LockstepGameState state = LockstepGameState.CreateInitialState([player], randomSeed: 7);
        Building powerStation = CreateBuilding(84, TilePosition(16, 16), ownerId: 1, idValue: 2);
        powerStation.RestoreUpgradeLevel(3);
        Vehicle tanker = CreateDockedTanker(
            state.Map,
            powerStation,
            TankerState.BackingIntoPowerStation,
            Vehicle.MaximumTankerContent,
            idValue: 1);
        state.Map.AddEntity(tanker);

        for (int tick = 1; tick <= 101; tick++)
        {
            state.ApplyTick(tick, []);
        }

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        for (int tick = 102; tick <= 650; tick++)
        {
            state.ApplyTick(tick, []);
            restored.ApplyTick(tick, []);
        }

        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
        Assert.Equal(460, state.Production.Players[1].Resources);
        Assert.Equal(0, Assert.Single(state.Map.Entities.OfType<Vehicle>()).TankContent);
    }

    /// <summary>
    /// A free-position move cancels tanker automation and leaves the tanker parked on arrival.
    /// </summary>
    [Fact]
    public void ManualMovementParksTankerUntilAnotherCommand()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 7);
        Vehicle tanker = CreateTanker(48, TilePosition(4, 4), ownerId: 1, idValue: 1);
        state.Map.AddEntity(tanker);
        var move = new GameCommand(
            playerId: 1,
            sequence: 1,
            tanker.Id,
            tanker.Position);

        Assert.True(state.IsCommandValid(move));
        state.ApplyTick(1, [move]);
        state.ApplyTick(2, []);

        Assert.Equal(TankerControlMode.ManualPosition, tanker.TankerControlMode);
        Assert.Equal(TankerState.Parked, tanker.TankerState);
        Assert.Null(tanker.TankerTargetEntityId);
    }

    /// <summary>
    /// A stop command parks a tanker immediately and cancels its structure reservation.
    /// </summary>
    [Fact]
    public void StopMovementParksTankerImmediately()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 7);
        Vehicle tanker = CreateTanker(48, TilePosition(4, 4), ownerId: 1, idValue: 1);
        Building extractor = CreateBuilding(87, TilePosition(12, 12), ownerId: 1, idValue: 2);
        state.Map.AddEntity(tanker);
        state.Map.AddEntity(extractor);
        state.ApplyTick(1, []);
        GameCommand stop = GameCommand.StopMovement(1, sequence: 2, tanker.Id);

        Assert.True(state.IsCommandValid(stop));
        state.ApplyTick(2, [stop]);

        Assert.Equal(TankerControlMode.ManualPosition, tanker.TankerControlMode);
        Assert.Equal(TankerState.Parked, tanker.TankerState);
        Assert.Null(tanker.TankerTargetEntityId);
    }

    /// <summary>
    /// A compatible building command overrides parking and restarts the automatic shuttle.
    /// </summary>
    [Fact]
    public void BuildingCommandOverridesParkedTanker()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 7);
        Vehicle tanker = CreateTanker(48, TilePosition(4, 4), ownerId: 1, idValue: 1);
        Building extractor = CreateBuilding(87, TilePosition(12, 12), ownerId: 1, idValue: 2);
        state.Map.AddEntity(tanker);
        state.Map.AddEntity(extractor);
        tanker.ParkTanker();
        GameCommand command = GameCommand.AssignTankerTarget(1, sequence: 1, tanker.Id, extractor.Id);

        Assert.True(state.IsCommandValid(command));
        state.ApplyTick(1, [command]);

        Assert.Equal(TankerControlMode.Automatic, tanker.TankerControlMode);
        Assert.Equal(TankerState.TravellingToOilExtractor, tanker.TankerState);
        Assert.Equal(extractor.Id, tanker.TankerTargetEntityId);
        Assert.Equal(extractor.Id, tanker.AutomaticOilExtractorId);
    }

    /// <summary>
    /// A partially filled tanker manually sent to a power station unloads fully and resumes automation.
    /// </summary>
    [Fact]
    public void ManualPowerStationVisitUnloadsPartialTankThenResumesAutomation()
    {
        var map = new GameMap(40, 40);
        Building powerStation = CreateBuilding(84, TilePosition(16, 16), ownerId: 1, idValue: 2);
        map.AddEntity(powerStation);
        Vehicle probe = CreateTanker(48, TilePosition(2, 2), ownerId: 1, idValue: 9);
        Assert.True(new DockingPositionResolver(map).TryResolve(
            probe,
            powerStation,
            out DockingPositions positions));
        Vehicle tanker = CreateTanker(48, positions.DockPosition, ownerId: 1, idValue: 1);
        tanker.RestoreTankContent(40);
        tanker.AssignManualTankerTarget(powerStation.Id, powerStation: true);
        tanker.AssignTankerRoute(
            TankerState.BackingIntoPowerStation,
            powerStation.Id,
            positions.DockPosition);
        map.AddEntity(tanker);
        PlayerProductionState player = CreatePlayer(resources: 0);
        var system = new TankerSystem(
            map,
            new Dictionary<int, PlayerProductionState> { [player.PlayerId] = player },
            currentTick: 0);

        // Two packets fall on 30 Hz steps 32 and 64, the latter on simulation tick 43.
        for (int tick = 0; tick < 43; tick++)
        {
            system.AdvanceTick();
        }

        Assert.Equal(TankerState.LeavingPowerStation, tanker.TankerState);
        AdvanceUntilIdle(map, system, tanker);

        Assert.Equal(0, tanker.TankContent);
        Assert.Equal(40, player.Resources);
        Assert.Equal(TankerControlMode.Automatic, tanker.TankerControlMode);
        Assert.Equal(TankerState.Idle, tanker.TankerState);
    }

    /// <summary>
    /// Rejects a tanker command whose structure belongs to another faction or player.
    /// </summary>
    [Fact]
    public void TankerTargetCommandRequiresOwnedCompatibleStructure()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(1, randomSeed: 7);
        Vehicle tanker = CreateTanker(48, TilePosition(4, 4), ownerId: 1, idValue: 1);
        Building wrongFaction = CreateBuilding(88, TilePosition(12, 12), ownerId: 1, idValue: 2);
        Building enemy = CreateBuilding(87, TilePosition(16, 12), ownerId: 2, idValue: 3);
        state.Map.AddEntity(tanker);
        state.Map.AddEntity(wrongFaction);
        state.Map.AddEntity(enemy);

        Assert.False(state.IsCommandValid(GameCommand.AssignTankerTarget(
            1,
            sequence: 1,
            tanker.Id,
            wrongFaction.Id)));
        Assert.False(state.IsCommandValid(GameCommand.AssignTankerTarget(
            1,
            sequence: 2,
            tanker.Id,
            enemy.Id)));
    }

    /// <summary>
    /// Creates a tanker at the resolved final docking position with an active backing state.
    /// </summary>
    /// <param name="map">The map used to resolve static obstacles.</param>
    /// <param name="target">The target structure.</param>
    /// <param name="state">The faction-compatible backing state.</param>
    /// <param name="tankContent">The initial tanker oil content.</param>
    /// <param name="idValue">The deterministic tanker identifier source.</param>
    /// <returns>The configured tanker.</returns>
    private static Vehicle CreateDockedTanker(
        GameMap map,
        Building target,
        TankerState state,
        int tankContent,
        int idValue)
    {
        Vehicle probe = CreateTanker(48, TilePosition(2, 2), target.OwnerId, idValue);
        if (!map.Entities.Contains(target))
        {
            map.AddEntity(target);
        }

        Assert.True(new DockingPositionResolver(map).TryResolve(
            probe,
            target,
            out DockingPositions positions));
        var tanker = CreateTanker(48, positions.DockPosition, target.OwnerId, idValue);
        tanker.RestoreTankContent(tankContent);
        tanker.AssignTankerRoute(state, target.Id, positions.DockPosition);
        return tanker;
    }

    /// <summary>
    /// Advances movement and tanker automation until an exited tanker becomes idle.
    /// </summary>
    /// <param name="map">The map containing the tanker.</param>
    /// <param name="system">The tanker automation system.</param>
    /// <param name="tanker">The tanker expected to leave its structure.</param>
    private static void AdvanceUntilIdle(
        GameMap map,
        TankerSystem system,
        Vehicle tanker)
    {
        for (int tick = 0; tick < 400 && tanker.TankerState != TankerState.Idle; tick++)
        {
            new UnitMovementSystem(map).AdvanceTick();
            system.AdvanceTick();
        }

        Assert.Equal(TankerState.Idle, tanker.TankerState);
    }

    /// <summary>
    /// Asserts that a tanker outside the structure never stands on its entrance cells.
    /// </summary>
    /// <param name="tanker">The tanker to test.</param>
    /// <param name="approachCell">The approach cell of the structure.</param>
    /// <param name="dockCell">The docking cell of the structure.</param>
    private static void AssertEntranceIsFree(Vehicle tanker, Point approachCell, Point dockCell)
    {
        if (tanker.IsDockingAtStructure)
        {
            return;
        }

        // A tanker that is still driving to its waiting slot may cross the entrance; only the
        // tanker that has arrived on its slot must keep those cells free.
        if (tanker.IsWaitingForStructure && tanker.Position == tanker.Destination)
        {
            Point cell = UnitNavigationGrid.GetCell(tanker.Position);
            Assert.NotEqual(approachCell, cell);
            Assert.NotEqual(dockCell, cell);
        }
    }

    /// <summary>
    /// Creates one faction-specific tanker with deterministic identity.
    /// </summary>
    private static Vehicle CreateTanker(
        int definitionId,
        FixedVector2 position,
        int ownerId,
        int idValue)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var tanker = new Vehicle(
            position,
            definition.MaximumHitPoints,
            ownerId,
            definitionId,
            definition.SpriteId);
        tanker.RestorePersistentState(CreateId(idValue));
        return tanker;
    }

    /// <summary>
    /// Creates one operational normal building with deterministic identity.
    /// </summary>
    private static Building CreateBuilding(
        int definitionId,
        FixedVector2 position,
        int ownerId,
        int idValue)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(
            position,
            definition.MaximumHitPoints,
            ownerId,
            definitionId,
            definition.SpriteId);
        building.RestorePersistentState(CreateId(idValue));
        return building;
    }

    /// <summary>
    /// Creates one player economy for the Remnants faction.
    /// </summary>
    private static PlayerProductionState CreatePlayer(int resources) =>
        new(1, GameCoreLib.SpriteFiles.GameSpriteFaction.Remnants, resources);

    /// <summary>
    /// Creates a tanker system with one owner economy.
    /// </summary>
    private static TankerSystem CreateSystem(GameMap map)
    {
        PlayerProductionState player = CreatePlayer(resources: 0);
        return new TankerSystem(
            map,
            new Dictionary<int, PlayerProductionState> { [player.PlayerId] = player },
            currentTick: 0);
    }

    /// <summary>
    /// Returns the top-left world position of one map tile.
    /// </summary>
    private static FixedVector2 TilePosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);

    /// <summary>
    /// Creates a deterministic non-empty identifier from a small integer.
    /// </summary>
    private static Guid CreateId(int value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, value);
        bytes[15] = 9;
        return new Guid(bytes);
    }

    /// <summary>Verify a bounded turn on the approach cell before the tanker reverses.</summary>
    private static void TurnForDocking(TankerSystem system, Vehicle tanker)
    {
        FixedVector2 approach = tanker.Position;
        int maximumTurn = UnitTurning.GetAnglePerTick(UnitDefinitionCatalog.Get(tanker.DefinitionId));
        for (int tick = 0; tick < 128; tick++)
        {
            byte previous = tanker.BodyAngle;
            system.AdvanceTick();
            Assert.Equal(approach, tanker.Position);
            Assert.InRange(Math.Abs(UnitTurning.GetSignedDifference(previous, tanker.BodyAngle)), 0, maximumTurn);
            if (tanker.IsDockingAtStructure)
            {
                return;
            }
        }

        Assert.Fail("Tanker did not finish aligning.");
    }
}
