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

namespace GameCoreLib.Entity;

/// <summary>
/// Represents an indestructible technology bunker placed in the game world.
/// </summary>
public sealed class TechBunker : GameEntity
{
    /// <summary>Gets whether a technician has already claimed this bunker.</summary>
    public bool IsOpened { get; private set; }

    /// <summary>Gets the selected reward, retained while its exit is blocked.</summary>
    public int? RewardDefinitionId { get; private set; }

    /// <summary>Sets the first selected reward without changing it on a spawn retry.</summary>
    internal void SelectReward(int definitionId) => RewardDefinitionId ??= definitionId;

    /// <summary>Marks the bunker as spent and remembers the successful player's ownership.</summary>
    internal void Open(int playerId)
    {
        IsOpened = true;
        OwnerId = playerId;
        AnimationIndex = 3;
    }

    /// <summary>Restores the opening and pending reward state from a level or snapshot.</summary>
    internal void RestoreBunkerState(bool isOpened, int? rewardDefinitionId)
    {
        if (rewardDefinitionId is int definitionId &&
            !GameCoreLib.Production.UnitDefinitionCatalog.BunkerUnits.Any(unit => unit.DefinitionId == definitionId))
        {
            throw new ArgumentOutOfRangeException(nameof(rewardDefinitionId));
        }

        IsOpened = isOpened;
        RewardDefinitionId = rewardDefinitionId;
    }

    /// <summary>
    /// Creates a technology bunker at the specified position.
    /// </summary>
    /// <param name="position">The position in world pixels.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    public TechBunker(FixedVector2 position, int ownerId, int spriteId)
        : base(position, ownerId, spriteId)
    {
    }
}
