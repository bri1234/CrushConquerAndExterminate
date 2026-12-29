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
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the transport assembly of a modular vehicle.
/// </summary>
public sealed class TransportSystemTests
{
    /// <summary>The module-table index of the small Remnants transport assembly.</summary>
    private const int SmallTransportWeaponIndex = 0;

    /// <summary>The module-table index of the large Remnants transport assembly.</summary>
    private const int LargeTransportWeaponIndex = 3;

    /// <summary>The Remnants machine gunner, which takes one place.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>The Remnants dirt bike, which takes three places.</summary>
    private const int DirtBikeDefinitionId = 51;

    /// <summary>
    /// Verifies the capacity of every assembly against the module table.
    /// </summary>
    [Fact]
    public void OnlyTransportAssembliesOfferPlaces()
    {
        var map = CreateMap();
        foreach (PrototypeWeaponDefinition weapon in PrototypeWeaponCatalog.All)
        {
            MobileEntity unit = AddPrototype(map, weapon.WeaponIndex, 1, 1);
            int expected = weapon.WeaponIndex < 3 ? 5 : weapon.WeaponIndex < 6 ? 10 : 0;

            Assert.Equal(expected, TransportSystem.GetCapacity(unit));
            Assert.Equal(expected, TransportSystem.GetFreeCapacity(map, unit));
        }
    }

    /// <summary>
    /// Verifies the seat capacity every unit takes up as a passenger.
    /// </summary>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="expected">The expected number of places.</param>
    [Theory]
    [InlineData(GunnerDefinitionId, 1)]
    [InlineData(21, 1)]
    [InlineData(DirtBikeDefinitionId, 3)]
    [InlineData(53, 4)]
    [InlineData(52, 5)]
    [InlineData(55, 8)]
    [InlineData(57, 10)]
    [InlineData(124, 1000)]
    public void PassengerCostMatchesTheAnalyzedTable(int definitionId, int expected) =>
        Assert.Equal(expected, UnitDefinitionCatalog.Get(definitionId).TransportCost);

    /// <summary>
    /// Verifies that a small platform takes five infantry units and refuses the sixth.
    /// </summary>
    [Fact]
    public void SmallPlatformCarriesFivePassengers()
    {
        var map = CreateMap();
        MobileEntity transporter = AddPrototype(map, SmallTransportWeaponIndex, 5, 5);
        var transports = new TransportSystem(map);

        for (int index = 0; index < 6; index++)
        {
            Infantry passenger = AddInfantry(map, GunnerDefinitionId, 6, 5);
            passenger.AssignAction(
                UnitActionKind.EnterTransport,
                transporter.Id,
                transporter.Position);
            transports.AdvanceTick();
        }

        Assert.Equal(5, TransportSystem.GetPassengers(map, transporter).Count);
        Assert.Equal(0, TransportSystem.GetFreeCapacity(map, transporter));
    }

    /// <summary>
    /// Verifies that the places a vehicle takes are counted, not the number of passengers.
    /// </summary>
    [Fact]
    public void LargePlatformCountsPlacesRatherThanHeads()
    {
        var map = CreateMap();
        MobileEntity transporter = AddPrototype(map, LargeTransportWeaponIndex, 5, 5);
        MobileEntity bike = AddVehicle(map, DirtBikeDefinitionId, 6, 5);
        Board(map, transporter, bike);

        Assert.Equal(7, TransportSystem.GetFreeCapacity(map, transporter));
        Assert.Single(TransportSystem.GetPassengers(map, transporter));
    }

    /// <summary>
    /// Counts only living passengers belonging to the requested transporter.
    /// </summary>
    [Fact]
    public void FreeCapacityIgnoresDestroyedUnloadedAndOtherTransportPassengers()
    {
        var map = CreateMap();
        MobileEntity transporter = AddPrototype(map, LargeTransportWeaponIndex, 5, 5);
        MobileEntity otherTransporter = AddPrototype(map, LargeTransportWeaponIndex, 10, 5);
        MobileEntity bike = AddVehicle(map, DirtBikeDefinitionId, 6, 5);
        bike.SetContainerEntityId(transporter.Id);
        Infantry destroyed = AddInfantry(map, GunnerDefinitionId, 6, 6);
        destroyed.SetContainerEntityId(transporter.Id);
        destroyed.ApplyDamage(destroyed.MaximumHitPoints);
        Infantry otherPassenger = AddInfantry(map, GunnerDefinitionId, 10, 6);
        otherPassenger.SetContainerEntityId(otherTransporter.Id);
        AddInfantry(map, GunnerDefinitionId, 7, 5);

        Assert.Equal(7, TransportSystem.GetFreeCapacity(map, transporter));
        Assert.Equal(9, TransportSystem.GetFreeCapacity(map, otherTransporter));
    }

