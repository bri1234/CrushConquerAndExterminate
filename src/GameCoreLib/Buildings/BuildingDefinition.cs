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

using GameCoreLib.Economy;
using GameCoreLib.Production;

namespace GameCoreLib.Buildings;

/// <summary>
/// Describes the creation rules and state-dependent sprite selections of one regular building.
/// </summary>
public sealed class BuildingDefinition
{
    /// <summary>Gets the stable building definition identifier.</summary>
    public int Id
    {
        get;
    }

    /// <summary>Gets the stable primary CCS sprite identifier.</summary>
    public int SpriteId
    {
        get;
    }

    /// <summary>Gets the maximum hit points of a newly created building.</summary>
    public int MaximumHitPoints
    {
        get;
    }

    /// <summary>Gets the nominal construction duration in deterministic simulation ticks.</summary>
    public int ConstructionDurationTicks
    {
        get;
    }

    /// <summary>Gets the visual family used to interpret the definition.</summary>
    public BuildingFamily Family
    {
        get;
    }

    /// <summary>Gets the supported creation methods.</summary>
    public BuildingCreationMethod CreationMethods
    {
        get;
    }

    /// <summary>Gets whether placement requires an oil patch on the target tile.</summary>
    public bool RequiresOilPatch
    {
        get;
    }

    /// <summary>Gets whether tankers deliver their oil load to this building.</summary>
    /// <remarks>
    /// Power Station, Power Plant, and Power Unit. This is what turns carried oil into
    /// resources, and it hands its owner a free tanker as soon as it is completed, so it is the
    /// building that makes an oil source worth anything at all. Recognizing it by capability
    /// rather than by name is what lets a computer player plan an economy for a faction it was
    /// never written for.
    /// </remarks>
    public bool AcceptsOilDeliveries => Id is >= 84 and <= 86;

    /// <summary>Gets whether this definition represents a wind or solar power building.</summary>
    /// <remarks>Passive yields are defined by <see cref="PassiveResourceIncome"/>.</remarks>
    public bool IsRenewablePowerPlant => PassiveResourceIncome.ForBuilding(Id) is not null;

    /// <summary>Gets whether this building is a faction-specific repair bay for vehicles.</summary>
    public bool IsRepairBay => Id is >= 96 and <= 98;

    /// <summary>Gets whether this building turns resources into mobile units.</summary>
    /// <remarks>
    /// Derived by inverting the producer relation of the production catalog rather than listed,
    /// so a factory added to the catalogs is recognised without touching this definition.
    /// </remarks>
    public bool ProducesMobileUnits => ProductionDefinitionCatalog.All.Any(product =>
        product.ProducerDefinitionId == Id && !product.RequiresPlacement);

    /// <summary>Gets the complete tile rectangle reserved by this building.</summary>
    public BuildingFootprint Footprint
    {
        get;
    }

    /// <summary>Gets the source mobile-unit definition identifier, or <see langword="null"/>.</summary>
    public int? DeploymentVehicleDefinitionId
    {
        get;
    }

    /// <summary>Gets the source mobile-unit CCS sprite identifier, or <see langword="null"/>.</summary>
    public int? DeploymentVehicleSpriteId
    {
        get;
    }

    /// <summary>Gets the deployment-transformation animation, or <see langword="null"/>.</summary>
    public BuildingTransformationAnimation? TransformationAnimation
    {
        get;
    }

    /// <summary>Gets construction animation indices in ascending construction-progress order.</summary>
    public IReadOnlyList<int> ConstructionAnimationIndices
    {
        get;
    }

    /// <summary>Gets the completed primary animation index, or <see langword="null"/>.</summary>
    public int? OperationalBaseAnimationIndex
    {
        get;
    }

    /// <summary>Gets the completed operating-overlay animation index, or <see langword="null"/>.</summary>
    public int? OperationalOverlayAnimationIndex
    {
        get;
    }

    /// <summary>Gets damage animation indices from damaged through critical.</summary>
    public IReadOnlyList<int> DamageAnimationIndices
    {
        get;
    }

    /// <summary>Gets the animation index in shadow sprite 3, or <see langword="null"/>.</summary>
    public int? ShadowAnimationIndex
    {
        get;
    }

    /// <summary>Gets the active or connected completed animation index, or <see langword="null"/>.</summary>
    public int? ActiveAnimationIndex
    {
        get;
    }

    /// <summary>Gets the healthy wall direction-table index, or <see langword="null"/>.</summary>
    public int? HealthyDirectionTableIndex
    {
        get;
    }

    /// <summary>Gets the damaged wall direction-table index, or <see langword="null"/>.</summary>
    public int? DamagedDirectionTableIndex
    {
        get;
    }

    /// <summary>Gets the attached tower-head sprite identifier, or <see langword="null"/>.</summary>
    public int? SecondarySpriteId
    {
        get;
    }

    /// <summary>Gets the idle tower-head direction-table index, or <see langword="null"/>.</summary>
    public int? SecondaryOperationalDirectionTableIndex
    {
        get;
    }

    /// <summary>Gets the firing tower-head direction-table index, or <see langword="null"/>.</summary>
    public int? SecondaryFiringDirectionTableIndex
    {
        get;
    }

    /// <summary>Gets building-specific animation indices not covered by the common state model.</summary>
    public IReadOnlyList<int> SpecialAnimationIndices
    {
        get;
    }

