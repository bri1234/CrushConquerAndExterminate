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

namespace GameCoreLib.Actions;

/// <summary>
/// Completes pending mobile oil-extractor deployment actions at their oil patches.
/// </summary>
internal sealed class OilExtractorDeploymentSystem
{
    /// <summary>The blocked time after which a vehicle gives up on its oil source.</summary>
    /// <remarks>
    /// The same limit the tanker and repair-bay systems give a target. A vehicle that cannot
    /// reach the source it was sent to — because another unit stands on it, or because the last
    /// step is one the navigation cannot plan — has to fail visibly instead of waiting there for
    /// the rest of the match.
    /// </remarks>
    private const int MaximumBlockedTargetTicks = 30;

    private readonly GameMap _map;

    /// <summary>
    /// Creates the deployment system for one deterministic map.
    /// </summary>
    /// <param name="map">The map containing vehicles and oil patches.</param>
    internal OilExtractorDeploymentSystem(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
    }

    /// <summary>
    /// Deploys every eligible vehicle that has reached its selected oil patch.
    /// </summary>
    internal void AdvanceTick()
    {
        var buildings = new BuildingSystem(_map);
        foreach (Vehicle vehicle in _map.Entities
            .OfType<Vehicle>()
            .Where(vehicle => vehicle.PendingActionKind == UnitActionKind.DeployOilExtractor)
            .OrderBy(vehicle => vehicle.Id)
            .ToArray())
        {
            OilPatch? oilPatch = vehicle.TargetEntityId is Guid targetId
                ? _map.Entities.OfType<OilPatch>().FirstOrDefault(patch => patch.Id == targetId)
                : null;
            if (oilPatch is null)
            {
                vehicle.ClearPendingAction();
                continue;
            }

            if (vehicle.Position != oilPatch.Position)
            {
                if (!vehicle.IsLeavingProducer &&
                    vehicle.BlockedMovementTicks >= MaximumBlockedTargetTicks)
                {
                    vehicle.ClearPendingAction();
                }

                continue;
            }

            if (!BuildingDefinitionCatalog.TryGetByDeploymentVehicleId(
                    vehicle.DefinitionId,
                    out BuildingDefinition? definition))
            {
                vehicle.ClearPendingAction();
                continue;
            }

            Point anchorCell = oilPatch.AnchorCell;
            FixedVector2 extractorPosition = definition.Footprint.GetAnchorPosition(
                anchorCell.X,
                anchorCell.Y);
            if (buildings.CanDeployVehicleAt(vehicle.Id, extractorPosition))
            {
                buildings.DeployVehicleAt(vehicle.Id, extractorPosition);
            }
            else
            {
                vehicle.ClearPendingAction();
            }
        }
    }
}
