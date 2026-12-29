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

namespace GameAssetFormatsLib.CplcFormat;

/// <summary>
/// Represents one spatial object or control entity stored in CPLC data.
/// </summary>
public sealed class CplcEntity
{
    private byte[] _metadata = [];

    /// <summary>
    /// Gets the CPLC object type identifier.
    /// </summary>
    public int Id
    {
        get; internal set;
    }

    /// <summary>
    /// Gets whether the resolved object is optional and not always visible on the map.
    /// </summary>
    public bool IsOptional
    {
        get; internal set;
    }

    /// <summary>
    /// Gets the resolved object name.
    /// </summary>
    public string Name { get; internal set; } = string.Empty;

    /// <summary>
    /// Gets the horizontal position in pixels.
    /// </summary>
    public int X
    {
        get; internal set;
    }

    /// <summary>
    /// Gets the vertical position in pixels.
    /// </summary>
    public int Y
    {
        get; internal set;
    }

    /// <summary>
    /// Gets the depth position in pixels.
    /// </summary>
    public int Z
    {
        get; internal set;
    }

    /// <summary>
    /// Gets the raw type-specific object metadata stored after the common CPLC fields.
    /// </summary>
    public ReadOnlyMemory<byte> Metadata => _metadata;

    /// <summary>
    /// Gets the resolved object image when a creature library is available.
    /// </summary>
    public Image? Image
    {
        get; internal set;
    }

    internal void SetMetadata(ReadOnlySpan<byte> metadata)
    {
        _metadata = metadata.ToArray();
    }
}