    /// <summary>
    /// Verifies that a passenger leaves the world while it rides.
    /// </summary>
    [Fact]
    public void PassengerLeavesTheWorldWhileItRides()
    {
        var map = CreateMap();
        MobileEntity transporter = AddPrototype(map, SmallTransportWeaponIndex, 5, 5);
        Infantry passenger = AddInfantry(map, GunnerDefinitionId, 6, 5);
        Board(map, transporter, passenger);

        Assert.True(passenger.IsLoaded);
        Assert.Equal(transporter.Id, passenger.ContainerEntityId);

        // The combat index is what targeting, line of sight and area damage all read.
        Assert.DoesNotContain(
            passenger,
            new CombatTickIndex(map).EnumerateDamageable(new Point(6, 5), 4));
    }

    /// <summary>
    /// Verifies that a left click on an owned transporter is answered as a boarding order.
    /// </summary>
    /// <remarks>
    /// The map viewport resolves a click on an entity through
    /// <see cref="UnitActionTargetResolver.Resolve"/>, so this is the gesture the player uses:
    /// select the units, click the transporter, and they walk over and get in.
    /// </remarks>
    [Fact]
    public void ClickingAnOwnedTransporterOrdersBoarding()
    {
        var map = CreateMap();
        MobileEntity transporter = AddPrototype(map, SmallTransportWeaponIndex, 5, 5);
        Infantry passenger = AddInfantry(map, GunnerDefinitionId, 15, 5);

        UnitActionTarget? action = UnitActionTargetResolver.Resolve(
            [passenger],
            localPlayerId: 1,
            transporter,
            match: null,
            map);

        Assert.Equal(UnitActionKind.EnterTransport, action?.Kind);
        Assert.Equal(transporter.Id, action?.TargetEntityId);
        Assert.Equal([passenger.Id], action?.ActorIds);
    }

    /// <summary>
    /// Verifies that a distant passenger walks to its transporter before boarding.
    /// </summary>
    [Fact]
    public void DistantPassengerApproachesBeforeBoarding()
    {
        var map = CreateMap();
        MobileEntity transporter = AddPrototype(map, SmallTransportWeaponIndex, 5, 5);
        Infantry passenger = AddInfantry(map, GunnerDefinitionId, 15, 5);
        passenger.AssignAction(UnitActionKind.EnterTransport, transporter.Id, transporter.Position);

        new TransportSystem(map).AdvanceTick();

        Assert.False(passenger.IsLoaded);
        Assert.Equal(transporter.Position, passenger.Destination);
    }

    /// <summary>
    /// Verifies that unloading puts every passenger back on a free tile.
    /// </summary>
    [Fact]
    public void UnloadingPutsPassengersBackOnTheMap()
    {
        var map = CreateMap();
        MobileEntity transporter = AddPrototype(map, SmallTransportWeaponIndex, 5, 5);
        Infantry first = AddInfantry(map, GunnerDefinitionId, 6, 5);
        Infantry second = AddInfantry(map, GunnerDefinitionId, 6, 6);
        Board(map, transporter, first);
        Board(map, transporter, second);
        Assert.Equal(3, TransportSystem.GetFreeCapacity(map, transporter));

        Assert.Equal(2, new TransportSystem(map).Unload(transporter));

        Assert.False(first.IsLoaded);
        Assert.False(second.IsLoaded);
        Assert.NotEqual(first.Position, second.Position);
        Assert.Equal(5, TransportSystem.GetFreeCapacity(map, transporter));
    }

    /// <summary>
    /// Verifies that an unloaded passenger stays where it was put down.
    /// </summary>
    /// <remarks>
    /// A passenger keeps the destination it had when it boarded. A transporter that drives off
    /// and unloads elsewhere would otherwise send everybody it carried straight back to the
    /// place they got on at.
    /// </remarks>
    [Fact]
    public void UnloadedPassengerDoesNotWalkBackToWhereItBoarded()
    {
        var map = CreateMap();
        MobileEntity transporter = AddPrototype(map, SmallTransportWeaponIndex, 5, 5);
        Infantry passenger = AddInfantry(map, GunnerDefinitionId, 6, 5);
        Board(map, transporter, passenger);
        transporter.PlaceAt(TilePosition(20, 20));

        Assert.Equal(1, new TransportSystem(map).Unload(transporter));

        Assert.Equal(passenger.Position, passenger.Destination);
        Assert.Empty(passenger.NavigationPath);
        Assert.True(EntityFootprint.AreAdjacent(passenger, transporter));
    }

    /// <summary>
    /// Verifies that a unit of another player and an aircraft stay outside.
    /// </summary>
    [Fact]
    public void ForeignUnitAndAircraftStayOutside()
    {
        var map = CreateMap();
        MobileEntity transporter = AddPrototype(map, LargeTransportWeaponIndex, 5, 5);
        Infantry foreign = AddInfantry(map, GunnerDefinitionId, 6, 5, ownerId: 2);
        MobileEntity fighter = AddUnit(map, 124, 6, 6, ownerId: 1);

        Assert.False(TransportSystem.CanCarry(map, transporter, foreign));
        Assert.False(TransportSystem.CanCarry(map, transporter, fighter));
    }

