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

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Maps engine direction indices to animation indices.
/// </summary>
public sealed class GameSpriteDirectionTable
{
    /// <summary>Creates a direction table.</summary>
    public GameSpriteDirectionTable(int index, IEnumerable<int> animationIndicesByDirection)
    {
        ArgumentNullException.ThrowIfNull(animationIndicesByDirection);
        Index = index;
        AnimationIndicesByDirection = Array.AsReadOnly(animationIndicesByDirection.ToArray());
    }

    /// <summary>Gets the direction-table index within the sprite.</summary>
    public int Index
    {
        get;
    }

    /// <summary>Gets the animation index selected for each engine direction.</summary>
    public IReadOnlyList<int> AnimationIndicesByDirection
    {
        get;
    }

    /// <summary>Gets the animation index selected for one engine direction.</summary>
    /// <param name="direction">The zero-based direction index.</param>
    /// <returns>The selected animation index.</returns>
    public int GetAnimationIndex(int direction)
    {
        if ((uint)direction >= (uint)AnimationIndicesByDirection.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(direction));
        }

        return AnimationIndicesByDirection[direction];
    }
}
