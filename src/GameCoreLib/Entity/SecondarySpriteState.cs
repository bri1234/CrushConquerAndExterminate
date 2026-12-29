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
/// Stores the independent visual state of a permanently attached secondary sprite.
/// </summary>
public sealed class SecondarySpriteState
{
    /// <summary>
    /// Creates a secondary sprite state for one stable CCS sprite identifier.
    /// </summary>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    public SecondarySpriteState(int spriteId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(spriteId);
        SpriteId = spriteId;
    }

    /// <summary>
    /// Gets or sets the stable CCS sprite identifier.
    /// </summary>
    public int SpriteId
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the animation identifier selected when no direction table is active.
    /// </summary>
    public int AnimationIndex
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the direction-table identifier, or minus one to use <see cref="AnimationIndex"/> directly.
    /// </summary>
    public int DirectionTableIndex { get; set; } = -1;

    /// <summary>
    /// Gets or sets the zero-based direction passed to the active direction table.
    /// </summary>
    public int Direction
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the independent eight-bit clockwise sprite angle.
    /// </summary>
    public byte Angle
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the zero-based frame selected from the resolved animation.
    /// </summary>
    public int FrameIndex
    {
        get; set;
    }
}
