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
/// Represents a permanent ground mark, such as the earthy patch a removed building leaves behind.
/// </summary>
/// <remarks>
/// A decal is pure presentation: it never moves, never takes damage, blocks neither movement nor
/// construction, and cannot be selected. It lives in the map only so that every peer sees the same
/// marks and they survive saving and loading; the renderer draws it below every other entity.
/// </remarks>
public sealed class GroundDecalEntity : GameEntity
{
    /// <summary>
    /// Creates one static ground mark at a world position.
    /// </summary>
    /// <param name="position">The mark position in world pixels.</param>
    /// <param name="ownerId">The owner whose palette the mark is drawn with.</param>
    /// <param name="spriteId">The stable CCS sprite identifier holding the mark.</param>
    /// <param name="animationIndex">The direct animation index of the static image.</param>
    /// <param name="craterSequence">
    /// The placement order of an impact crater, or <see langword="null"/> for every other mark.
    /// </param>
    public GroundDecalEntity(
        FixedVector2 position,
        int ownerId,
        int spriteId,
        int animationIndex,
        int? craterSequence = null)
        : base(position, ownerId, spriteId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(animationIndex);
        if (craterSequence is int sequence)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(sequence, nameof(craterSequence));
        }

        AnimationIndex = animationIndex;
        CraterSequence = craterSequence;
    }

    /// <summary>
    /// Gets the placement order of an impact crater, or <see langword="null"/> for any other mark.
    /// </summary>
    public int? CraterSequence
    {
        get;
    }
}
