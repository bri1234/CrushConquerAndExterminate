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

using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;

namespace GameAi.BuildingPlacement.Opening;

/// <summary>
/// Takes stock of the headquarters and the first oil extractor, each deployed or still on wheels.
/// </summary>
/// <remarks>
/// The stock is taken anew from every observation instead of being tracked through phases, so a resumed match
/// or a camp that stands only in part needs no code of its own: whatever already stands is simply done.
/// </remarks>
/// <param name="Headquarters">The own headquarters, or null while none stands.</param>
/// <param name="MobileHeadquarters">The own mobile headquarters, or null without one.</param>
/// <param name="OilExtractor">An own oil extractor, or null while none stands.</param>
/// <param name="MobileOilExtractor">An own mobile oil extractor, or null without one.</param>
public sealed record OpeningInventory(
    AiStructureObservation? Headquarters,
    AiMobileObservation? MobileHeadquarters,
    AiStructureObservation? OilExtractor,
    AiMobileObservation? MobileOilExtractor)
{
    /// <summary>Gets whether the headquarters needs no further action from the opening.</summary>
    public bool IsHeadquartersSettled => IsSettled(Headquarters, MobileHeadquarters);

    /// <summary>Gets whether the first oil extractor needs no further action from the opening.</summary>
    public bool IsOilExtractorSettled => IsSettled(OilExtractor, MobileOilExtractor);

    /// <summary>Gets whether neither the headquarters nor the first oil extractor needs further action.</summary>
    public bool IsComplete => IsHeadquartersSettled && IsOilExtractorSettled;

    /// <summary>Takes stock of the opening in one observation.</summary>
    /// <param name="world">The current world view.</param>
    /// <param name="buildings">The faction's camp buildings.</param>
    /// <returns>The deployed buildings and the vehicles still to deploy.</returns>
    public static OpeningInventory Take(AiWorldView world, CampBuildingSet buildings) =>
        new(
            FindStructure(world, buildings.HeadquartersDefinitionId),
            world.OwnUnitObservations.FirstOrDefault(unit => AiDeployableVehicles.IsMobileHeadquarters(unit.DefinitionId)),
            FindStructure(world, buildings.OilExtractorDefinitionId),
            world.OwnUnitObservations.FirstOrDefault(unit => AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId)));

    /// <summary>Finds an own structure of one definition, preferring one that has finished its transformation.</summary>
    /// <param name="world">The current world view.</param>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>The structure, or null when none stands.</returns>
    private static AiStructureObservation? FindStructure(AiWorldView world, int definitionId) =>
        world.OwnStructureObservations
            .Where(structure => structure.DefinitionId == definitionId)
            .OrderBy(structure => structure.State == StructureState.Transforming)
            .FirstOrDefault();

    /// <summary>Determines whether one part of the opening needs no further action.</summary>
    /// <remarks>
    /// A part is settled when its building stands and has finished transforming, or when it can no longer be
    /// deployed because neither the building nor its vehicle exists.
    /// </remarks>
    /// <param name="structure">The deployed building, if any.</param>
    /// <param name="vehicle">The vehicle that deploys into it, if any.</param>
    /// <returns>Whether the opening is done with this part.</returns>
    private static bool IsSettled(AiStructureObservation? structure, AiMobileObservation? vehicle) =>
        structure is null ? vehicle is null : structure.State != StructureState.Transforming;
}
