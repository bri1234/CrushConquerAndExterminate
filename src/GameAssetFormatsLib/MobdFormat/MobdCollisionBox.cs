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

using GameAssetFormatsLib.Helper;

namespace GameAssetFormatsLib.MobdFormat;

/// <summary>
/// Represents one collision box referenced by a MOBD frame.
/// </summary>
public sealed class MobdCollisionBox
{
    internal MobdCollisionBox(byte[] data, int position)
    {
        ArgumentNullException.ThrowIfNull(data);

        CollisionType = data.ReadInt32LE(position);
        MinX = data.ReadInt32LE(position + 4) >> 8;
        MinY = data.ReadInt32LE(position + 8) >> 8;
        MinZ = data.ReadInt32LE(position + 12) >> 8;
        MaxX = data.ReadInt32LE(position + 16) >> 8;
        MaxY = data.ReadInt32LE(position + 20) >> 8;
        MaxZ = data.ReadInt32LE(position + 24) >> 8;
    }

    /// <summary>
    /// Gets the collision channel or special collision type.
    /// </summary>
    public int CollisionType
    {
        get;
    }

    /// <summary>
    /// Gets the minimum horizontal coordinate in pixels.
    /// </summary>
    public int MinX
    {
        get;
    }

    /// <summary>
    /// Gets the minimum vertical coordinate in pixels.
    /// </summary>
    public int MinY
    {
        get;
    }

    /// <summary>
    /// Gets the minimum depth coordinate in pixels.
    /// </summary>
    public int MinZ
    {
        get;
    }

    /// <summary>
    /// Gets the maximum horizontal coordinate in pixels.
    /// </summary>
    public int MaxX
    {
        get;
    }

    /// <summary>
    /// Gets the maximum vertical coordinate in pixels.
    /// </summary>
    public int MaxY
    {
        get;
    }

    /// <summary>
    /// Gets the maximum depth coordinate in pixels.
    /// </summary>
    public int MaxZ
    {
        get;
    }
}
