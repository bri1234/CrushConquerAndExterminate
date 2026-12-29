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

namespace GameCoreLib.Economy;

/// <summary>
/// Resolves faction-specific structures that can service a tanker.
/// </summary>
internal static class TankerTargetPolicy
{
    /// <summary>
    /// Gets whether a living operational building can service the tanker.
    /// </summary>
    /// <param name="tanker">The faction-specific tanker.</param>
    /// <param name="building">The prospective owned structure.</param>
    /// <returns>Whether the building is a compatible oil extractor or power station.</returns>
    internal static bool IsCompatible(Vehicle tanker, Building building) =>
        tanker.IsTanker &&
        tanker.OwnerId == building.OwnerId &&
        building.State == StructureState.Operational &&
        !building.IsDestroyed &&
        (IsOilExtractor(tanker, building) || IsPowerStation(tanker, building));

    /// <summary>
    /// Gets whether a building is the tanker's faction-specific oil extractor.
    /// </summary>
    /// <param name="tanker">The faction-specific tanker.</param>
    /// <param name="building">The prospective structure.</param>
    /// <returns>Whether the definitions form an oil-extractor pair.</returns>
    internal static bool IsOilExtractor(Vehicle tanker, Building building) =>
        building.DefinitionId == GetCompatibleStructureDefinitionId(tanker, powerStation: false);

    /// <summary>
    /// Gets whether a building is the tanker's faction-specific power station.
    /// </summary>
    /// <param name="tanker">The faction-specific tanker.</param>
    /// <param name="building">The prospective structure.</param>
    /// <returns>Whether the definitions form a power-station pair.</returns>
    internal static bool IsPowerStation(Vehicle tanker, Building building) =>
        building.DefinitionId == GetCompatibleStructureDefinitionId(tanker, powerStation: true);

    /// <summary>
    /// Maps one tanker definition to its compatible structure definition.
    /// </summary>
    /// <param name="tanker">The faction-specific tanker.</param>
    /// <param name="powerStation">Whether to return the power station instead of the oil extractor.</param>
    /// <returns>The compatible structure definition identifier.</returns>
    internal static int GetCompatibleStructureDefinitionId(Vehicle tanker, bool powerStation) =>
        TryGetCompatibleStructureDefinitionId(
            tanker.DefinitionId,
            powerStation,
            out int definitionId)
            ? definitionId
            : throw new InvalidOperationException(
                $"Vehicle definition {tanker.DefinitionId} is not a tanker.");

    /// <summary>
    /// Determines whether a vehicle definition is one of the faction tankers.
    /// </summary>
    /// <param name="vehicleDefinitionId">The vehicle definition identifier.</param>
    /// <returns>Whether the definition transports oil.</returns>
    internal static bool IsTankerDefinition(int vehicleDefinitionId) =>
        vehicleDefinitionId is >= 48 and <= 50;

    /// <summary>
    /// Maps one tanker definition to its compatible structure definition.
    /// </summary>
    /// <param name="tankerDefinitionId">The tanker definition identifier.</param>
    /// <param name="powerStation">Whether to map the power station instead of the oil extractor.</param>
    /// <param name="definitionId">Receives the compatible structure definition.</param>
    /// <returns>Whether the definition is a tanker at all.</returns>
    internal static bool TryGetCompatibleStructureDefinitionId(
        int tankerDefinitionId,
        bool powerStation,
        out int definitionId)
    {
        definitionId = tankerDefinitionId switch
        {
            48 => powerStation ? 84 : 87,
            49 => powerStation ? 85 : 88,
            50 => powerStation ? 86 : 89,
            _ => 0,
        };
        return definitionId != 0;
    }

    /// <summary>
    /// Determines whether a tanker and a structure definition form a serviceable pair.
    /// </summary>
    /// <param name="tankerDefinitionId">The tanker definition identifier.</param>
    /// <param name="buildingDefinitionId">The prospective structure definition identifier.</param>
    /// <returns>Whether the definitions pair as oil extractor or power station.</returns>
    internal static bool IsCompatible(int tankerDefinitionId, int buildingDefinitionId) =>
        (TryGetCompatibleStructureDefinitionId(
                tankerDefinitionId,
                powerStation: false,
                out int extractorId) &&
            extractorId == buildingDefinitionId) ||
        (TryGetCompatibleStructureDefinitionId(
                tankerDefinitionId,
                powerStation: true,
                out int powerStationId) &&
            powerStationId == buildingDefinitionId);
}
