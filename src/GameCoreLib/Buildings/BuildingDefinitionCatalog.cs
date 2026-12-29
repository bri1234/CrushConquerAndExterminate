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

using System.Diagnostics.CodeAnalysis;

namespace GameCoreLib.Buildings;

/// <summary>Provides the regular building definitions.</summary>
public static class BuildingDefinitionCatalog
{
    /// <summary>
    /// The CCS sprite identifier containing all building shadows.
    /// </summary>
    public const int ShadowSpriteId = 3;

    private const BuildingCreationMethod Direct = BuildingCreationMethod.DirectConstruction;
    private const BuildingCreationMethod Deployed = BuildingCreationMethod.VehicleDeployment;
    private const BuildingCreationMethod DirectOrDeployed = Direct | Deployed;

    private static readonly IReadOnlyList<BuildingDefinition> DefinitionList = Array.AsReadOnly(
    [
        Normal(72, 188, 10000, 60, 0, 6, 7, 8, [2, 3, 4, 5, 1], DirectOrDeployed, 42, 237,
            Transformation(16, 0x1DD867)),
        Normal(73, 37, 10000, 60, 37, 6, 7, 8, [1, 2, 3, 4, 5], DirectOrDeployed, 43, 84,
            Transformation(5, 0x100000)),
        Normal(74, 116, 10000, 60, 8, 6, 7, 8, [1, 2, 3, 4, 5], DirectOrDeployed, 44, 160,
            Transformation(12, 0x100000)),
        Normal(75, 183, 4000, 30, 1, 5, 6, 7),
        Normal(76, 32, 4000, 30, 29, 5, 6, 7),
        Normal(77, 111, 4000, 30, 9, 7, 5, 6),
        Normal(78, 187, 6000, 30, 2, 5, 6, 7),
        Normal(79, 36, 6000, 30, 33, 5, 6, 7),
        Normal(80, 115, 6000, 30, 10, 5, 6, 7),
        Normal(81, 182, 5000, 45, 3, 5, 6, 7),
        Normal(82, 31, 5000, 45, 28, 5, 6, 7),
        Normal(83, 110, 5000, 45, 11, 5, 6, 7),
        Normal(84, 189, 6000, 80, 5, 5, 6, 7),
        Normal(85, 38, 6000, 80, 34, 5, 6, 7),
        Normal(86, 117, 6000, 80, 14, 5, 6, 7),
        Normal(87, 186, 5000, 8, 43, 8, 6, 7, [1, 2, 3, 4, 5], Deployed, 45, 236,
            Transformation(34, 0x1DD867)),
        Normal(88, 35, 5000, 8, 32, 6, 7, 8, [1, 2, 3, 4, 5], Deployed, 46, 83,
            Transformation(5, 0x0978D4)),
        Normal(89, 114, 5000, 8, 17, 8, 6, 7, [1, 2, 3, 4, 5], Deployed, 47, 159,
            Transformation(11, 0x100000)),
        Normal(90, 185, 5000, 60, 4, 5, 6, 7),
        Normal(91, 34, 5000, 60, 31, 5, 6, 7),
        Normal(92, 113, 5000, 60, 12, 5, 6, 7),
        Normal(93, 184, 1500, 30, 44, 7, 5, 6),
        Normal(94, 33, 1500, 30, 30, 5, 6, 7),
        Normal(95, 112, 1500, 30, 13, 7, 5, 6),
        Normal(96, 190, 5000, 45, 7, 5, 6, 7),
        Normal(97, 39, 5000, 45, 35, 5, 6, 7),
        Normal(98, 118, 5000, 45, 16, 5, 6, 7),
        Normal(99, 191, 5000, 30, 6, 5, 6, 7),
        Normal(100, 40, 5000, 30, 36, 5, 6, 7),
        Normal(101, 119, 5000, 30, 15, 5, 6, 7),
        Normal(102, 23, 4000, 60, 38, 5, 8, 9, specialAnimationIndices: [6, 7]),
        Tower(103, 217, 1000, 15, 18, 218),
        Tower(104, 65, 1000, 15, 39, 66),
        Tower(105, 144, 1000, 15, 23, 145),
        Tower(106, 219, 1500, 30, 19, 220),
        Tower(107, 67, 1500, 30, 40, 68),
        Tower(108, 146, 1500, 30, 25, 147),
        Tower(109, 221, 1500, 45, 21, 222),
        Tower(110, 69, 1500, 45, 41, 70),
        Tower(111, 148, 1500, 45, 24, 149),
        Tower(112, 223, 2000, 60, 20, 224),
        Tower(113, 71, 2000, 60, 42, 72),
        Tower(114, 150, 2000, 60, 26, 151),
        Wall(115, 249, 500, 5),
        Wall(116, 95, 500, 5),
        Wall(117, 176, 500, 5),
        Barrier(118, 250, 7500, 15, 22),
        Barrier(119, 96, 7500, 15, 27),
        Barrier(120, 177, 7500, 15, 27),
    ]);

