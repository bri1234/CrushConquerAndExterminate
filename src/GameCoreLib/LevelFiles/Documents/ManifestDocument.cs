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
/// Describes the identity, version, entry names, and tile geometry of a CCE archive.
/// </summary>
internal sealed class ManifestDocument
{
    /// <summary>
    /// Gets or sets the identifier that distinguishes CCE game-level archives from other ZIP files.
    /// </summary>
    public string Format { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the version of the CCE archive schema.
    /// </summary>
    public int Version
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the ZIP entry name containing the level document.
    /// </summary>
    public string Level { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the ZIP entry name containing the tileset image.
    /// </summary>
    public string Tileset { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the width of one map tile in pixels.
    /// </summary>
    public int TileWidth
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the height of one map tile in pixels.
    /// </summary>
    public int TileHeight
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the complete tileset width in pixels.
    /// </summary>
    public int TilesetWidth
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the complete tileset height in pixels.
    /// </summary>
    public int TilesetHeight
    {
        get; set;
    }
}
