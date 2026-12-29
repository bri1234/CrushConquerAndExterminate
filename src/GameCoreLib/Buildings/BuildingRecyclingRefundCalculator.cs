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

using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Production;

namespace GameCoreLib.Buildings;

/// <summary>Calculates resource credits for recycled operational buildings.</summary>
internal static class BuildingRecyclingRefundCalculator
{
    /// <summary>
    /// Calculates 75 percent of the hit-point-adjusted base price. The fixed-point rounding and the free
    /// power-station tanker deduction are retained.
    /// </summary>
    /// <param name="structure">The operational structure being recycled.</param>
    /// <returns>The non-negative resource credit.</returns>
    internal static int Calculate(StructureEntity structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        if (structure.State != StructureState.Operational || structure.IsDestroyed)
        {
            return 0;
        }

        BuildingDefinition buildingDefinition = BuildingDefinitionCatalog.Get(structure.DefinitionId);
        int baseCost = GetBaseCost(buildingDefinition);
        int healthRatio = (int)(((long)structure.HitPoints << 8) / structure.MaximumHitPoints);
        int adjustedValue = (healthRatio * baseCost) >> 8;

        if (PowerStationTankerSpawner.GetTankerDefinitionId(structure.DefinitionId) is int tankerDefinitionId)
        {
            adjustedValue = Math.Max(
                0,
                adjustedValue - ProductionDefinitionCatalog.Get(tankerDefinitionId).Cost);
        }

        return (adjustedValue >> 2) + (adjustedValue >> 1);
    }

    /// <summary>
    /// Resolves the building price, falling back to the mobile source price for deployed-only buildings.
    /// </summary>
    /// <param name="definition">The building definition whose price is required.</param>
    /// <returns>The positive base price.</returns>
    private static int GetBaseCost(BuildingDefinition definition)
    {
        if (ProductionDefinitionCatalog.TryGet(
                definition.Id,
                out ProductionDefinition? buildingProduct))
        {
            return buildingProduct.Cost;
        }

        if (definition.DeploymentVehicleDefinitionId is int vehicleDefinitionId &&
            ProductionDefinitionCatalog.TryGet(
                vehicleDefinitionId,
                out ProductionDefinition? vehicleProduct))
        {
            return vehicleProduct.Cost;
        }

        throw new InvalidOperationException(
            $"Building definition {definition.Id} has no recycling base price.");
    }
}
