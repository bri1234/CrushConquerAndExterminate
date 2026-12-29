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

using GameApp.GameScreen;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using Microsoft.Xna.Framework;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies the occupancy a selected transport prototype reports to the overlay.
/// </summary>
public sealed class TransportSelectionStatusTests
{
    /// <summary>The module-table index of the small Remnants transport assembly.</summary>
    private const int TransportWeaponIndex = 0;

    /// <summary>The module-table index of the Remnants radar assembly.</summary>
    private const int RadarWeaponIndex = 9;

    /// <summary>
    /// Verifies that an empty transporter reports all of its places as free.
    /// </summary>
    [Fact]
    public void EmptyTransporterReportsItsCapacity()
    {
        var map = new GameMap(20, 20);
        MobileEntity transporter = AddPrototype(map, TransportWeaponIndex, 1);

        EntitySelectionStatus status = EntitySelectionStatusResolver.Resolve(
            transporter,
            new Dictionary<int, PlayerProductionState>(),
            map: map);

        Assert.Equal(5, status.TransportCapacity);
        Assert.Equal(0, status.UsedTransportCapacity);
    }

    /// <summary>
    /// Verifies that a loaded transporter reports the places its passengers take.
    /// </summary>
    [Fact]
    public void LoadedTransporterReportsUsedPlaces()
    {
        var map = new GameMap(20, 20);
        MobileEntity transporter = AddPrototype(map, TransportWeaponIndex, 1);
        AddInfantry(map, 2).SetContainerEntityId(transporter.Id);
        AddInfantry(map, 3).SetContainerEntityId(transporter.Id);

        EntitySelectionStatus status = EntitySelectionStatusResolver.Resolve(
            transporter,
            new Dictionary<int, PlayerProductionState>(),
            map: map);

        Assert.Equal(5, status.TransportCapacity);
        Assert.Equal(2, status.UsedTransportCapacity);
    }

    /// <summary>
    /// Verifies that a vehicle without a transport assembly shows no occupancy at all.
    /// </summary>
    [Fact]
    public void UnitWithoutTransportAssemblyShowsNoOccupancy()
    {
        var map = new GameMap(20, 20);
        MobileEntity radar = AddPrototype(map, RadarWeaponIndex, 1);

        EntitySelectionStatus status = EntitySelectionStatusResolver.Resolve(
            radar,
            new Dictionary<int, PlayerProductionState>(),
            map: map);

        Assert.Null(status.TransportCapacity);
        Assert.Null(status.UsedTransportCapacity);
    }

    /// <summary>
    /// Verifies that an air transport reports its ten places just like a transport assembly.
    /// </summary>
    [Fact]
    public void AirTransportReportsItsPlaces()
    {
        var map = new GameMap(20, 20);
        MobileEntity transport = AddAirTransport(map, 4);
        AddInfantry(map, 5).SetContainerEntityId(transport.Id);

        EntitySelectionStatus status = EntitySelectionStatusResolver.Resolve(
            transport,
            new Dictionary<int, PlayerProductionState>(),
            map: map);

        Assert.Equal(10, status.TransportCapacity);
        Assert.Equal(1, status.UsedTransportCapacity);
    }

    /// <summary>
    /// Verifies that a unit reports the stops of its route and its route identifier.
    /// </summary>
    [Fact]
    public void UnitReportsTheRouteItStillHasToDrive()
    {
        var map = new GameMap(20, 20);
        MobileEntity walker = AddInfantry(map, 6);
        MobileEntity idler = AddInfantry(map, 7);
        walker.AppendRouteWaypoint(FixedVector2.FromPixels(320, 64), pathId: 3);
        walker.AppendRouteWaypoint(FixedVector2.FromPixels(320, 320), pathId: 3);

        EntitySelectionStatus walkerStatus = EntitySelectionStatusResolver.Resolve(
            walker,
            new Dictionary<int, PlayerProductionState>(),
            map: map);
        EntitySelectionStatus idlerStatus = EntitySelectionStatusResolver.Resolve(
            idler,
            new Dictionary<int, PlayerProductionState>(),
            map: map);

        Assert.Equal(
            [new Point(320, 64), new Point(320, 320)],
            walkerStatus.RoutePoints);
        Assert.Equal(3u, walkerStatus.RoutePathId);
        Assert.Null(idlerStatus.RoutePoints);
        Assert.Equal(0u, idlerStatus.RoutePathId);
    }

    /// <summary>
    /// Verifies that the occupancy is left out when the caller has no map to count with.
    /// </summary>
    [Fact]
    public void OccupancyNeedsTheMap()
    {
        var map = new GameMap(20, 20);
        MobileEntity transporter = AddPrototype(map, TransportWeaponIndex, 1);

        EntitySelectionStatus status = EntitySelectionStatusResolver.Resolve(
            transporter,
            new Dictionary<int, PlayerProductionState>());

        Assert.Null(status.TransportCapacity);
    }

    /// <summary>Adds one modular vehicle to the map.</summary>
    /// <param name="map">The map receiving the vehicle.</param>
    /// <param name="weaponIndex">The module-table index of the upper assembly.</param>
    /// <param name="idSeed">The deterministic identifier seed.</param>
    /// <returns>The added vehicle.</returns>
    private static MobileEntity AddPrototype(GameMap map, int weaponIndex, int idSeed)
    {
        int definitionId = PrototypeChassisResolver.AllDefinitionIds.Single(candidate =>
            PrototypeChassisResolver.GetChassisSize(candidate) == PrototypeChassisSize.Small &&
            PrototypeChassisResolver.GetFactionColumn(candidate) ==
                weaponIndex % PrototypeModuleCatalog.FactionVariantCount);
        var configuration = new PrototypeConfiguration(PrototypeChassisSize.Small, weaponIndex);
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(definitionId),
            FixedVector2.FromPixels(160, 160),
            ownerId: 1,
            CreateId(idSeed),
            armorUpgradeLevel: 0,
            configuration.ToConfigurationWord());
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Adds one Remnants transport aircraft to the map.</summary>
    /// <param name="map">The map receiving the aircraft.</param>
    /// <param name="idSeed">The deterministic identifier seed.</param>
    /// <returns>The added aircraft.</returns>
    private static MobileEntity AddAirTransport(GameMap map, int idSeed)
    {
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(130),
            FixedVector2.FromPixels(160, 160),
            ownerId: 1,
            CreateId(idSeed),
            armorUpgradeLevel: 0);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Adds one machine gunner to the map.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="idSeed">The deterministic identifier seed.</param>
    /// <returns>The added unit.</returns>
    private static MobileEntity AddInfantry(GameMap map, int idSeed)
    {
        MobileEntity unit = UnitFactory.Create(
            UnitDefinitionCatalog.Get(6),
            FixedVector2.FromPixels(192, 160),
            ownerId: 1,
            CreateId(idSeed),
            armorUpgradeLevel: 0);
        map.AddEntity(unit);
        return unit;
    }

    /// <summary>Creates a reproducible entity identifier.</summary>
    /// <param name="seed">The small positive seed.</param>
    /// <returns>The identifier.</returns>
    private static Guid CreateId(int seed) =>
        new($"00000000-0000-0000-0000-0000000000{seed:D2}");
}
