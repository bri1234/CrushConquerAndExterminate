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
using GameCoreLib.Enums;
using GameCoreLib.Production;

namespace GameCoreLib.Actions;

/// <summary>
/// Defines the shared actor and target rules of technician building repairs.
/// </summary>
public static class BuildingRepairPolicy
{
    /// <summary>
    /// Gets whether one living owned unit can perform a building repair.
    /// </summary>
    /// <param name="unit">The prospective repair unit.</param>
    /// <param name="playerId">The player issuing the repair order.</param>
    /// <returns>Whether the unit may perform the repair.</returns>
    public static bool CanRepair(MobileEntity unit, int playerId)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return unit.OwnerId == playerId &&
            !unit.IsDestroyed && !unit.IsDormant && !unit.IsLoaded &&
            UnitDefinitionCatalog.TryGet(unit.DefinitionId, out UnitDefinition? definition) &&
            definition.CanRepair;
    }

    /// <summary>
    /// Gets whether one owned building currently accepts a repair unit.
    /// </summary>
    /// <param name="building">The prospective repair target.</param>
    /// <param name="playerId">The player issuing the repair order.</param>
    /// <returns>Whether the building is an eligible damaged target.</returns>
    public static bool CanRepair(StructureEntity building, int playerId)
    {
        ArgumentNullException.ThrowIfNull(building);
        return building is Building or Tower && building.OwnerId == playerId &&
            building.State == StructureState.Operational &&
            !building.IsDestroyed &&
            building.HitPoints > 0 &&
            building.HitPoints < building.MaximumHitPoints;
    }
}