    /// <summary>
    /// Verifies that the passengers die with their transporter and are counted one by one.
    /// </summary>
    [Fact]
    public void PassengersDieWithTheirTransporter()
    {
        var map = CreateMap();
        MobileEntity transporter = AddPrototype(map, SmallTransportWeaponIndex, 5, 5);
        Infantry first = AddInfantry(map, GunnerDefinitionId, 6, 5);
        Infantry second = AddInfantry(map, GunnerDefinitionId, 6, 6);
        Board(map, transporter, first);
        Board(map, transporter, second);

        new DamageResolver(map).Apply(transporter, transporter.HitPoints);

        Assert.True(transporter.IsDestroyed);
        Assert.True(first.IsDestroyed);
        Assert.True(second.IsDestroyed);
        Assert.Null(first.ContainerEntityId);
    }

    /// <summary>
    /// Verifies that a loaded transporter survives a snapshot with the same hash.
    /// </summary>
    [Fact]
    public void PassengersSurviveASnapshotRoundTrip()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, 42);
        state.AttachGameplayMap(new GameMap(40, 40));
        MobileEntity transporter = AddPrototype(state.Map, SmallTransportWeaponIndex, 5, 5);
        Infantry passenger = AddInfantry(state.Map, GunnerDefinitionId, 6, 5);
        Board(state.Map, transporter, passenger);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));
        MobileEntity restoredTransporter = restored.Map.Entities
            .OfType<MobileEntity>()
            .Single(unit => unit.Id == transporter.Id);

        Assert.Equal(
            passenger.Id,
            Assert.Single(TransportSystem.GetPassengers(restored.Map, restoredTransporter)).Id);
        Assert.Equal(4, TransportSystem.GetFreeCapacity(restored.Map, restoredTransporter));
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>Creates an empty open map.</summary>
    /// <returns>The prepared map.</returns>
    private static GameMap CreateMap()
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(20260901);
        return map;
    }

    /// <summary>Lets one unit board a neighbouring transporter at once.</summary>
    /// <param name="map">The map holding both units.</param>
    /// <param name="transporter">The carrier.</param>
    /// <param name="passenger">The unit that boards.</param>
    private static void Board(GameMap map, MobileEntity transporter, MobileEntity passenger)
    {
        passenger.AssignAction(UnitActionKind.EnterTransport, transporter.Id, transporter.Position);
        new TransportSystem(map).AdvanceTick();
        Assert.True(passenger.IsLoaded);
    }

    /// <summary>Adds one modular vehicle at a tile position.</summary>
    /// <param name="map">The map receiving the vehicle.</param>
    /// <param name="weaponIndex">The module-table index of the upper assembly.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added vehicle.</returns>
    private static MobileEntity AddPrototype(GameMap map, int weaponIndex, int tileX, int tileY)
    {
        int definitionId = PrototypeChassisResolver.AllDefinitionIds.Single(candidate =>
            PrototypeChassisResolver.GetChassisSize(candidate) == PrototypeChassisSize.Small &&
            PrototypeChassisResolver.GetFactionColumn(candidate) ==
                weaponIndex % PrototypeModuleCatalog.FactionVariantCount);
        var configuration = new PrototypeConfiguration(PrototypeChassisSize.Small, weaponIndex);
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            TilePosition(tileX, tileY),
            ownerId: 1,
            Guid.NewGuid(),
            armorUpgradeLevel: 0,
            configuration.ToConfigurationWord());
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Adds one infantry unit at a tile position.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <returns>The added unit.</returns>
    private static Infantry AddInfantry(
        GameMap map,
        int definitionId,
        int tileX,
        int tileY,
        int ownerId = 1) =>
        (Infantry)AddUnit(map, definitionId, tileX, tileY, ownerId);

    /// <summary>Adds one vehicle at a tile position.</summary>
    /// <param name="map">The map receiving the vehicle.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The added vehicle.</returns>
    private static MobileEntity AddVehicle(GameMap map, int definitionId, int tileX, int tileY) =>
        AddUnit(map, definitionId, tileX, tileY, ownerId: 1);

    /// <summary>Adds one produced unit at a tile position.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="definitionId">The unit definition.</param>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <returns>The added unit.</returns>
    private static MobileEntity AddUnit(
        GameMap map,
        int definitionId,
        int tileX,
        int tileY,
        int ownerId)
    {
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            TilePosition(tileX, tileY),
            ownerId,
            Guid.NewGuid(),
            armorUpgradeLevel: 0);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Gets the centre of one map tile in world pixels.</summary>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The world position of the tile centre.</returns>
    private static FixedVector2 TilePosition(int tileX, int tileY) =>
        new(
            Fixed64.FromInt32(tileX * MapTile.WidthInPixels + (MapTile.WidthInPixels / 2)),
            Fixed64.FromInt32(tileY * MapTile.HeightInPixels + (MapTile.HeightInPixels / 2)));
}
