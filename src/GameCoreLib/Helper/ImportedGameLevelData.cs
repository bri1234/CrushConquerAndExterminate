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

using GameCoreLib.Map;

namespace GameCoreLib.Helper;

/// <summary>Holds a level imported from an KKND container and its CPU-side RGBA tileset.</summary>
/// <remarks>
/// Shared by asset import and map generation without requiring rendering resources.
/// </remarks>
public sealed class ImportedGameLevelData
{
    private readonly byte[] _tilesetRgba;

    /// <summary>
    /// Gets the imported gameplay level.
    /// </summary>
    public GameLevel Level
    {
        get;
    }

    /// <summary>
    /// Gets the tileset width in pixels.
    /// </summary>
    public int TilesetWidth
    {
        get;
    }

    /// <summary>
    /// Gets the tileset height in pixels.
    /// </summary>
    public int TilesetHeight
    {
        get;
    }

    /// <summary>
    /// Gets the tileset pixels in row-major RGBA order.
    /// </summary>
    public ReadOnlyMemory<byte> TilesetRgba => _tilesetRgba;

    /// <summary>
    /// Creates imported level data from a level and its validated tileset pixels.
    /// </summary>
    /// <param name="level">The imported gameplay level.</param>
    /// <param name="tilesetWidth">The tileset width in pixels.</param>
    /// <param name="tilesetHeight">The tileset height in pixels.</param>
    /// <param name="tilesetRgba">The row-major RGBA pixels.</param>
    internal ImportedGameLevelData(
        GameLevel level,
        int tilesetWidth,
        int tilesetHeight,
        byte[] tilesetRgba)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(tilesetRgba);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tilesetWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tilesetHeight);

        int expectedLength = checked(tilesetWidth * tilesetHeight * 4);
        if (tilesetRgba.Length != expectedLength)
        {
            throw new ArgumentException(
                $"The tileset buffer must contain exactly {expectedLength} RGBA bytes.",
                nameof(tilesetRgba));
        }

        Level = level;
        TilesetWidth = tilesetWidth;
        TilesetHeight = tilesetHeight;
        _tilesetRgba = tilesetRgba;
    }
}
