/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.
*/

using GameCoreLib.Entity;
using GameCoreLib.Map;

namespace GameCoreLib.Actions;

/// <summary>
/// Advances technician entry and the repair work retained by buildings.
/// </summary>
internal sealed class BuildingRepairSystem
{
    /// <summary>The blocked time after which a repair unit gives up on its building.</summary>
    /// <remarks>
    /// The same limit the tanker and repair-bay systems give a target. A repair unit that cannot
    /// reach the entry it was sent to has to fail visibly instead of standing in front of the
    /// building for the rest of the match.
    /// </remarks>
    private const int MaximumBlockedTargetTicks = 30;

    private readonly GameMap _map;

    /// <summary>
    /// Creates the deterministic repair system for one map.
    /// </summary>
    /// <param name="map">The map containing repair units and buildings.</param>
    internal BuildingRepairSystem(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
    }

    /// <summary>
    /// Applies existing repair work and advances every pending building entry once.
    /// </summary>
    internal void AdvanceTick()
    {
        foreach (StructureEntity building in _map.Entities
            .OfType<StructureEntity>()
            .OrderBy(building => building.Id))
        {
            building.AdvanceRepairOperations();
        }

        foreach (MobileEntity unit in _map.Entities
            .OfType<MobileEntity>()
            .Where(unit => unit.PendingActionKind == UnitActionKind.RepairBuilding &&
                BuildingRepairPolicy.CanRepair(unit, unit.OwnerId))
            .OrderBy(unit => unit.Id)
            .ToArray())
        {
            if (unit.TargetEntityId is Guid targetId &&
                _map.TryGetEntity(targetId, out GameEntity? target) && target is TechBunker)
            {
                continue;
            }

            AdvanceUnit(unit);
        }
    }

    /// <summary>
    /// Advances one pending unit from approach through entry to consumption.
    /// </summary>
    /// <param name="unit">The repair unit to advance.</param>
    private void AdvanceUnit(MobileEntity unit)
    {
        StructureEntity? target = unit.TargetEntityId is Guid targetId
            ? _map.Entities.OfType<StructureEntity>().FirstOrDefault(building => building.Id == targetId)
            : null;
        if (target is null ||
            !BuildingRepairPolicy.CanRepair(unit, unit.OwnerId) ||
            !BuildingRepairPolicy.CanRepair(target, unit.OwnerId))
        {
            unit.CancelBuildingRepairEntry();
            return;
        }

        if (unit.RepairEntryOrigin.HasValue)
        {
            if (unit.Position != unit.Destination)
            {
                GiveUpWhenBlocked(unit);
                return;
            }

            target.StartRepairOperation(unit.OwnerId);
            _map.RemoveEntity(unit);
            return;
        }

        if (unit.Position != unit.Destination)
        {
            GiveUpWhenBlocked(unit);
            return;
        }

        unit.BeginBuildingRepairEntry(
            BuildingRepairEntryResolver.ResolveEntryPosition(unit, target));
    }

    /// <summary>
    /// Cancels one repair order whose unit has been stuck on its way for too long.
    /// </summary>
    /// <param name="unit">The repair unit that has not arrived.</param>
    private static void GiveUpWhenBlocked(MobileEntity unit)
    {
        if (unit.BlockedMovementTicks >= MaximumBlockedTargetTicks)
        {
            unit.CancelBuildingRepairEntry();
        }
    }
}
