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

using GameCoreLib.Render;

namespace GameApp.Multiplayer;

/// <summary>
/// Holds the in-memory copy of one CCE multiplayer map.
/// </summary>
internal sealed class MultiplayerMapArchive
{
    private readonly byte[] _data;

    /// <summary>Bundled maps and converted layouts use a CCE landscape by default.</summary>
    internal TerrainStyle DefaultStyle { get; init; } = TerrainStyle.MapArtwork;

    /// <summary>Gets the case-normalized map selection name.</summary>
    internal string Name
    {
        get;
    }

    /// <summary>Gets the read-only CCE archive bytes.</summary>
    internal ReadOnlyMemory<byte> Data => _data;

    /// <summary>
    /// Gets whether this optional local archive needs validation before entering the catalog.
    /// </summary>
    internal bool IsLocal
    {
        get;
    }

    /// <summary>
    /// Opens a non-writable stream over the in-memory archive without copying it.
    /// </summary>
    /// <returns>A readable seekable stream.</returns>
    internal Stream OpenRead() => new MemoryStream(_data, writable: false);

    /// <summary>
    /// Creates an immutable in-memory map archive.
    /// </summary>
    /// <param name="name">The map selection name.</param>
    /// <param name="data">The complete CCE archive bytes.</param>
    /// <param name="isLocal">Whether the archive comes from a user-supplied file.</param>
    internal MultiplayerMapArchive(string name, byte[] data, bool isLocal = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length == 0)
        {
            throw new ArgumentException("A multiplayer map archive must not be empty.", nameof(data));
        }

        Name = name.ToUpperInvariant();
        _data = data;
        IsLocal = isLocal;
    }
}