    private static readonly IReadOnlyDictionary<int, BuildingDefinition> DefinitionsById =
        DefinitionList.ToDictionary(definition => definition.Id);
    private static readonly IReadOnlyDictionary<int, BuildingDefinition> DefinitionsBySpriteId =
        DefinitionList.ToDictionary(definition => definition.SpriteId);

    private static readonly IReadOnlyDictionary<int, BuildingDefinition> DefinitionsByDeploymentVehicleId =
        DefinitionList
            .Where(definition => definition.DeploymentVehicleDefinitionId.HasValue)
            .ToDictionary(definition => definition.DeploymentVehicleDefinitionId!.Value);

    /// <summary>
    /// Gets all regular building definitions ordered by identifier.
    /// </summary>
    public static IReadOnlyList<BuildingDefinition> All => DefinitionList;

    /// <summary>
    /// Gets a regular building definition by its stable identifier.
    /// </summary>
    /// <param name="definitionId">The building-definition identifier.</param>
    /// <returns>The matching definition.</returns>
    /// <exception cref="KeyNotFoundException">No regular building has the identifier.</exception>
    public static BuildingDefinition Get(int definitionId) => DefinitionsById[definitionId];

    /// <summary>
    /// Tries to get a regular building definition by its stable identifier.
    /// </summary>
    /// <param name="definitionId">The building-definition identifier.</param>
    /// <param name="definition">Receives the matching definition.</param>
    /// <returns><see langword="true"/> when the definition exists.</returns>
    public static bool TryGet(
        int definitionId,
        [NotNullWhen(true)] out BuildingDefinition? definition) =>
        DefinitionsById.TryGetValue(definitionId, out definition);

