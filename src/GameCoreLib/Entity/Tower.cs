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
/// Represents a stationary defensive tower in the game world.
/// </summary>
public sealed class Tower : StructureEntity
{
    /// <summary>
    /// Gets the tower variant.
    /// </summary>
    public TowerKind Kind
    {
        get;
    }

    /// <summary>
    /// Gets or sets the identifier of the current target, or <see langword="null"/> when no target is selected.
    /// </summary>
    public Guid? TargetEntityId
    {
        get; set;
    }

    /// <summary>Gets the player-assigned target, independent of automatic targeting.</summary>
    public Guid? OrderedTargetEntityId { get; private set; }

    /// <summary>Gets the point assigned by a ground attack, or <see langword="null"/>.</summary>
    public FixedVector2? AttackGroundPosition { get; private set; }

    /// <summary>Replaces the current order with an attack on one entity.</summary>
    /// <param name="targetEntityId">The non-empty identifier of the target.</param>
    public void AssignAttack(Guid targetEntityId)
    {
        if (targetEntityId == Guid.Empty)
        {
            throw new ArgumentException("An attack target identifier must not be empty.", nameof(targetEntityId));
        }

        OrderedTargetEntityId = targetEntityId;
        AttackGroundPosition = null;
        TargetEntityId = null;
    }

    /// <summary>Replaces the current order with an attack on one point of the map.</summary>
    /// <param name="position">The point to fire at.</param>
    public void AssignGroundAttack(FixedVector2 position)
    {
        OrderedTargetEntityId = null;
        AttackGroundPosition = position;
        TargetEntityId = null;
    }

    /// <summary>Forgets the player order while leaving automatic targeting available.</summary>
    public void ClearAttackOrder()
    {
        OrderedTargetEntityId = null;
        AttackGroundPosition = null;
    }

    /// <summary>
    /// Creates a tower with full hit points.
    /// </summary>
    /// <param name="position">The initial position in world pixels.</param>
    /// <param name="maximumHitPoints">The positive maximum number of hit points.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="definitionId">The non-negative source building-definition identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    /// <param name="kind">The tower variant.</param>
    public Tower(
        FixedVector2 position,
        int maximumHitPoints,
        int ownerId,
        int definitionId,
        int spriteId,
        TowerKind kind)
        : base(position, maximumHitPoints, ownerId, definitionId, spriteId)
    {
        if (BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? definition) &&
            definition.Family != BuildingFamily.Tower)
        {
            throw new ArgumentException(
                $"Building definition {definitionId} belongs to the {definition.Family} family.",
                nameof(definitionId));
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The tower kind is invalid.");
        }

        Kind = kind;

        // The head is a rotating weapon mount like a vehicle turret, so the tower carries the
        // same attached-sprite state: without it the head could neither turn towards a target
        // nor switch to its firing animation.
        if (definition?.SecondarySpriteId is int headSpriteId)
        {
            SecondarySprite = new SecondarySpriteState(headSpriteId);
        }
    }
}
