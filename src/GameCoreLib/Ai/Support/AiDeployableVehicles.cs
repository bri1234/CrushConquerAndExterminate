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

namespace GameCoreLib.Ai.Support;

/// <summary>
/// Recognizes the mobile vehicles that turn into a building.
/// </summary>
/// <remarks>
/// Both checks mirror the ones the simulation runs when it validates a deployment command, so a
/// computer player never proposes a transformation the state would reject. The sprite comparison
/// is what separates the deployable form of a vehicle from its already transforming one.
/// </remarks>
public static class AiDeployableVehicles
{
    /// <summary>
    /// Determines whether a vehicle is a mobile headquarters that deploys where it stands.
    /// </summary>
    /// <param name="vehicle">The vehicle to classify.</param>
    /// <returns>Whether the vehicle transforms into a directly constructed building.</returns>
    internal static bool IsMobileHeadquarters(Vehicle vehicle) =>
        TryGetDeployedBuilding(vehicle, out BuildingDefinition? definition) &&
        !definition.RequiresOilPatch &&
        definition.SupportsCreationMethod(BuildingCreationMethod.DirectConstruction);

    /// <summary>
    /// Determines whether a vehicle is a mobile oil extractor that needs an oil source.
    /// </summary>
    /// <param name="vehicle">The vehicle to classify.</param>
    /// <returns>Whether the vehicle transforms into a drillrig.</returns>
    internal static bool IsMobileOilExtractor(Vehicle vehicle) =>
        TryGetDeployedBuilding(vehicle, out BuildingDefinition? definition) &&
        definition.RequiresOilPatch;

    /// <summary>
    /// Determines whether a vehicle definition deploys into a headquarters.
    /// </summary>
    /// <remarks>
    /// This classifies a definition, not a moment: it says what the vehicle is for, not whether
    /// this particular vehicle may transform right now. Legality per position is
    /// <see cref="AiSpatialQueries.EvaluateDeploymentSite"/>.
    /// </remarks>
    /// <param name="vehicleDefinitionId">The vehicle definition identifier.</param>
    /// <returns>Whether the definition maps to a directly constructed building.</returns>
    public static bool IsMobileHeadquarters(int vehicleDefinitionId) =>
        BuildingDefinitionCatalog.TryGetByDeploymentVehicleId(
            vehicleDefinitionId,
            out BuildingDefinition? definition) &&
        !definition.RequiresOilPatch &&
        definition.SupportsCreationMethod(BuildingCreationMethod.DirectConstruction);

    /// <summary>
    /// Determines whether a vehicle definition deploys into an oil extractor.
    /// </summary>
    /// <param name="vehicleDefinitionId">The vehicle definition identifier.</param>
    /// <returns>Whether the definition maps to a building needing an oil source.</returns>
    public static bool IsMobileOilExtractor(int vehicleDefinitionId) =>
        BuildingDefinitionCatalog.TryGetByDeploymentVehicleId(
            vehicleDefinitionId,
            out BuildingDefinition? definition) &&
        definition.RequiresOilPatch;

    /// <summary>
    /// Resolves the building a vehicle in its deployable form turns into.
    /// </summary>
    /// <param name="vehicle">The vehicle to resolve.</param>
    /// <param name="definition">Receives the mapped building definition.</param>
    /// <returns>Whether the vehicle currently has a deployable form.</returns>
    private static bool TryGetDeployedBuilding(
        Vehicle vehicle,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out BuildingDefinition? definition)
    {
        ArgumentNullException.ThrowIfNull(vehicle);
        return BuildingDefinitionCatalog.TryGetByDeploymentVehicleId(
                vehicle.DefinitionId,
                out definition) &&
            definition.DeploymentVehicleSpriteId == vehicle.SpriteId;
    }
}