    /// <summary>
    /// Creates a validated building definition.
    /// </summary>
    internal BuildingDefinition(
        int id,
        int spriteId,
        int maximumHitPoints,
        int constructionDurationTicks,
        BuildingFamily family,
        BuildingCreationMethod creationMethods,
        int? deploymentVehicleDefinitionId,
        int? deploymentVehicleSpriteId,
        BuildingTransformationAnimation? transformationAnimation,
        IEnumerable<int> constructionAnimationIndices,
        int? operationalBaseAnimationIndex,
        int? operationalOverlayAnimationIndex,
        IEnumerable<int> damageAnimationIndices,
        int? shadowAnimationIndex,
        int? activeAnimationIndex = null,
        int? healthyDirectionTableIndex = null,
        int? damagedDirectionTableIndex = null,
        int? secondarySpriteId = null,
        int? secondaryOperationalDirectionTableIndex = null,
        int? secondaryFiringDirectionTableIndex = null,
        IEnumerable<int>? specialAnimationIndices = null,
        bool requiresOilPatch = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(id);
        ArgumentOutOfRangeException.ThrowIfNegative(spriteId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumHitPoints);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(constructionDurationTicks);
        if (!Enum.IsDefined(family))
        {
            throw new ArgumentOutOfRangeException(nameof(family), family, "The building family is invalid.");
        }

        const BuildingCreationMethod SupportedCreationMethods =
            BuildingCreationMethod.DirectConstruction | BuildingCreationMethod.VehicleDeployment;
        if (creationMethods == 0 || (creationMethods & ~SupportedCreationMethods) != 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(creationMethods),
                creationMethods,
                "The building creation methods are invalid.");
        }

        bool deployable = creationMethods.HasFlag(BuildingCreationMethod.VehicleDeployment);
        if (deployable != deploymentVehicleDefinitionId.HasValue ||
            deployable != deploymentVehicleSpriteId.HasValue ||
            deployable != (transformationAnimation is not null))
        {
            throw new ArgumentException(
                "Vehicle-deployed buildings require a source vehicle definition, sprite, and transformation animation.");
        }

        Id = id;
        SpriteId = spriteId;
        MaximumHitPoints = maximumHitPoints;
        ConstructionDurationTicks = constructionDurationTicks;
        Family = family;
        CreationMethods = creationMethods;
        RequiresOilPatch = requiresOilPatch;
        Footprint = BuildingFootprintCatalog.Get(id);
        DeploymentVehicleDefinitionId = ValidateOptionalIndex(
            deploymentVehicleDefinitionId,
            nameof(deploymentVehicleDefinitionId));
        DeploymentVehicleSpriteId = ValidateOptionalIndex(
            deploymentVehicleSpriteId,
            nameof(deploymentVehicleSpriteId));
        TransformationAnimation = transformationAnimation;
        ConstructionAnimationIndices = ValidateIndices(
            constructionAnimationIndices,
            nameof(constructionAnimationIndices),
            allowEmpty: false);
        OperationalBaseAnimationIndex = ValidateOptionalIndex(
            operationalBaseAnimationIndex,
            nameof(operationalBaseAnimationIndex));
        OperationalOverlayAnimationIndex = ValidateOptionalIndex(
            operationalOverlayAnimationIndex,
            nameof(operationalOverlayAnimationIndex));
        DamageAnimationIndices = ValidateIndices(
            damageAnimationIndices,
            nameof(damageAnimationIndices),
            allowEmpty: true);
        ShadowAnimationIndex = ValidateOptionalIndex(shadowAnimationIndex, nameof(shadowAnimationIndex));
        ActiveAnimationIndex = ValidateOptionalIndex(activeAnimationIndex, nameof(activeAnimationIndex));
        HealthyDirectionTableIndex = ValidateOptionalIndex(
            healthyDirectionTableIndex,
            nameof(healthyDirectionTableIndex));
        DamagedDirectionTableIndex = ValidateOptionalIndex(
            damagedDirectionTableIndex,
            nameof(damagedDirectionTableIndex));
        SecondarySpriteId = ValidateOptionalIndex(secondarySpriteId, nameof(secondarySpriteId));
        SecondaryOperationalDirectionTableIndex = ValidateOptionalIndex(
            secondaryOperationalDirectionTableIndex,
            nameof(secondaryOperationalDirectionTableIndex));
        SecondaryFiringDirectionTableIndex = ValidateOptionalIndex(
            secondaryFiringDirectionTableIndex,
            nameof(secondaryFiringDirectionTableIndex));
        SpecialAnimationIndices = ValidateIndices(
            specialAnimationIndices ?? [],
            nameof(specialAnimationIndices),
            allowEmpty: true);
    }

    /// <summary>
    /// Determines whether the building supports one creation method.
    /// </summary>
    /// <param name="method">The single creation method to test.</param>
    /// <returns><see langword="true"/> when the method is supported.</returns>
    public bool SupportsCreationMethod(BuildingCreationMethod method)
    {
        if (method is not BuildingCreationMethod.DirectConstruction and
            not BuildingCreationMethod.VehicleDeployment)
        {
            throw new ArgumentOutOfRangeException(nameof(method), method, "A single creation method is required.");
        }

        return CreationMethods.HasFlag(method);
    }

    /// <summary>
    /// Validates and copies a collection of non-negative animation indices.
    /// </summary>
    private static IReadOnlyList<int> ValidateIndices(
        IEnumerable<int> indices,
        string parameterName,
        bool allowEmpty)
    {
        ArgumentNullException.ThrowIfNull(indices, parameterName);
        int[] values = indices.ToArray();
        if ((!allowEmpty && values.Length == 0) || values.Any(index => index < 0))
        {
            throw new ArgumentException("Animation indices must be non-negative and complete.", parameterName);
        }

        return Array.AsReadOnly(values);
    }

    /// <summary>
    /// Validates an optional non-negative identifier or index.
    /// </summary>
    private static int? ValidateOptionalIndex(int? value, string parameterName)
    {
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(parameterName, value, "The optional value must not be negative.");
        }

        return value;
    }
}
