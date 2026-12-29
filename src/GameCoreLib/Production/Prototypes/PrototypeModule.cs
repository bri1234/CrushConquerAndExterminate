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

namespace GameCoreLib.Production.Prototypes;

/// <summary>Describes one entry of the modular-vehicle module table.</summary>
/// <remarks>
/// The table holds 41 records: 11 weapon groups with one variant per faction, five support
/// modules, and three chassis. A prototype is always one chassis, exactly one weapon, and any
/// number of support modules.
/// </remarks>
public sealed class PrototypeModule
{
    /// <summary>Gets the zero-based record index in the module table.</summary>
    public int Index
    {
        get;
    }

    /// <summary>Gets the role of the module.</summary>
    public PrototypeModuleKind Kind
    {
        get;
    }

    /// <summary>Gets the display name shown in the configurator and in composed design names.</summary>
    public string Name
    {
        get;
    }

    /// <summary>
    /// Gets the module weight, or the load capacity for a <see cref="PrototypeModuleKind.Chassis"/>.
    /// </summary>
    public int Weight
    {
        get;
    }

    /// <summary>Gets the price contributed to the composed design.</summary>
    public int Cost
    {
        get;
    }

    /// <summary>Gets the production duration contributed to the composed design, in seconds.</summary>
    public int ProductionTimeSeconds
    {
        get;
    }

    /// <summary>Gets the BLIT slot-2 icon index used by the configurator.</summary>
    public int SidebarIconIndex
    {
        get;
    }

    /// <summary>
    /// Gets the support module this record mounts, or
    /// <see cref="PrototypeSupportModules.None"/> for weapons and chassis.
    /// </summary>
    public PrototypeSupportModules SupportModule
    {
        get;
    }

    /// <summary>
    /// Gets the configurator sort key: <c>1</c> for weapons and chassis, <c>5</c> for support modules.
    /// </summary>
    public int SortKey
    {
        get;
    }

    /// <summary>
    /// Creates one validated module-table record.
    /// </summary>
    /// <param name="index">The zero-based record index in the table.</param>
    /// <param name="kind">The role of the module.</param>
    /// <param name="name">The display name.</param>
    /// <param name="weight">The module weight, or the chassis load capacity.</param>
    /// <param name="cost">The contributed price.</param>
    /// <param name="productionTimeSeconds">The contributed production duration in seconds.</param>
    /// <param name="sidebarIconIndex">The BLIT slot-2 icon index.</param>
    /// <param name="configurationBit">The configuration-word bit of a support module.</param>
    /// <param name="sortKey">The configurator sort key.</param>
    internal PrototypeModule(
        int index,
        PrototypeModuleKind kind,
        string name,
        int weight,
        int cost,
        int productionTimeSeconds,
        int sidebarIconIndex,
        int configurationBit,
        int sortKey)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(weight);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cost);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(productionTimeSeconds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sidebarIconIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(configurationBit);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sortKey);
        var supportModule = (PrototypeSupportModules)configurationBit;
        if ((kind == PrototypeModuleKind.Support) !=
            (supportModule != PrototypeSupportModules.None))
        {
            throw new ArgumentOutOfRangeException(
                nameof(configurationBit),
                "Exactly the support modules carry a configuration-word bit.");
        }

        if (supportModule != PrototypeSupportModules.None && !Enum.IsDefined(supportModule))
        {
            throw new ArgumentOutOfRangeException(
                nameof(configurationBit),
                "A support module must carry one known configuration-word bit.");
        }

        Index = index;
        Kind = kind;
        Name = name;
        Weight = weight;
        Cost = cost;
        ProductionTimeSeconds = productionTimeSeconds;
        SidebarIconIndex = sidebarIconIndex;
        SupportModule = supportModule;
        SortKey = sortKey;
    }
}
