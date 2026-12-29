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

namespace GameAssetFormatsLib.MobdFormat;

/// <summary>
/// Maps the engine direction indices to decoded MOBD animation indices.
/// </summary>
public sealed class MobdDirectionTable
{
    internal MobdDirectionTable(int directionTableIndex, int[] animationIndicesByDirection)
    {
        ArgumentNullException.ThrowIfNull(animationIndicesByDirection);
        if (animationIndicesByDirection.Length == 0)
        {
            throw new ArgumentException("A MOBD direction table must contain at least one entry.", nameof(animationIndicesByDirection));
        }

        DirectionTableIndex = directionTableIndex;
        AnimationIndicesByDirection = Array.AsReadOnly((int[])animationIndicesByDirection.Clone());
    }

    /// <summary>
    /// Gets the sequential direction-table index within the sprite.
    /// </summary>
    public int DirectionTableIndex
    {
        get;
    }

    /// <summary>
    /// Gets the number of directions in this table.
    /// </summary>
    public int DirectionCount => AnimationIndicesByDirection.Count;

    /// <summary>
    /// Gets the animation index for each engine direction.
    /// </summary>
    public IReadOnlyList<int> AnimationIndicesByDirection
    {
        get;
    }

    /// <summary>
    /// Gets the animation index for an engine direction.
    /// </summary>
    public int GetAnimationIndex(int directionIndex)
    {
        if ((uint)directionIndex >= (uint)AnimationIndicesByDirection.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(directionIndex));
        }

        return AnimationIndicesByDirection[directionIndex];
    }
}
