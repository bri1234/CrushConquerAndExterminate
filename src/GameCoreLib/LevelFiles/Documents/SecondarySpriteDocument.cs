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

namespace GameCoreLib.LevelFiles.Documents;

/// <summary>
/// Describes the persisted visual state of an attached secondary sprite.
/// </summary>
internal sealed class SecondarySpriteDocument
{
    /// <summary>Gets or sets the required stable CCS sprite identifier.</summary>
    public int? SpriteId
    {
        get; set;
    }

    /// <summary>Gets or sets the required direct animation identifier.</summary>
    public int? AnimationIndex
    {
        get; set;
    }

    /// <summary>Gets or sets the required direction-table identifier.</summary>
    public int? DirectionTableIndex
    {
        get; set;
    }

    /// <summary>Gets or sets the required zero-based direction.</summary>
    public int? Direction
    {
        get; set;
    }

    /// <summary>Gets or sets the required independent eight-bit clockwise angle.</summary>
    public int? Angle
    {
        get; set;
    }

    /// <summary>Gets or sets the required zero-based animation-frame index.</summary>
    public int? FrameIndex
    {
        get; set;
    }
}
