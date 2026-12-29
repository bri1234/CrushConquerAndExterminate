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

using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Production;

/// <summary>
/// Describes the economy and unlock requirement of one producible unit or building.
/// </summary>
public sealed class ProductionDefinition
{
    /// <summary>Gets the stable entity-definition identifier of the product.</summary>
    public int DefinitionId
    {
        get;
    }

    /// <summary>Gets the English display name of the product.</summary>
    public string DisplayName
    {
        get;
    }

    /// <summary>Gets the faction that can produce the product.</summary>
    public GameSpriteFaction Faction
    {
        get;
    }

    /// <summary>Gets the runtime product and sidebar category.</summary>
    public ProductionProductKind Kind
    {
        get;
    }

    /// <summary>Gets the BLIT slot-2 icon index used by the sidebar.</summary>
    public int SidebarIconIndex
    {
        get;
    }

    /// <summary>Gets the production price in resource units.</summary>
    public int Cost
    {
        get;
    }

    /// <summary>Gets the nominal production duration in seconds.</summary>
    public int ProductionTimeSeconds
    {
        get;
    }

    /// <summary>Gets the definition identifier of the required production building.</summary>
    public int ProducerDefinitionId
    {
        get;
    }

    /// <summary>Gets the minimum producer upgrade level that unlocks the product.</summary>
    public int RequiredUpgradeLevel
    {
        get;
    }

    /// <summary>Gets whether this definition creates a directly placed building.</summary>
    public bool RequiresPlacement => Kind is ProductionProductKind.Building or
        ProductionProductKind.Tower or ProductionProductKind.Barrier;

    /// <summary>
    /// Creates one validated production definition.
    /// </summary>
    internal ProductionDefinition(
        int definitionId,
        GameSpriteFaction faction,
        ProductionProductKind kind,
        int sidebarIconIndex,
        int cost,
        int productionTimeSeconds,
        int producerDefinitionId,
        int requiredUpgradeLevel)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(definitionId);
        if (faction is not GameSpriteFaction.Remnants and
            not GameSpriteFaction.Ashborn and
            not GameSpriteFaction.Mechanoids)
        {
            throw new ArgumentOutOfRangeException(nameof(faction));
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sidebarIconIndex);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cost);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(productionTimeSeconds);
        ArgumentOutOfRangeException.ThrowIfNegative(producerDefinitionId);
        if ((uint)requiredUpgradeLevel > UpgradeEffectResolver.MaximumUpgradeLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(requiredUpgradeLevel));
        }

        DefinitionId = definitionId;
        DisplayName = ProductionDefinitionDisplayNames.Get(definitionId);
        Faction = faction;
        Kind = kind;
        SidebarIconIndex = sidebarIconIndex;
        Cost = cost;
        ProductionTimeSeconds = productionTimeSeconds;
        ProducerDefinitionId = producerDefinitionId;
        RequiredUpgradeLevel = requiredUpgradeLevel;
    }
}