    /// <summary>
    /// Tries to get a regular building definition by its primary CCS sprite identifier.
    /// </summary>
    /// <param name="spriteId">The primary CCS sprite identifier.</param>
    /// <param name="definition">Receives the matching definition.</param>
    /// <returns><see langword="true"/> when exactly one regular building uses the sprite.</returns>
    public static bool TryGetBySpriteId(
        int spriteId,
        [NotNullWhen(true)] out BuildingDefinition? definition)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(spriteId);
        return DefinitionsBySpriteId.TryGetValue(spriteId, out definition);
    }

    /// <summary>
    /// Gets the building deployed by one mobile-unit definition.
    /// </summary>
    /// <param name="vehicleDefinitionId">The source mobile-unit definition identifier.</param>
    /// <returns>The target building definition.</returns>
    /// <exception cref="KeyNotFoundException">The mobile unit cannot deploy a building.</exception>
    public static BuildingDefinition GetByDeploymentVehicleId(int vehicleDefinitionId) =>
        DefinitionsByDeploymentVehicleId[vehicleDefinitionId];

    /// <summary>
    /// Tries to get the building deployed by one mobile-unit definition.
    /// </summary>
    /// <param name="vehicleDefinitionId">The source mobile-unit definition identifier.</param>
    /// <param name="definition">Receives the deployed building definition.</param>
    /// <returns><see langword="true"/> when the mobile unit can deploy a building.</returns>
    public static bool TryGetByDeploymentVehicleId(
        int vehicleDefinitionId,
        [NotNullWhen(true)] out BuildingDefinition? definition) =>
        DefinitionsByDeploymentVehicleId.TryGetValue(vehicleDefinitionId, out definition);

    /// <summary>
    /// Creates a normal building definition.
    /// </summary>
    private static BuildingDefinition Normal(
        int id,
        int spriteId,
        int maximumHitPoints,
        int constructionDurationSeconds,
        int shadowAnimationIndex,
        int operationalOverlayAnimationIndex,
        int damagedAnimationIndex,
        int criticalAnimationIndex,
        int[]? constructionAnimationIndices = null,
        BuildingCreationMethod creationMethods = Direct,
        int? deploymentVehicleDefinitionId = null,
        int? deploymentVehicleSpriteId = null,
        BuildingTransformationAnimation? transformationAnimation = null,
        int[]? specialAnimationIndices = null)
    {
        int[] construction = constructionAnimationIndices ?? [0, 1, 2, 3, 4];
        return new BuildingDefinition(
            id,
            spriteId,
            maximumHitPoints,
            checked(constructionDurationSeconds * GameRules.TicksPerSecond),
            BuildingFamily.Normal,
            creationMethods,
            deploymentVehicleDefinitionId,
            deploymentVehicleSpriteId,
            transformationAnimation,
            construction,
            construction[^1],
            operationalOverlayAnimationIndex,
            [damagedAnimationIndex, criticalAnimationIndex],
            shadowAnimationIndex,
            specialAnimationIndices: specialAnimationIndices,
            requiresOilPatch: id is >= 87 and <= 89);
    }

    /// <summary>
    /// Creates the animation metadata for a vehicle deployment.
    /// </summary>
    /// <param name="frameCount">The number of frames in the transformation sequence.</param>
    /// <param name="timingValue">The decoded MOBD timing value.</param>
    /// <returns>The animation metadata for direct animation zero.</returns>
    private static BuildingTransformationAnimation Transformation(
        int frameCount,
        uint timingValue) =>
        new(animationIndex: 0, frameCount, timingValue);

    /// <summary>
    /// Creates a defensive tower definition.
    /// </summary>
    private static BuildingDefinition Tower(
        int id,
        int spriteId,
        int maximumHitPoints,
        int constructionDurationSeconds,
        int shadowAnimationIndex,
        int secondarySpriteId) =>
        new(
            id,
            spriteId,
            maximumHitPoints,
            checked(constructionDurationSeconds * GameRules.TicksPerSecond),
            BuildingFamily.Tower,
            Direct,
            null,
            null,
            null,
            [0, 1, 2, 3, 4],
            4,
            null,
            [5, 6],
            shadowAnimationIndex,
            secondarySpriteId: secondarySpriteId,
            secondaryOperationalDirectionTableIndex: 1,
            secondaryFiringDirectionTableIndex: 0);

    /// <summary>
    /// Creates a connected wall definition.
    /// </summary>
    private static BuildingDefinition Wall(
        int id,
        int spriteId,
        int maximumHitPoints,
        int constructionDurationSeconds) =>
        new(
            id,
            spriteId,
            maximumHitPoints,
            checked(constructionDurationSeconds * GameRules.TicksPerSecond),
            BuildingFamily.Wall,
            Direct,
            null,
            null,
            null,
            [0, 1, 2],
            null,
            null,
            [],
            null,
            healthyDirectionTableIndex: 1,
            damagedDirectionTableIndex: 0);

    /// <summary>
    /// Creates a barrier or trap definition.
    /// </summary>
    private static BuildingDefinition Barrier(
        int id,
        int spriteId,
        int maximumHitPoints,
        int constructionDurationSeconds,
        int shadowAnimationIndex) =>
        new(
            id,
            spriteId,
            maximumHitPoints,
            checked(constructionDurationSeconds * GameRules.TicksPerSecond),
            BuildingFamily.Barrier,
            Direct,
            null,
            null,
            null,
            [0, 1, 2, 3],
            4,
            null,
            [],
            shadowAnimationIndex,
            activeAnimationIndex: 5);
}
