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
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the deterministic command that sets and clears where the finished units of a
/// building gather.
/// </summary>
public sealed class ProducerRallyPointCommandTests
{
    /// <summary>The Remnants barracks, which produces infantry.</summary>
    private const int BarracksDefinitionId = 75;

    /// <summary>The Remnants power station, which produces nothing mobile.</summary>
    private const int PowerStationDefinitionId = 84;

    /// <summary>
    /// Sets a gathering point, carries it through a snapshot, and clears it again.
    /// </summary>
    [Fact]
    public void TheCommandSetsAndClearsTheGatheringPoint()
    {
        (LockstepGameState state, Building barracks) = CreateBarracks();
        FixedVector2 rallyPoint = FixedVector2.FromPixels(280, 200);
        GameCommand set = GameCommand.SetProducerRallyPoint(
            1,
            1,
            barracks.Id,
            rallyPoint,
            isSet: true);

        Assert.Null(barracks.RallyPoint);
        Assert.True(state.IsCommandValid(set));
        state.ApplyTick(1, [set]);

        Assert.Equal(rallyPoint, barracks.RallyPoint);
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        Building restoredBarracks = Assert.Single(
            restored.Map.Entities.OfType<Building>(),
            candidate => candidate.Id == barracks.Id);
        Assert.Equal(rallyPoint, restoredBarracks.RallyPoint);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));

        GameCommand clear = GameCommand.SetProducerRallyPoint(
            1,
            2,
            barracks.Id,
            FixedVector2.Zero,
            isSet: false);
        Assert.True(state.IsCommandValid(clear));
        state.ApplyTick(2, [clear]);

        Assert.Null(barracks.RallyPoint);
    }

    /// <summary>
    /// Rejects a gathering point on a building that produces no mobile units.
    /// </summary>
    [Fact]
    public void ABuildingWithoutMobileProductsIsRejected()
    {
        (LockstepGameState state, Building powerStation) =
            CreateBuilding(PowerStationDefinitionId);

        Assert.False(powerStation.ProducesMobileUnits);
        Assert.False(state.IsCommandValid(GameCommand.SetProducerRallyPoint(
            1,
            1,
            powerStation.Id,
            FixedVector2.FromPixels(200, 200),
            isSet: true)));
    }

    /// <summary>
    /// Rejects a gathering point set by a player who does not own the building.
    /// </summary>
    [Fact]
    public void AForeignBuildingIsRejected()
    {
        (LockstepGameState state, Building barracks) = CreateBarracks();

        Assert.False(state.IsCommandValid(GameCommand.SetProducerRallyPoint(
            2,
            1,
            barracks.Id,
            FixedVector2.FromPixels(200, 200),
            isSet: true)));
    }

    /// <summary>
    /// Rejects a gathering point outside the map.
    /// </summary>
    [Fact]
    public void AGatheringPointOutsideTheMapIsRejected()
    {
        (LockstepGameState state, Building barracks) = CreateBarracks();

        Assert.False(state.IsCommandValid(GameCommand.SetProducerRallyPoint(
            1,
            1,
            barracks.Id,
            FixedVector2.FromPixels(-32, 200),
            isSet: true)));
        Assert.False(state.IsCommandValid(GameCommand.SetProducerRallyPoint(
            1,
            2,
            barracks.Id,
            FixedVector2.FromPixels(10_000, 200),
            isSet: true)));
    }

    /// <summary>Creates a state with one operational barracks owned by player one.</summary>
    /// <returns>The state and its barracks.</returns>
    private static (LockstepGameState State, Building Barracks) CreateBarracks() =>
        CreateBuilding(BarracksDefinitionId);

    /// <summary>Creates a state with one operational building owned by player one.</summary>
    /// <param name="definitionId">The building definition to construct.</param>
    /// <returns>The state and its building.</returns>
    private static (LockstepGameState State, Building Building) CreateBuilding(int definitionId)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 4711);
        state.AttachGameplayMap(new GameMap(16, 16));
        var system = new BuildingSystem(state.Map);
        var building = (Building)system.StartDirectConstruction(
            new Guid($"00000000-0000-0000-0000-0000000{definitionId:D5}"),
            definitionId,
            FixedVector2.FromPixels(
                5 * MapTile.WidthInPixels,
                5 * MapTile.HeightInPixels),
            ownerId: 1);
        int duration = BuildingDefinitionCatalog.Get(definitionId).ConstructionDurationTicks;
        for (int tick = 0; tick < duration; tick++)
        {
            system.AdvanceTick();
        }

        return (state, building);
    }
}
