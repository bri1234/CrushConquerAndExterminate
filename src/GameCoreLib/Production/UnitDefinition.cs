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

namespace GameCoreLib.Production;

/// <summary>
/// Describes the runtime entity data required when a produced unit is completed.
/// </summary>
public sealed class UnitDefinition
{
    /// <summary>Gets the stable entity-definition identifier.</summary>
    public int DefinitionId
    {
        get;
    }

    /// <summary>Gets the stable CCS sprite identifier.</summary>
    public int SpriteId
    {
        get;
    }

    /// <summary>Gets the attached CCS sprite identifier, or <see langword="null"/>.</summary>
    public int? SecondarySpriteId
    {
        get;
    }

    /// <summary>Gets the maximum hit points of a newly produced unit.</summary>
    public int MaximumHitPoints
    {
        get;
    }

    /// <summary>Gets the runtime unit kind.</summary>
    public ProductionProductKind Kind
    {
        get;
    }

    /// <summary>Gets the movement speed; multiply by 30/32 for pixels per second.</summary>
    public int MovementSpeed
    {
        get;
    }

    /// <summary>Gets the terrain movement class.</summary>
    public UnitMovementType MovementType
    {
        get;
    }

    /// <summary>Gets the terrain-group mask.</summary>
    public int MovementMask
    {
        get;
    }

    /// <summary>Gets the square navigation footprint size in map tiles.</summary>
    public int NavigationSizeInTiles => Footprint.SizeInTiles;

    /// <summary>Gets the granularity at which the unit blocks map tiles.</summary>
    public UnitFootprintKind FootprintKind => Footprint.Kind;

    /// <summary>Gets the navigation footprint.</summary>
    public UnitFootprint Footprint
    {
        get;
    }

    /// <summary>Gets whether the unit has at least one combat attack.</summary>
    public bool CanAttack
    {
        get;
    }

    /// <summary>Gets whether the unit can repair owned damaged structures.</summary>
    public bool CanRepair
    {
        get;
    }

    /// <summary>Gets whether the attached sprite is drawn behind the primary sprite.</summary>
    public bool SecondarySpriteBehindPrimary
    {
        get;
    }

    /// <summary>Gets the transport capacity this unit occupies as a passenger.</summary>
    public int TransportCost
    {
        get;
    }

    /// <summary>Gets how many places this unit offers as a transporter.</summary>
    public int TransportCapacity
    {
        get;
    }

    /// <summary>
    /// Creates a validated runtime unit definition.
    /// </summary>
    internal UnitDefinition(
        int definitionId,
        int spriteId,
        int maximumHitPoints,
        ProductionProductKind kind,
        int movementSpeed,
        UnitMovementType movementType,
        int movementMask,
        UnitFootprint footprint,
        bool canAttack,
        bool canRepair,
        int transportCost,
        int transportCapacity = 0,
        int? secondarySpriteId = null,
        bool secondarySpriteBehindPrimary = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(definitionId);
        ArgumentOutOfRangeException.ThrowIfNegative(spriteId);
        if (secondarySpriteId < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(secondarySpriteId));
        }

        if (secondarySpriteBehindPrimary && secondarySpriteId is null)
        {
            throw new ArgumentException(
                "A draw order for the attached sprite requires an attached sprite.",
                nameof(secondarySpriteBehindPrimary));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumHitPoints);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(transportCost);
        ArgumentOutOfRangeException.ThrowIfNegative(transportCapacity);
        if (kind is not ProductionProductKind.Infantry and
            not ProductionProductKind.Vehicle and
            not ProductionProductKind.Aircraft)
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(movementSpeed);
        if (!Enum.IsDefined(movementType) || movementType == UnitMovementType.Stationary)
        {
            throw new ArgumentOutOfRangeException(nameof(movementType));
        }

        if (movementMask is < 1 or > 7)
        {
            throw new ArgumentOutOfRangeException(nameof(movementMask));
        }

        if (footprint.SizeInTiles is < 1 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(footprint));
        }

        if (!Enum.IsDefined(footprint.Kind) ||
            (footprint.Kind == UnitFootprintKind.SubCell && footprint.SizeInTiles != 1))
        {
            throw new ArgumentOutOfRangeException(nameof(footprint));
        }

        DefinitionId = definitionId;
        SpriteId = spriteId;
        SecondarySpriteId = secondarySpriteId;
        SecondarySpriteBehindPrimary = secondarySpriteBehindPrimary;
        MaximumHitPoints = maximumHitPoints;
        Kind = kind;
        MovementSpeed = movementSpeed;
        MovementType = movementType;
        MovementMask = movementMask;
        Footprint = footprint;
        CanAttack = canAttack;
        CanRepair = canRepair;
        TransportCost = transportCost;
        TransportCapacity = transportCapacity;
    }
}
