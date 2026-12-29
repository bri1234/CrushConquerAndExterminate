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

namespace GameAssetFormatsLib.MapdFormat;

/// <summary>
/// Represents one tagged tile pointer stored in a MAPD layer.
/// </summary>
public readonly record struct MapdTileReference(uint RawPointer, int ContainerOffset)
{
    /// <summary>
    /// Gets the two low pointer-tag bits ignored when locating the tile pixels.
    /// </summary>
    public uint Flags => RawPointer & 0x00000003;
}
