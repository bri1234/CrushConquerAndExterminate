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

namespace GameCoreLib.Actions;

/// <summary>
/// Describes a validated entity action and the selected units eligible to execute it.
/// </summary>
public sealed class UnitActionTarget
{
    /// <summary>Gets the prepared action.</summary>
    public UnitActionKind Kind
    {
        get;
    }

    /// <summary>Gets the target entity identifier, empty for an attack on bare ground.</summary>
    public Guid TargetEntityId
    {
        get;
    }

    /// <summary>Gets the point a forced attack fires at when it targets no entity.</summary>
    public FixedVector2? GroundPosition
    {
        get;
    }

    /// <summary>Gets the stable ordered identifiers of all eligible selected units.</summary>
    public IReadOnlyList<Guid> ActorIds
    {
        get;
    }

    /// <summary>
    /// Creates one validated action target.
    /// </summary>
    /// <param name="kind">The action to execute.</param>
    /// <param name="targetEntityId">The target entity identifier, empty for a point.</param>
    /// <param name="actorIds">The non-empty eligible unit identifiers.</param>
    /// <param name="groundPosition">The point a forced attack fires at, when it targets no entity.</param>
    internal UnitActionTarget(
        UnitActionKind kind,
        Guid targetEntityId,
        IEnumerable<Guid> actorIds,
        FixedVector2? groundPosition = null)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        // An action aims at an entity or, for a forced attack, at a point of the map.
        if (targetEntityId == Guid.Empty != groundPosition.HasValue)
        {
            throw new ArgumentException(
                "The action must name either a target entity or a point.",
                nameof(targetEntityId));
        }

        if (groundPosition.HasValue && kind != UnitActionKind.Attack)
        {
            throw new ArgumentException(
                "Only a forced attack may target a point.",
                nameof(groundPosition));
        }

        ArgumentNullException.ThrowIfNull(actorIds);
        Guid[] actors = actorIds.Order().ToArray();
        if (actors.Length == 0 || actors.Any(actorId => actorId == Guid.Empty) ||
            actors.Distinct().Count() != actors.Length)
        {
            throw new ArgumentException(
                "The actor identifiers must be non-empty and unique.",
                nameof(actorIds));
        }

        Kind = kind;
        TargetEntityId = targetEntityId;
        GroundPosition = groundPosition;
        ActorIds = Array.AsReadOnly(actors);
    }
}
