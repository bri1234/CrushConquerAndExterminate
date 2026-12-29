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
using GameCoreLib.Navigation;

namespace GameCoreLib.Production;

/// <summary>Places completed mobile products on the map and prepares their producer exit and rally movement.</summary>
internal sealed class ProducedUnitDeployer
{
    /// <summary>
    /// The longest a finished unit may spend walking out of its producer.
    /// </summary>
    /// <remarks>
    /// The walk covers a few tiles at most. The limit keeps a unit whose doorway is blocked
    /// from standing inside the building: when it expires the unit is placed on its exit cell.
    /// </remarks>
    private const int ProducerExitTimeoutTicks = GameRules.TicksPerSecond * 3;

    private readonly GameMap _map;

    /// <summary>Creates the deployment service for the map currently used by production.</summary>
    internal ProducedUnitDeployer(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
    }

    /// <summary>Creates a completed unit at its producer without changing payment or queue progress.</summary>
    /// <param name="entityId">The deterministic identifier supplied by production or a debug command.</param>
    /// <param name="player">The unit owner's current economy and upgrade state.</param>
    /// <param name="producer">The validated operational building that owns the product.</param>
    /// <param name="product">The completed mobile product definition.</param>
    /// <param name="prototypeConfigurationWord">The optional prototype module configuration.</param>
    /// <returns>False when no free exit position exists and production must retry the paid copy.</returns>
    internal bool TryDeploy(
        Guid entityId,
        PlayerProductionState player,
        Building producer,
        ProductionDefinition product,
        int prototypeConfigurationWord)
    {
        UnitDefinition unitDefinition = UnitDefinitionCatalog.Get(product.DefinitionId);
        if (GetSpawnPosition(producer, unitDefinition) is not FixedVector2 exitPosition)
        {
            return false;
        }

        // A ground unit starts in the doorway and walks out; an aircraft is lifted off the pad
        // and has no way through a door. A unit that has not cleared the doorway yet keeps the
        // next one out of it, so the next one starts on its exit cell instead of on top of it.
        FixedVector2 doorPosition = BuildingDoorCatalog.GetDoorPosition(
            producer.DefinitionId,
            producer.Position);
        bool walksOut = unitDefinition.MovementType != UnitMovementType.Air &&
            BuildingDoorCatalog.TryGetDoor(producer.DefinitionId, out _) &&
            new UnitSpawnPositionResolver(_map).IsClearOfUnits(unitDefinition, doorPosition);
        FixedVector2 spawnPosition = walksOut ? doorPosition : exitPosition;

        int armorLevel = product.Kind is ProductionProductKind.Vehicle or
            ProductionProductKind.Aircraft or ProductionProductKind.Prototype
            ? WeaponsBuildingLevel.Get(_map, player.PlayerId)
            : 0;
        MobileEntity unit = UnitFactory.Create(
            unitDefinition,
            spawnPosition,
            player.PlayerId,
            entityId,
            armorLevel,
            prototypeConfigurationWord);
        if (_map.TryGetEntity(entityId, out _))
        {
            throw new InvalidOperationException($"Produced entity identifier {entityId} is already in use.");
        }

        if (walksOut)
        {
            unit.BeginLeavingProducer(exitPosition, ProducerExitTimeoutTicks);
        }

        // The gathering point is the unit's own order, so it survives the walk out of the
        // door: leaving ends at the exit cell and the unit carries on from there.
        if (producer.RallyPoint is FixedVector2 rallyPoint)
        {
            unit.AssignRallyPointDestination(rallyPoint, walksOut);
        }

        _map.AddEntity(unit);
        return true;
    }

    /// <summary>
    /// Selects the free cell outside the producer that a finished unit leaves towards.
    /// </summary>
    /// <param name="producer">The building that finished the unit.</param>
    /// <param name="unitDefinition">The completed unit definition.</param>
    /// <returns>The free anchor position, or <see langword="null"/> when the area is blocked.</returns>
    /// <remarks>
    /// The search starts at the door, so a unit comes out at the gate instead of at whichever
    /// corner of the footprint the scan happens to reach first.
    /// </remarks>
    private FixedVector2? GetSpawnPosition(Building producer, UnitDefinition unitDefinition)
    {
        Point anchor = UnitNavigationGrid.GetContainingCell(producer.Position);
        Rectangle sourceBounds = BuildingDefinitionCatalog
            .Get(producer.DefinitionId)
            .Footprint
            .GetTileBounds(anchor.X, anchor.Y);
        FixedVector2? door =
            BuildingDoorCatalog.TryGetDoor(producer.DefinitionId, out FixedVector2 doorOffset)
                ? new FixedVector2(
                    producer.Position.X + doorOffset.X,
                    producer.Position.Y + doorOffset.Y)
                : null;
        return new UnitSpawnPositionResolver(_map).FindNearestFreePosition(
            unitDefinition,
            sourceBounds,
            door);
    }
}
