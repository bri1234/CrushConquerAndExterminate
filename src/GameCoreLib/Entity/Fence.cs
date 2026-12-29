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

using GameCoreLib.Enums;
using GameCoreLib.Buildings;

namespace GameCoreLib.Entity;

/// <summary>
/// Represents a stationary fence segment in the game world.
/// </summary>
public sealed class Fence : StructureEntity
{
    /// <summary>
    /// Gets the fence variant.
    /// </summary>
    public FenceKind Kind
    {
        get;
    }

    /// <summary>
    /// Gets or sets the electric arc towards the neighbouring pylon to the right.
    /// </summary>
    /// <remarks>
    /// Only the left and the upper pylon of a pair hold an arc, which keeps every arc owned
    /// exactly once. An energy fence without a partner in that direction holds none.
    /// </remarks>
    public FenceArc? ArcToRight
    {
        get; internal set;
    }

    /// <summary>
    /// Gets or sets the electric arc towards the neighbouring pylon below.
    /// </summary>
    public FenceArc? ArcDown
    {
        get; internal set;
    }

    /// <summary>
    /// Creates a fence segment with full hit points.
    /// </summary>
    /// <param name="position">The initial position in world pixels.</param>
    /// <param name="maximumHitPoints">The positive maximum number of hit points.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="definitionId">The non-negative source building-definition identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    /// <param name="kind">The fence variant.</param>
    public Fence(
        FixedVector2 position,
        int maximumHitPoints,
        int ownerId,
        int definitionId,
        int spriteId,
        FenceKind kind)
        : base(position, maximumHitPoints, ownerId, definitionId, spriteId)
    {
        if (BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? definition) &&
            definition.Family is not BuildingFamily.Wall and not BuildingFamily.Barrier)
        {
            throw new ArgumentException(
                $"Building definition {definitionId} belongs to the {definition.Family} family.",
                nameof(definitionId));
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The fence kind is invalid.");
        }

        Kind = kind;
    }
}
